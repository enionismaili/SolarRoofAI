using Npgsql;
using SolarRoofAI.Api.Services.Geometry;

namespace SolarRoofAI.PostgreSql.Footprints;

/// <summary>
/// PostGIS counterpart of the API's MySqlFootprintProvider. The GiST index narrows the search;
/// the choice itself is made by the same FootprintGeometry code, so both databases pick the
/// same building. tests/footprint-parity holds the shared cases.
/// </summary>
public sealed class PostgreSqlFootprintProvider(NpgsqlDataSource database, double maxMatchDistanceM = 25.0)
    : IRoofGeometryProvider
{
    /// <summary>Same value as MySqlFootprintProvider.SourceName: it is stored with each analysis.</summary>
    public const string SourceName = "microsoft-building-footprints";

    // MySQL gives no order. It normally reads its (MinLon, MinLat) index, so the first of two
    // overlapping buildings is the western one. Stating that order makes the choice repeatable.
    public const string CandidatesSql = """
        SELECT "GeoJson", "FootprintAreaM2", "DatasetVersion"
        FROM "BuildingFootprints"
        WHERE "Geometry" && ST_MakeEnvelope($1, $2, $3, $4, 4326)
        ORDER BY ST_XMin("Geometry"), ST_YMin("Geometry"), "Id";
        """;

    public async Task<RoofFootprint?> GetFootprintAsync(double latitude, double longitude, CancellationToken ct)
    {
        var maxM = Math.Max(0, maxMatchDistanceM);
        var pad = Math.Max(maxM / 110540.0, maxM / Math.Max(1.0, FootprintGeometry.MetersPerDegreeLon(latitude)));

        await using var command = database.CreateCommand(CandidatesSql);
        foreach (var bound in new[] { longitude - pad, latitude - pad, longitude + pad, latitude + pad })
            command.Parameters.Add(new NpgsqlParameter<double> { TypedValue = bound });

        RoofFootprint? nearest = null;

        await using var reader = await command.ExecuteReaderAsync(ct);

        while (await reader.ReadAsync(ct))
        {
            var geoJson = reader.GetString(0);
            if (FootprintGeometry.ParsePolygon(geoJson) is not { } rings) continue;

            var version = reader.IsDBNull(2) ? null : reader.GetString(2);

            if (FootprintGeometry.Contains(longitude, latitude, rings))
                return new RoofFootprint(
                    geoJson, reader.GetDouble(1), 0, SourceName, FootprintSelection.PointContained, version);

            var distance = FootprintGeometry.DistanceM(longitude, latitude, rings);

            if (maxM > 0 && distance <= maxM && distance < (nearest?.MatchDistanceM ?? double.MaxValue))
                nearest = new RoofFootprint(
                    geoJson, reader.GetDouble(1), distance, SourceName, FootprintSelection.Nearest, version);
        }

        return nearest;
    }
}
