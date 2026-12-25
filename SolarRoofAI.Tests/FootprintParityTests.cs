using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SolarRoofAI.Api.Services.Geometry;

namespace SolarRoofAI.Tests;

/// Cila ndertese zgjidhet per nje koordinate, me kodin e tanishem te MySQL-it.
/// Te njejtat skedare i provon edhe rruga e PostgreSQL-it (tests/PostgreSqlSchemaTests),
/// keshtu qe nje ndryshim ne njeren ane e rrezon testin.
public class FootprintParityTests
{
    private static string PathOf(string file) => Path.Combine(AppContext.BaseDirectory, "footprint-parity", file);

    [Fact]
    public async Task CurrentProviderSelectsTheRecordedBuildings()
    {
        using var fx = new TestDb();

        // Tabela s'osht entitet EF, keshtu qe EnsureCreated s'e krijon. Indeksi jep renditjen.
        fx.Db.Database.ExecuteSqlRaw("""
            CREATE TABLE `BuildingFootprints` (
                `Id`              INTEGER PRIMARY KEY AUTOINCREMENT,
                `QuadKey`         TEXT NOT NULL,
                `DatasetVersion`  TEXT NULL,
                `MinLon`          REAL NOT NULL,
                `MinLat`          REAL NOT NULL,
                `MaxLon`          REAL NOT NULL,
                `MaxLat`          REAL NOT NULL,
                `GeoJson`         TEXT NOT NULL,
                `FootprintAreaM2` REAL NOT NULL
            );
            CREATE INDEX `IX_BuildingFootprints_Bbox` ON `BuildingFootprints` (`MinLon`, `MinLat`);
            """);

        var options = Options.Create(new FootprintOptions { DatasetLinksUrl = TileHandler.LinksUrl });
        await new FootprintImporter(
            fx.Db, new HttpClient(new TileHandler()), options, NullLogger<FootprintImporter>.Instance).ImportAsync(default);

        var buildings = File.ReadLines(PathOf("buildings.geojsonl"))
            .Select(line => JsonDocument.Parse(line).RootElement.GetProperty("geometry").GetRawText())
            .ToList();

        var provider = new MySqlFootprintProvider(fx.Db, options, NullLogger<MySqlFootprintProvider>.Instance);

        foreach (var expected in File.ReadLines(PathOf("selections.csv")).Skip(1))
        {
            var c = expected.Split(',');
            double lat = double.Parse(c[0], CultureInfo.InvariantCulture), lon = double.Parse(c[1], CultureInfo.InvariantCulture);

            var found = await provider.GetFootprintAsync(lat, lon, default);

            Assert.Equal(expected, found is null
                ? $"{c[0]},{c[1]},none,,,"
                : FormattableString.Invariant($"{c[0]},{c[1]},{found.SelectionMethod},{found.MatchDistanceM:R},{found.FootprintAreaM2:R},{buildings.IndexOf(found.GeoJson) + 1}"));
        }
    }

    private sealed class TileHandler : HttpMessageHandler
    {
        public const string LinksUrl = "https://footprints.test/dataset-links.csv";

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.RequestUri!.ToString() == LinksUrl)
                return Ok(Encoding.UTF8.GetBytes(
                    "Location,QuadKey,Url,Size,UploadDate\n" +
                    "Kosovo,120233301,https://footprints.test/2026-02-03/120233301.csv.gz,1KB,2026-02-03\n"));

            using var buffer = new MemoryStream();
            using (var gzip = new GZipStream(buffer, CompressionMode.Compress))
                gzip.Write(File.ReadAllBytes(PathOf("buildings.geojsonl")));

            return Ok(buffer.ToArray());
        }

        private static Task<HttpResponseMessage> Ok(byte[] body) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) });
    }
}
