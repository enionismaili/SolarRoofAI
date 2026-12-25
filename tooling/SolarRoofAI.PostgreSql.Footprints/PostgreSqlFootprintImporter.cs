using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Npgsql;
using NpgsqlTypes;

namespace SolarRoofAI.PostgreSql.Footprints;

public sealed class FootprintImportOptions
{
    /// <summary>Same defaults as "Footprints" in the API's appsettings.</summary>
    public string DatasetLinksUrl { get; init; } =
        "https://minedbuildings.z5.web.core.windows.net/global-buildings/dataset-links.csv";

    public IReadOnlyCollection<string> Regions { get; init; } = ["Kosovo"];

    /// <summary>A tile with a larger share of rejected lines is refused whole: the file is not what we expect.</summary>
    public double MaxRejectedShare { get; init; } = 0.01;
}

public enum TileStatus
{
    Imported,
    /// <summary>The tile holds rows from another dataset version. Left as is, not downloaded.</summary>
    OtherVersionPresent,
    /// <summary>The file ends in the middle of a line, so it was cut short. Nothing was written.</summary>
    Incomplete,
    /// <summary>Unknown quadkey, no lines, or too many rejected lines. Nothing was written.</summary>
    Refused
}

public sealed record TileImport(string Region, string QuadKey, string? DatasetVersion, TileStatus Status)
{
    public int Lines { get; init; }
    public int Inserted { get; init; }
    /// <summary>Same polygon more than once in the file.</summary>
    public int Repeated { get; init; }
    /// <summary>Outline crossed itself. Stored with a repaired geometry and its original text and area.</summary>
    public int Repaired { get; init; }
    /// <summary>Polygon already stored, by an earlier run or by the neighbouring region's file.</summary>
    public int AlreadyStored { get; init; }
    public IReadOnlyDictionary<Rejection, int> Rejected { get; init; } = new Dictionary<Rejection, int>();
}

