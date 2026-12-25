using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SolarRoofAI.Api.Services.Geometry;

namespace SolarRoofAI.Tests;

/// Importi i gjurmeve pa rrjet edhe pa MariaDB: lista e tile-ave edhe skedaret
/// .csv.gz vijne prej nje handler-i lokal, tabela krijohet ne SQLite.
public class FootprintImporterTests
{
    private const string LinksUrl = "https://footprints.test/dataset-links.csv";
    private const string QuadKey = "120313210";

    [Fact]
    public async Task InterruptedTile_IsCompletedByTheNextRun()
    {
        using var fx = new Fixture();
        var url = fx.AddTile("Kosovo", QuadKey, "2026-02-03", Buildings(0, 7));

        // Lidhja keputet pas rreshtit te 5-te: dy batch-e (4 rreshta) jane ne DB.
        fx.Handler.BreakAfterLines[url] = 5;
        await Assert.ThrowsAsync<IOException>(() => fx.ImportAsync());
        Assert.Equal(Buildings(0, 4), await fx.StoredAsync());

        fx.Handler.BreakAfterLines.Clear();
        var added = await fx.ImportAsync();

        Assert.Equal(3, added);
        Assert.Equal(Buildings(0, 7), await fx.StoredAsync());
    }

    [Fact]
    public async Task MissingRowsInTheMiddle_AreFilledWithoutDuplicates()
    {
        using var fx = new Fixture();
        fx.AddTile("Kosovo", QuadKey, "2026-02-03", Buildings(0, 7));
        await fx.ImportAsync();

        await fx.Db.Db.Database.ExecuteSqlRawAsync("DELETE FROM `BuildingFootprints` WHERE `Id` IN (3, 4);");
        var added = await fx.ImportAsync();

        Assert.Equal(2, added);
        Assert.Equal(Buildings(0, 7), (await fx.StoredAsync()).Order());
    }

    [Fact]
    public async Task CompleteTile_IsLeftUntouched()
    {
        using var fx = new Fixture();
        fx.AddTile("Kosovo", QuadKey, "2026-02-03", Buildings(0, 5));

        Assert.Equal(5, await fx.ImportAsync());
        Assert.Equal(0, await fx.ImportAsync());

        Assert.Equal(Buildings(0, 5), await fx.StoredAsync());
    }

    [Fact]
    public async Task PolygonRepeatedInTheFile_KeepsItsCount()
    {
        using var fx = new Fixture();
        string[] rows = [Building(0), Building(1), Building(1), Building(1)];
        fx.AddTile("Kosovo", QuadKey, "2026-02-03", rows);
        await fx.ImportAsync();

        await fx.Db.Db.Database.ExecuteSqlRawAsync("DELETE FROM `BuildingFootprints` WHERE `Id` = 4;");

        Assert.Equal(1, await fx.ImportAsync());
        Assert.Equal(rows, await fx.StoredAsync());
        Assert.Equal(0, await fx.ImportAsync());
    }

    /// Tile-at e kufirit e kane te njejtin QuadKey ne dy rajone.
    [Fact]
    public async Task TwoRegionsSharingAQuadKey_AreBothImported()
    {
        using var fx = new Fixture("Kosovo", "Albania");
        fx.AddTile("Kosovo", QuadKey, "2026-02-03", Buildings(0, 3));
        fx.AddTile("Albania", QuadKey, "2026-02-03", Buildings(10, 4));

        Assert.Equal(7, await fx.ImportAsync());
        Assert.Equal(0, await fx.ImportAsync());

        Assert.Equal([.. Buildings(0, 3), .. Buildings(10, 4)], await fx.StoredAsync());
    }

    /// Dy versione te dataset-it s'guxojne me u perzi ne nje tile: gjurmet e njejta
    /// kane konture pak ndryshe edhe do te dilnin dy here.
    [Fact]
    public async Task TileFromAnotherDatasetVersion_IsNotMixed_AndWarns()
    {
        using var fx = new Fixture();
        fx.AddTile("Kosovo", QuadKey, "2026-02-03", Buildings(0, 3));
        await fx.ImportAsync();

        fx.Handler.Clear();
        var newUrl = fx.AddTile("Kosovo", QuadKey, "2026-11-20", Buildings(0, 6));

        Assert.Equal(0, await fx.ImportAsync());
        Assert.Equal(Buildings(0, 3), await fx.StoredAsync());
        Assert.DoesNotContain(newUrl, fx.Handler.Requested);

        var warning = Assert.Single(fx.Logger.Warnings);
        Assert.Contains(QuadKey, warning);
        Assert.Contains("2026-02-03", warning);
        Assert.Contains("2026-11-20", warning);
    }

