using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using Npgsql;
using SolarRoofAI.PostgreSql.Footprints;

namespace PostgreSqlSchemaTests;

/// <summary>Serves synthetic tiles in Microsoft's format. No test reaches the network.</summary>
public sealed class FootprintTiles : HttpMessageHandler
{
    public const string LinksUrl = "https://footprints.test/dataset-links.csv";
    /// <summary>The level 9 tile that holds the coordinates used below.</summary>
    public const string QuadKey = "120233301";

    private readonly List<(string Region, string QuadKey, string Url, byte[] File)> tiles = [];

    /// <summary>Cuts the connection after this many bytes of a tile.</summary>
    public int? DropAfterBytes { get; set; }
    public List<string> Downloaded { get; } = [];

    public FootprintTiles Add(
        IEnumerable<string> lines, string region = "Kosovo", string quadKey = QuadKey, string version = "2026-02-03")
        => AddFile(Gzip(lines), region, quadKey, version);

    public FootprintTiles AddFile(
        byte[] file, string region = "Kosovo", string quadKey = QuadKey, string version = "2026-02-03")
    {
        tiles.Add((region, quadKey, $"https://footprints.test/{version}/{region}/{quadKey}.csv.gz", file));
        return this;
    }

    public Task<IReadOnlyList<TileImport>> ImportAsync(NpgsqlDataSource database, double maxRejectedShare = 0.01) =>
        new PostgreSqlFootprintImporter(database, new HttpClient(this), new FootprintImportOptions
        {
            DatasetLinksUrl = LinksUrl,
            Regions = [.. tiles.Select(t => t.Region).Distinct()],
            MaxRejectedShare = maxRejectedShare
        }).ImportAsync();

    public static byte[] Gzip(IEnumerable<string> lines)
    {
        using var buffer = new MemoryStream();
        using (var gzip = new GZipStream(buffer, CompressionMode.Compress))
            foreach (var line in lines) gzip.Write(Encoding.UTF8.GetBytes(line + "\n"));
        return buffer.ToArray();
    }

    public static IEnumerable<string> Buildings(int first, int count) => Enumerable.Range(first, count).Select(Building);

    /// <summary>A square of about 10 m, with as many digits as the real dataset.</summary>
    public static string Building(int i)
    {
        double x = 20.787654321098765 + i % 100 * 0.001, y = 42.746813579246813 + i / 100 * 0.001;
        return Feature($"[[{P(x, y)},{P(x + 1e-4, y)},{P(x + 1e-4, y + 1e-4)},{P(x, y + 1e-4)},{P(x, y)}]]");
    }

    public static string Feature(string coordinates, string type = "Polygon", string extra = "") =>
        $$$"""{"type":"Feature","properties":{"height":-1.0,"confidence":-1.0},"geometry":{"type":"{{{type}}}","coordinates":{{{coordinates}}}}{{{extra}}}}""";

    private static string P(double lon, double lat) => string.Create(CultureInfo.InvariantCulture, $"[{lon:R},{lat:R}]");

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var url = request.RequestUri!.ToString();
        HttpContent content;

        if (url == LinksUrl)
        {
            content = new StringContent("Location,QuadKey,Url,Size,UploadDate\n" +
                string.Concat(tiles.Select(t => $"{t.Region},{t.QuadKey},{t.Url},1KB,2026-02-03\n")));
        }
        else
        {
            Downloaded.Add(url);
            var file = tiles.Single(t => t.Url == url).File;
            content = new StreamContent(DropAfterBytes is { } bytes && bytes < file.Length ? new DroppedStream(file[..bytes]) : new MemoryStream(file));
        }

        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
    }

    private sealed class DroppedStream(byte[] data) : MemoryStream(data)
    {
        public override int Read(byte[] buffer, int offset, int count) =>
            base.Read(buffer, offset, count) is var n and > 0 ? n : throw new IOException("Connection dropped.");
    }
}