/// <summary>
/// Loads Microsoft building footprints into the PostGIS reference table.
/// Each tile is one transaction, so an interrupted run leaves whole tiles or nothing.
/// Running it again adds only what is missing and deletes nothing.
/// </summary>
public sealed partial class PostgreSqlFootprintImporter(
    NpgsqlDataSource database, HttpClient http, FootprintImportOptions options)
{
    // Two imports at once would not see each other's uncommitted rows and could store a building twice.
    private const long ImportLock = 0x536F6C6172464950;

    public async Task<IReadOnlyList<TileImport>> ImportAsync(
        Action<TileImport>? tileDone = null, CancellationToken ct = default)
    {
        var results = new List<TileImport>();

        foreach (var (region, quadKey, url) in await FetchTilesAsync(ct))
        {
            var result = await ImportTileAsync(region, quadKey, url, ct);
            results.Add(result);
            tileDone?.Invoke(result);
        }

        // Lookups right after a bulk load would otherwise be planned without statistics.
        if (results.Any(r => r.Inserted > 0))
        {
            await using var analyze = database.CreateCommand("""ANALYZE "BuildingFootprints";""");
            analyze.CommandTimeout = 0;
            await analyze.ExecuteNonQueryAsync(ct);
        }

        return results;
    }

    private async Task<List<(string Region, string QuadKey, string Url)>> FetchTilesAsync(CancellationToken ct)
    {
        using var reader = new StringReader(await http.GetStringAsync(options.DatasetLinksUrl, ct));
        var tiles = new List<(string, string, string)>();
        await reader.ReadLineAsync(ct); // Location,QuadKey,Url,Size,UploadDate

        while (await reader.ReadLineAsync(ct) is { } line)
        {
            var parts = line.Split(',');
            if (parts.Length >= 3 && options.Regions.Contains(parts[0], StringComparer.OrdinalIgnoreCase))
                tiles.Add((parts[0], parts[1], parts[2]));
        }

        return tiles;
    }

    private async Task<TileImport> ImportTileAsync(string region, string quadKey, string url, CancellationToken ct)
    {
        // The publication date is part of the path: /global-buildings/2026-02-03/...
        var version = VersionInUrl().Match(url) is { Success: true } match ? match.Groups[1].Value : null;
        var result = new TileImport(region, quadKey, version, TileStatus.Refused);

        if (QuadKeyTile.Bounds(quadKey) is not { } tile) return result;

        await using var connection = await database.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        await ExecuteAsync("SELECT pg_advisory_xact_lock($1);", ImportLock);

        // The same building has a slightly different outline in each version, so mixing them
        // would store it twice.
        if (await ExecuteAsync("""
                SELECT count(*) FROM (SELECT 1 FROM "BuildingFootprints"
                WHERE "QuadKey" = $1 AND "DatasetVersion" IS DISTINCT FROM $2 LIMIT 1) other;
                """, quadKey, version) > 0)
            return result with { Status = TileStatus.OtherVersionPresent };

        await ExecuteAsync("""
            CREATE TEMP TABLE staging (
                line integer NOT NULL, geom geometry NOT NULL, area double precision NOT NULL, geojson text NOT NULL
            ) ON COMMIT DROP;
            """);

        var (lines, complete, rejected) = await CopyToStagingAsync(connection, url, tile, ct);
        if (!complete) return result with { Status = TileStatus.Incomplete, Lines = lines, Rejected = rejected };

        await ExecuteAsync("ANALYZE staging;");

        // PostGIS cannot store an outline that crosses itself, and without the building a lookup
        // there would answer with its neighbour. The repaired shape is only for the index: the
        // answer comes from the original text and area. A repair that changes the area means the
        // outline itself is wrong, so that building is rejected.
        var repaired = await ChangeAsync("""
            UPDATE staging s SET geom = r.geom
            FROM (SELECT line, ST_CollectionExtract(ST_MakeValid(geom), 3) AS geom
                  FROM staging WHERE NOT ST_IsValid(geom)) r
            WHERE s.line = r.line AND ST_IsValid(r.geom)
              AND s.area BETWEEN 0.98 * ST_Area(r.geom::geography) AND 1.02 * ST_Area(r.geom::geography);
            """);

        var invalid = await ChangeAsync("DELETE FROM staging WHERE NOT ST_IsValid(geom);");
        if (invalid > 0) rejected[Rejection.InvalidGeometry] = invalid;

        result = result with { Lines = lines, Repaired = repaired, Rejected = rejected };
        if (lines == 0 || rejected.Values.Sum() > lines * options.MaxRejectedShare) return result;

        // "=" on geometry compares every coordinate in order, so only exact copies go.
        var repeated = await ChangeAsync("""
            DELETE FROM staging s
            USING (SELECT geom, min(line) AS first FROM staging GROUP BY geom HAVING count(*) > 1) d
            WHERE s.geom = d.geom AND s.line > d.first;
            """);

        // A separate step from the INSERT: its lookups must not scan the rows being added.
        // "~=" compares bounding boxes and can use the GiST index; "=" alone cannot.
        var stored = await ChangeAsync("""
            DELETE FROM staging s WHERE EXISTS (
                SELECT 1 FROM "BuildingFootprints" b WHERE b."Geometry" ~= s.geom AND b."Geometry" = s.geom);
            """);

        var inserted = await ChangeAsync("""
            INSERT INTO "BuildingFootprints" ("QuadKey", "DatasetVersion", "Geometry", "FootprintAreaM2", "GeoJson")
            SELECT $1, $2, geom, area, geojson FROM staging ORDER BY line;
            """, quadKey, version);

        await transaction.CommitAsync(ct);

        return result with
        {
            Status = TileStatus.Imported, Inserted = inserted, Repeated = repeated, AlreadyStored = stored
        };

        async Task<long> ExecuteAsync(string sql, params object?[] values)
        {
            await using var command = Command(sql, values);
            return await command.ExecuteScalarAsync(ct) as long? ?? 0;
        }

        async Task<int> ChangeAsync(string sql, params object?[] values)
        {
            await using var command = Command(sql, values);
            return await command.ExecuteNonQueryAsync(ct);
        }

        NpgsqlCommand Command(string sql, object?[] values)
        {
            var command = new NpgsqlCommand(sql, connection, transaction) { CommandTimeout = 0 };
            foreach (var value in values)
                command.Parameters.Add(value is long number
                    ? new NpgsqlParameter { Value = number }
                    : new NpgsqlParameter { Value = value ?? DBNull.Value, NpgsqlDbType = NpgsqlDbType.Varchar });
            return command;
        }
    }

    /// <summary>Streams the file straight into COPY, so no tile is held in memory.</summary>
    private async Task<(int Lines, bool Complete, Dictionary<Rejection, int> Rejected)> CopyToStagingAsync(
        NpgsqlConnection connection, string url, NetTopologySuite.Geometries.Envelope tile, CancellationToken ct)
    {
        await using var stream = await http.GetStreamAsync(url, ct);
        await using var gzip = new GZipStream(stream, CompressionMode.Decompress);
        using var reader = new StreamReader(gzip, Encoding.UTF8);

        await using var copy = await connection.BeginBinaryImportAsync(
            "COPY staging (line, geom, area, geojson) FROM STDIN (FORMAT BINARY)", ct);

        var lines = 0;
        // GZipStream reports a cut file as a normal end. Only the broken last line gives it away.
        var complete = true;
        var rejected = new Dictionary<Rejection, int>();

        while (await reader.ReadLineAsync(ct) is { } text)
        {
            if (string.IsNullOrWhiteSpace(text)) continue;
            lines++;

            var (line, rejection) = FootprintLine.Parse(text, tile);
            complete = rejection != Rejection.MalformedJson;

            if (line is null)
            {
                rejected[rejection!.Value] = rejected.GetValueOrDefault(rejection.Value) + 1;
                continue;
            }

            await copy.StartRowAsync(ct);
            await copy.WriteAsync(lines, NpgsqlDbType.Integer, ct);
            await copy.WriteAsync(line.Geometry, NpgsqlDbType.Geometry, ct);
            await copy.WriteAsync(line.AreaM2, NpgsqlDbType.Double, ct);
            await copy.WriteAsync(line.GeoJson, NpgsqlDbType.Text, ct);
        }

        await copy.CompleteAsync(ct);
        return (lines, complete, rejected);
    }

    [GeneratedRegex(@"/(\d{4}-\d{2}-\d{2})/")]
    private static partial Regex VersionInUrl();
}