    private static string[] Buildings(int first, int count) =>
        [.. Enumerable.Range(first, count).Select(Building)];

    /// Koordinata me shume shifra, si ne dataset-in e vertete.
    private static string Building(int i)
    {
        var x = 20.787654321098765 + i * 0.001;
        var y = 42.746813579246813 + i * 0.001;

        string P(double lon, double lat) => string.Create(CultureInfo.InvariantCulture, $"[{lon:R},{lat:R}]");

        return $$"""{"type":"Polygon","coordinates":[[{{P(x, y)}},{{P(x + 1e-4, y)}},{{P(x + 1e-4, y + 1e-4)}},{{P(x, y + 1e-4)}},{{P(x, y)}}]]}""";
    }

    private sealed class Fixture : IDisposable
    {
        private readonly FootprintOptions _options;

        public TestDb Db { get; } = new();
        public TileHandler Handler { get; } = new();
        public ListLogger Logger { get; } = new();

        public Fixture(params string[] regions)
        {
            _options = new FootprintOptions
            {
                DatasetLinksUrl = LinksUrl,
                Regions = regions.Length > 0 ? regions : ["Kosovo"],
                ImportBatchSize = 2
            };

            // Tabela s'osht entitet EF, keshtu qe EnsureCreated s'e krijon.
            Db.Db.Database.ExecuteSqlRaw("""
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
                """);
        }

        public string AddTile(string region, string quadKey, string version, string[] geometries)
        {
            var url = $"https://footprints.test/global-buildings/{version}/{region}/{quadKey}.csv.gz";
            Handler.Tiles.Add((region, quadKey, url, geometries));
            return url;
        }

        public Task<int> ImportAsync() =>
            new FootprintImporter(Db.Db, new HttpClient(Handler), Options.Create(_options), Logger)
                .ImportAsync(CancellationToken.None);

        public Task<List<string>> StoredAsync() =>
            Db.Db.Database
                .SqlQueryRaw<string>("SELECT `GeoJson` AS `Value` FROM `BuildingFootprints` ORDER BY `Id`")
                .ToListAsync();

        public void Dispose() => Db.Dispose();
    }

    private sealed class TileHandler : HttpMessageHandler
    {
        public List<(string Region, string QuadKey, string Url, string[] Geometries)> Tiles { get; } = [];
        public Dictionary<string, int> BreakAfterLines { get; } = [];
        public List<string> Requested { get; } = [];

        public void Clear()
        {
            Tiles.Clear();
            Requested.Clear();
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.ToString();
            Requested.Add(url);

            HttpContent content;

            if (url == LinksUrl)
            {
                var csv = new StringBuilder("Location,QuadKey,Url,Size,UploadDate\n");
                foreach (var t in Tiles)
                    csv.Append(CultureInfo.InvariantCulture, $"{t.Region},{t.QuadKey},{t.Url},1KB,2026-02-03\n");

                content = new StringContent(csv.ToString());
            }
            else
            {
                var geometries = Tiles.Single(t => t.Url == url).Geometries;
                content = new StreamContent(BreakAfterLines.TryGetValue(url, out var lines)
                    ? new BrokenStream(Gzip(geometries.Take(lines)))
                    : new MemoryStream(Gzip(geometries)));
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }

        private static byte[] Gzip(IEnumerable<string> geometries)
        {
            using var buffer = new MemoryStream();

            using (var gzip = new GZipStream(buffer, CompressionMode.Compress, leaveOpen: true))
            {
                foreach (var g in geometries)
                {
                    var line = $$"""{"type":"Feature","properties":{"height":-1.0,"confidence":-1.0},"geometry":{{g}}}""";
                    gzip.Write(Encoding.UTF8.GetBytes(line + "\n"));
                }

                // Pa trailer kur lidhja keputet: Flush i ben rreshtat e lexueshem.
                gzip.Flush();
                return buffer.ToArray();
            }
        }
    }

    /// I jep bajtat qe ka, pastaj deshton si nje lidhje e keputur ne mes te shkarkimit.
    private sealed class BrokenStream(byte[] data) : MemoryStream(data)
    {
        public override int Read(byte[] buffer, int offset, int count) =>
            base.Read(buffer, offset, count) is var n and > 0 ? n : throw new IOException("Lidhja u keput.");

        // MemoryStream i trashëguar i kalon versionet me Span/Memory te Read(byte[]).
    }

    private sealed class ListLogger : ILogger<FootprintImporter>
    {
        public List<string> Warnings { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning) Warnings.Add(formatter(state, exception));
        }
    }
}
