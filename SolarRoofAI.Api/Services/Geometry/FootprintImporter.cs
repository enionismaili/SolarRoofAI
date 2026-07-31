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
            var existing = await CountAsync(connection, quadKey, ct);

            if (existing > 0)
            {
                logger.LogInformation("Tile {QuadKey} ({Region}) osht importuar ({Count} rreshta) — po kapercehet.",
                    quadKey, region, existing);
                continue;
            }

            var imported = await ImportTileAsync(connection, quadKey, DatasetVersionFromUrl(url), url, ct);
            total += imported;

            logger.LogInformation("Tile {QuadKey} ({Region}): {Count} gjurme.", quadKey, region, imported);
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

    private async Task<int> ImportTileAsync(
        DbConnection connection, string quadKey, string? datasetVersion, string url, CancellationToken ct)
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

    private readonly record struct FootprintRow(
        double MinLon, double MinLat, double MaxLon, double MaxLat, string GeoJson, double Area);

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

        return new FootprintRow(minLon, minLat, maxLon, maxLat, geometryJson, area);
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

    private static async Task<int> CountAsync(DbConnection connection, string quadKey, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM `BuildingFootprints` WHERE `QuadKey` = @qk;";

        var p = cmd.CreateParameter();
        p.ParameterName = "@qk";
        p.Value = quadKey;
        cmd.Parameters.Add(p);

        var result = await cmd.ExecuteScalarAsync(ct);
        return Convert.ToInt32(result, CultureInfo.InvariantCulture);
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

            Add(cmd, $"@nx{i}", batch[i].MinLon);
            Add(cmd, $"@ny{i}", batch[i].MinLat);
            Add(cmd, $"@xx{i}", batch[i].MaxLon);
            Add(cmd, $"@xy{i}", batch[i].MaxLat);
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
