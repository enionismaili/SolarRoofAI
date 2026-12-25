using System.Data.Common;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SolarRoofAI.Api.Persistence;

namespace SolarRoofAI.Api.Services.Geometry;

/// Importon gjurmet e Microsoft-it ne tabelen BuildingFootprints.
///
/// Ekzekutohet nje here, jo per kerkese:  dotnet run --project SolarRoofAI.Api -- import-footprints
///
/// Nese importi nderpritet, ekzekutoje perseri. Cdo tile krahasohet me skedarin e vet
/// edhe shtohen veq rreshtat qe mungojne; asgje s'fshihet. S'mbeshtetet ne transaksion,
/// sepse tabela mund te jete MyISAM, qe s'ben rollback.
///
/// Te dhenat jane CDLA-Permissive-2.0: ruajtja, perdorimi komercial edhe ML-ja
/// jane te lejuara, edhe rezultatet e prodhuara s'kane kufizime.
public sealed class FootprintImporter(
    SolarRoofDbContext dbContext,
    HttpClient http,
    IOptions<FootprintOptions> options,
    ILogger<FootprintImporter> logger)
{
    private readonly FootprintOptions _opt = options.Value;

    public async Task<int> ImportAsync(CancellationToken ct)
    {
        var tiles = await FetchTileListAsync(ct);

        if (tiles.Count == 0)
        {
            logger.LogWarning("S'u gjet asnje tile per rajonet: {Regions}", string.Join(", ", _opt.Regions));
            return 0;
        }

        logger.LogInformation("{Count} tile per import.", tiles.Count);

        var connection = dbContext.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
            await connection.OpenAsync(ct);

        var total = 0;

        foreach (var (region, quadKey, url) in tiles)
        {
            var version = DatasetVersionFromUrl(url);
            var existing = await LoadExistingAsync(connection, quadKey, ct);

            // Versione te ndryshme s'perzihen: e njejta ndertese ka kontur pak ndryshe ne
            // secilin, edhe do te dilte dy here. As s'dihet a osht tile-i i vjeter i plote.
            if (existing.Versions.Any(v => v != version))
            {
                logger.LogWarning(
                    "Tile {QuadKey} ({Region}) ka {Count} rreshta prej versionit {Existing}, kurse skedari osht " +
                    "{Version}. S'mund te verifikohet a osht i plote — u la si osht.",
                    quadKey, region, existing.Count,
                    string.Join(", ", existing.Versions.Select(v => v ?? "(pa version)")), version ?? "(pa version)");
                continue;
            }

            var imported = await ImportTileAsync(connection, quadKey, version, url, existing.Boxes, ct);
            total += imported;

            logger.LogInformation("Tile {QuadKey} ({Region}): {Count} gjurme te reja, {Existing} ishin aty.",
                quadKey, region, imported, existing.Count);
        }

        logger.LogInformation("Importi perfundoi: {Total} gjurme te reja.", total);
        return total;
    }

    private async Task<List<(string Region, string QuadKey, string Url)>> FetchTileListAsync(CancellationToken ct)
    {
        var csv = await http.GetStringAsync(_opt.DatasetLinksUrl, ct);
        var wanted = new HashSet<string>(_opt.Regions, StringComparer.OrdinalIgnoreCase);
        var tiles = new List<(string, string, string)>();

        using var reader = new StringReader(csv);
        var header = await reader.ReadLineAsync(ct); // Location,QuadKey,Url,Size,UploadDate

        if (header is null) return tiles;

        while (await reader.ReadLineAsync(ct) is { } line)
        {
            var parts = line.Split(',');
            if (parts.Length < 3) continue;

            if (wanted.Contains(parts[0]))
                tiles.Add((parts[0], parts[1], parts[2]));
        }

        return tiles;
    }

    /// URL-t e Microsoft-it e mbajne daten e publikimit ne rruge, p.sh. /global-buildings/2026-02-03/...
    internal static string? DatasetVersionFromUrl(string url)
    {
        var m = System.Text.RegularExpressions.Regex.Match(url, @"/(\d{4}-\d{2}-\d{2})/");
        return m.Success ? m.Groups[1].Value : null;
    }

    /// `existing` zvogelohet gjate leximit: cdo rresht i skedarit "e harxhon" nje rresht te
    /// DB-se me te njejten kuti, keshtu qe edhe poligonet e perseritura dalin me numrin e sakte.
    private async Task<int> ImportTileAsync(
        DbConnection connection,
        string quadKey,
        string? datasetVersion,
        string url,
        Dictionary<BoundingBox, int> existing,
        CancellationToken ct)
    {
        await using var stream = await http.GetStreamAsync(url, ct);
        await using var gzip = new GZipStream(stream, CompressionMode.Decompress);
        using var reader = new StreamReader(gzip, Encoding.UTF8);

        var batch = new List<FootprintRow>(_opt.ImportBatchSize);
        var imported = 0;

        while (await reader.ReadLineAsync(ct) is { } line)
        {
            ct.ThrowIfCancellationRequested();

            var parsed = ParseLine(line);
            if (parsed is null) continue;

            if (existing.TryGetValue(parsed.Value.Box, out var left) && left > 0)
            {
                existing[parsed.Value.Box] = left - 1;
                continue;
            }

            batch.Add(parsed.Value);

            if (batch.Count >= _opt.ImportBatchSize)
            {
                imported += await FlushAsync(connection, quadKey, datasetVersion, batch, ct);
                batch.Clear();
            }
        }

        if (batch.Count > 0)
            imported += await FlushAsync(connection, quadKey, datasetVersion, batch, ct);

        return imported;
    }

    /// Identifikon nje gjurme brenda nje tile-i. Vjen drejt prej koordinatave te skedarit;
    /// siperfaqja s'perdoret, sepse varet prej formules sone.
    private readonly record struct BoundingBox(double MinLon, double MinLat, double MaxLon, double MaxLat);

    private readonly record struct FootprintRow(BoundingBox Box, string GeoJson, double Area);

    private sealed record ExistingTile(Dictionary<BoundingBox, int> Boxes, HashSet<string?> Versions, int Count);

    /// Rreshtat jane ose GeoJSON i paster, ose CSV ku kolona e fundit e mban GeoJSON-in.
    private static FootprintRow? ParseLine(string line)
    {
        line = line.Trim();
        if (line.Length == 0) return null;

        var json = line.StartsWith('{') ? line : LastCsvField(line);
        if (json is null) return null;

        var rings = FootprintGeometry.ParsePolygon(json);
        if (rings is null) return null;

        var area = FootprintGeometry.AreaM2(rings);
        if (area <= 0) return null;

        var outer = rings[0];
        double minLon = double.MaxValue, minLat = double.MaxValue;
        double maxLon = double.MinValue, maxLat = double.MinValue;

        foreach (var p in outer)
        {
            if (p[0] < minLon) minLon = p[0];
            if (p[0] > maxLon) maxLon = p[0];
            if (p[1] < minLat) minLat = p[1];
            if (p[1] > maxLat) maxLat = p[1];
        }

        // Ruhet gjeometria e paster, jo Feature-i i plote.
        var geometryJson = ExtractGeometry(json) ?? json;

        return new FootprintRow(new BoundingBox(minLon, minLat, maxLon, maxLat), geometryJson, area);
    }

    private static string? ExtractGeometry(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.TryGetProperty("geometry", out var g)
                ? g.GetRawText()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? LastCsvField(string line)
    {
        // Fusha e fundit mund te jete e mbyllur ne thonjeza edhe te permbaje presje.
        var idx = line.IndexOf('{');
        if (idx < 0) return null;

        var json = line[idx..];
        var end = json.LastIndexOf('}');
        if (end < 0) return null;

        return json[..(end + 1)].Replace("\"\"", "\"");
    }

    private static async Task<ExistingTile> LoadExistingAsync(
        DbConnection connection, string quadKey, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT `MinLon`, `MinLat`, `MaxLon`, `MaxLat`, `DatasetVersion`
            FROM `BuildingFootprints`
            WHERE `QuadKey` = @qk;
            """;
        Add(cmd, "@qk", quadKey);

        var boxes = new Dictionary<BoundingBox, int>();
        var versions = new HashSet<string?>();
        var count = 0;

        await using var reader = await cmd.ExecuteReaderAsync(ct);

        while (await reader.ReadAsync(ct))
        {
            var box = new BoundingBox(
                reader.GetDouble(0), reader.GetDouble(1), reader.GetDouble(2), reader.GetDouble(3));

            boxes[box] = boxes.GetValueOrDefault(box) + 1;
            versions.Add(reader.IsDBNull(4) ? null : reader.GetString(4));
            count++;
        }

        return new ExistingTile(boxes, versions, count);
    }

    private static async Task<int> FlushAsync(
        DbConnection connection,
        string quadKey,
        string? datasetVersion,
        List<FootprintRow> batch,
        CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();

        var sb = new StringBuilder(
            "INSERT INTO `BuildingFootprints` " +
            "(`QuadKey`,`DatasetVersion`,`MinLon`,`MinLat`,`MaxLon`,`MaxLat`,`GeoJson`,`FootprintAreaM2`) VALUES ");

        for (var i = 0; i < batch.Count; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append(CultureInfo.InvariantCulture,
                $"(@qk, @dv, @nx{i}, @ny{i}, @xx{i}, @xy{i}, @g{i}, @a{i})");

            Add(cmd, $"@nx{i}", batch[i].Box.MinLon);
            Add(cmd, $"@ny{i}", batch[i].Box.MinLat);
            Add(cmd, $"@xx{i}", batch[i].Box.MaxLon);
            Add(cmd, $"@xy{i}", batch[i].Box.MaxLat);
            Add(cmd, $"@g{i}", batch[i].GeoJson);
            Add(cmd, $"@a{i}", batch[i].Area);
        }

        sb.Append(';');
        Add(cmd, "@qk", quadKey);
        Add(cmd, "@dv", (object?)datasetVersion ?? DBNull.Value);

        cmd.CommandText = sb.ToString();

        return await cmd.ExecuteNonQueryAsync(ct);
    }

    private static void Add(DbCommand cmd, string name, object value)
    {
        var p = cmd.CreateParameter();
        p.ParameterName = name;
        p.Value = value;
        cmd.Parameters.Add(p);
    }
}
