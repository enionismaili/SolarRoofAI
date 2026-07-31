using System.Data.Common;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SolarRoofAI.Api.Persistence;

namespace SolarRoofAI.Api.Services.Geometry;

/// Pyet tabelen BuildingFootprints me SQL te paster (shih migrimin
/// AddBuildingFootprints per arsyen pse s'osht entitet EF edhe pse s'ka
/// kolone GEOMETRY).
///
/// DB-ja e ngushton me kutine kufizuese; perputhja e sakte bahet ne C#.
/// Keshtu s'varemi prej indeksit hapesinor te MariaDB-se, edhe e njejta
/// gjeometri e testuar perdoret si ne prodhim ashtu edhe ne teste.
public sealed class MySqlFootprintProvider(
    SolarRoofDbContext dbContext,
    IOptions<FootprintOptions> options,
    ILogger<MySqlFootprintProvider> logger) : IRoofGeometryProvider
{
    private readonly FootprintOptions _opt = options.Value;

    public const string SourceName = "microsoft-building-footprints";

    private const int MaxCandidates = 64;

    /// Asnje ndertese s'osht ma e gjere se kaq. Kufizon skanimin e indeksit mbi MinLon.
    private const double MaxBuildingSpanDeg = 0.005; // ~400 m

    public async Task<RoofFootprint?> GetFootprintAsync(double latitude, double longitude, CancellationToken ct)
    {
        var connection = dbContext.Database.GetDbConnection();

        if (connection.State != System.Data.ConnectionState.Open)
            await connection.OpenAsync(ct);

        // 1) Ndertesa qe e permban piken.
        var candidates = await QueryBoxAsync(connection, longitude, latitude, 0, ct);

        foreach (var c in candidates)
        {
            var rings = FootprintGeometry.ParsePolygon(c.GeoJson);

            if (rings is not null && FootprintGeometry.Contains(longitude, latitude, rings))
            {
                return new RoofFootprint(
                    c.GeoJson, c.Area, 0, SourceName,
                    FootprintSelection.PointContained, c.DatasetVersion);
            }
        }

        // 2) Ndryshe, ma e afërta brenda rrezes se lejuar.
        var maxM = Math.Max(0, _opt.MaxMatchDistanceM);
        if (maxM <= 0) return null;

        var dLat = maxM / 110540.0;
        var dLon = maxM / Math.Max(1.0, FootprintGeometry.MetersPerDegreeLon(latitude));

        var nearby = await QueryBoxAsync(connection, longitude, latitude, Math.Max(dLat, dLon), ct);

        RoofFootprint? best = null;
        var bestDistance = double.MaxValue;

        foreach (var c in nearby)
        {
            var rings = FootprintGeometry.ParsePolygon(c.GeoJson);
            if (rings is null) continue;

            var d = FootprintGeometry.DistanceM(longitude, latitude, rings);

            if (d < bestDistance && d <= maxM)
            {
                bestDistance = d;
                best = new RoofFootprint(
                    c.GeoJson, c.Area, d, SourceName,
                    FootprintSelection.Nearest, c.DatasetVersion);
            }
        }

        if (best is null)
        {
            logger.LogInformation(
                "S'u gjet gjurme ndertese brenda {MaxM} m prej ({Lat},{Lon}).",
                maxM, latitude, longitude);
        }
        else
        {
            logger.LogInformation(
                "Gjurma ma e afert per ({Lat},{Lon}): {Distance:F1} m, {Area:F1} m2.",
                latitude, longitude, best.MatchDistanceM, best.FootprintAreaM2);
        }

        return best;
    }

    /// Kandidatet ku kutia kufizuese e ndertesës e prek kutine e kerkeses.
    /// Kufiri mbi MinLon e ben indeksin te perdorshem si range scan.
    private readonly record struct Candidate(string GeoJson, double Area, string? DatasetVersion);

    private static async Task<List<Candidate>> QueryBoxAsync(
        DbConnection connection, double lon, double lat, double padDeg, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();

        // LIMIT s'pranon parameter ne MariaDB, prandaj konstantja futet ne tekst.
        cmd.CommandText = $"""
            SELECT `GeoJson`, `FootprintAreaM2`, `DatasetVersion`
            FROM `BuildingFootprints`
            WHERE `MinLon` >= @lonLo - {MaxBuildingSpanDeg.ToString("R", CultureInfo.InvariantCulture)}
              AND `MinLon` <= @lonHi
              AND `MaxLon` >= @lonLo
              AND `MinLat` <= @latHi
              AND `MaxLat` >= @latLo
            LIMIT {MaxCandidates};
            """;

        Add(cmd, "@lonLo", lon - padDeg);
        Add(cmd, "@lonHi", lon + padDeg);
        Add(cmd, "@latLo", lat - padDeg);
        Add(cmd, "@latHi", lat + padDeg);

        var rows = new List<Candidate>();

        await using var reader = await cmd.ExecuteReaderAsync(ct);

        while (await reader.ReadAsync(ct))
        {
            rows.Add(new Candidate(
                reader.GetString(0),
                reader.GetDouble(1),
                reader.IsDBNull(2) ? null : reader.GetString(2)));
        }

        return rows;
    }

    private static void Add(DbCommand cmd, string name, double value)
    {
        var p = cmd.CreateParameter();
        p.ParameterName = name;
        p.Value = value;
        cmd.Parameters.Add(p);
    }
}
