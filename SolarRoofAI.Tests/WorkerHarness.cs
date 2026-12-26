using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SolarRoofAI.Api.Domain;
using SolarRoofAI.Api.Persistence;
using SolarRoofAI.Api.Services;
using SolarRoofAI.Api.Services.Storage;

namespace SolarRoofAI.Tests;

/// Processor i shpejte, pa Task.Delay dhe pa provider-a te jashtem.
public sealed class FakeProcessor : IAnalysisProcessor
{
    public Exception? ThrowOnProcess { get; set; }

    public Func<Analysis, CancellationToken, Task>? BeforeProcess { get; set; }

    public async Task ProcessAnalysisAsync(Analysis analysis, CancellationToken cT)
    {
        if (BeforeProcess is not null) await BeforeProcess(analysis, cT);
        if (ThrowOnProcess is not null)
            throw ThrowOnProcess;

        analysis.ImageryBytes = [1, 2, 3, 4];
        analysis.ImageryContentType = "image/png";
        analysis.ImagerySource = "fake";

        analysis.RoofSegments =
        [
            new RoofSegment { AnalysisId = analysis.Id, GeoJson = "{\"type\":\"Polygon\"}", AreaM2 = 35.2, Confidence = 0.88 }
        ];

        analysis.SolarSummary = new SolarSummary
        {
            AnalysisId = analysis.Id,
            EstimatedKwhPerYear = 1000,
            PeakSunHoursPerDay = 4.2,
            EstimatedPanelsFit = 5,
            EstimatedSystemKw = 2.1,
            Provider = "fake"
        };

    }
}

public sealed class FakeImageryStore : IImageryStore
{
    public Dictionary<string, byte[]> Objects { get; } = new();

    public Task<string> PutAsync(Guid analysisId, byte[] bytes, string contentType, CancellationToken ct, Guid? attemptId = null)
    {
        var key = ImageryKeys.For(analysisId, contentType, attemptId);
        Objects[key] = bytes;
        return Task.FromResult(key);
    }

    public Task<StoredImagery?> GetAsync(string objectKey, CancellationToken ct) =>
        Task.FromResult(Objects.TryGetValue(objectKey, out var b)
            ? new StoredImagery(new MemoryStream(b), "image/png", b.Length)
            : null);

    public Task DeleteAsync(string objectKey, CancellationToken ct)
    {
        Objects.Remove(objectKey);
        return Task.CompletedTask;
    }
}

public sealed class WorkerHarness : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly ServiceProvider _provider;
    private readonly DbContextOptions<SolarRoofDbContext> _options;

    public AnalysisQueue Queue { get; } = new();
    public AnalysisEventHub Hub { get; } = new();
    public FakeImageryStore Store { get; } = new();
    public FakeProcessor Processor { get; } = new();

    public WorkerHarness()
    {
        // Separate connections avoid racing a polling reader against the worker's transaction.
        var connectionString = $"Data Source=worker-{Guid.NewGuid():N};Mode=Memory;Cache=Shared;Pooling=False";
        _connection = new SqliteConnection(connectionString);
        _connection.Open();

        _options = new DbContextOptionsBuilder<SolarRoofDbContext>().UseSqlite(connectionString).Options;

        using (var seed = new SolarRoofDbContext(_options))
            seed.Database.EnsureCreated();

        var services = new ServiceCollection();
        services.AddDbContext<SolarRoofDbContext>(o => o.UseSqlite(connectionString), ServiceLifetime.Scoped);
        services.AddScoped<IAnalysisProcessor>(_ => Processor);
        _provider = services.BuildServiceProvider();
    }

    public IServiceScopeFactory ScopeFactory => _provider.GetRequiredService<IServiceScopeFactory>();

    public SolarRoofDbContext NewContext() => new(_options);

    public AnalysisWorker CreateWorker(TimeSpan? processingTimeout = null) => new(
        Queue,
        _provider.GetRequiredService<IServiceScopeFactory>(),
        Store,
        Hub,
        NullLogger<AnalysisWorker>.Instance) { ProcessingTimeLimit = processingTimeout ?? AnalysisRecoveryService.ProcessingTimeout };

    public async Task<Analysis> SeedAsync(string status = AnalysisStatus.Pending)
    {
        await using var db = NewContext();
        var analysis = new Analysis { Latitude = 42.6629, Longitude = 21.1655, Status = status };
        db.Analyses.Add(analysis);
        await db.SaveChangesAsync();
        return analysis;
    }

    public async Task<Analysis> ReloadAsync(Guid id)
    {
        await using var db = NewContext();
        return await db.Analyses.AsNoTracking().FirstAsync(a => a.Id == id);
    }

    public void Dispose()
    {
        _provider.Dispose();
        _connection.Dispose();
    }
}
