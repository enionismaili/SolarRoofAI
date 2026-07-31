using Amazon.S3;
using Microsoft.EntityFrameworkCore;
using SolarRoofAI.Api.Persistence;
using SolarRoofAI.Api.Endpoints;
using SolarRoofAI.Api.Services;
using SolarRoofAI.Api.Services.Geometry;
using SolarRoofAI.Api.Services.Imagery;
using SolarRoofAI.Api.Services.Solar;
using SolarRoofAI.Api.Services.Auth;
using SolarRoofAI.Api.Services.Health;
using SolarRoofAI.Api.Services.Storage;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

// ---- Database ----
builder.Services.AddDbContext<SolarRoofDbContext>(options =>
{
    var cs = builder.Configuration.GetConnectionString("DefaultConnection");

    if (string.IsNullOrWhiteSpace(cs))
        throw new InvalidOperationException(
            "ConnectionStrings:DefaultConnection mungon. Vendose me: " +
            "dotnet user-secrets set \"ConnectionStrings:DefaultConnection\" \"<connection string>\"");

    // Version eksplicit ne vend te ServerVersion.AutoDetect(cs): AutoDetect hap lidhje me DB-ne
    // ne startup (app-i s'boot-on nese DB osht down) edhe ne design-time
    // (dotnet ef migrations add deshton pa DB te gjalle).
    var serverVersion = ServerVersion.Parse(
        builder.Configuration.GetValue<string>("Database:ServerVersion") ?? "8.0.36-mysql");

    options.UseMySql(cs, serverVersion, mySqlOptions => mySqlOptions.EnableRetryOnFailure());
});

builder.Services.AddOpenApi();

// ---- Analysis pipeline ----
builder.Services.AddSingleton<IAnalysisQueue, AnalysisQueue>();
builder.Services.AddScoped<IAnalysisProcessor, MockAnalysisProcessor>();
builder.Services.AddHostedService<AnalysisWorker>();
builder.Services.AddSingleton<IAnalysisEventHub, AnalysisEventHub>();

// Queue-ja osht in-memory: ne restart, ri-vendos 'Pending' dhe cliro 'Processing' te mbetura.
builder.Services.AddHostedService<AnalysisRecoveryService>();

// ---- Imagery provider (prej ku merret imazhi) ----
builder.Services.Configure<LocalImageryOptions>(opt =>
{
    opt.Path = Path.Combine(builder.Environment.ContentRootPath,
        builder.Configuration.GetValue<string>("Imagery:LocalPath") ?? "Assets/home.png");
});

var mapboxSection = builder.Configuration.GetSection(MapboxOptions.SectionName);
builder.Services.Configure<MapboxOptions>(mapboxSection);

var mapbox = mapboxSection.Get<MapboxOptions>() ?? new MapboxOptions();

if (mapbox.IsConfigured)
{
    builder.Services.AddHttpClient<IImageryProvider, MapboxImageryProvider>(client =>
    {
        client.BaseAddress = new Uri(mapbox.BaseUrl);
        client.Timeout = TimeSpan.FromSeconds(Math.Max(1, mapbox.TimeoutSeconds) + 5);
    });
}
else
{
    // Pa token -> foto lokale, qe dev-i te vazhdoje pa u bllokuar.
    builder.Services.AddScoped<IImageryProvider, LocalFileImageryProvider>();
}

// ---- Imagery store (ku ruhet imazhi) ----
var r2Section = builder.Configuration.GetSection(R2Options.SectionName);
builder.Services.Configure<R2Options>(r2Section);

var r2 = r2Section.Get<R2Options>() ?? new R2Options();

if (r2.IsConfigured)
{
    builder.Services.AddSingleton<IAmazonS3>(_ =>
    {
        var config = new AmazonS3Config
        {
            ServiceURL = r2.ServiceUrl,
            ForcePathStyle = true,        // R2 e kerkon path-style addressing
            AuthenticationRegion = "auto" // R2 s'ka regione; "auto" osht placeholder-i i kerkuar
        };

        return new AmazonS3Client(r2.AccessKeyId, r2.SecretAccessKey, config);
    });

    builder.Services.AddSingleton<IImageryStore, R2ImageryStore>();
}
else
{
    // Pa R2 credentials -> ruaji ne disk, qe dev-i te vazhdoje pa u bllokuar.
    builder.Services.Configure<LocalImageryStoreOptions>(opt =>
        opt.RootPath = Path.Combine(builder.Environment.ContentRootPath, "Storage", "imagery"));

    builder.Services.AddSingleton<IImageryStore, LocalFolderImageryStore>();
}

// ---- Roof geometry (gjurmet e ndertesave) ----
var footprintSection = builder.Configuration.GetSection(FootprintOptions.SectionName);
builder.Services.Configure<FootprintOptions>(footprintSection);

var footprints = footprintSection.Get<FootprintOptions>() ?? new FootprintOptions();

if (footprints.Enabled)
    builder.Services.AddScoped<IRoofGeometryProvider, MySqlFootprintProvider>();
else
    builder.Services.AddScoped<IRoofGeometryProvider, FakeRoofGeometryProvider>();

builder.Services.AddHttpClient<FootprintImporter>();

// ---- Solar ----
builder.Services.Configure<SolarEstimationOptions>(
    builder.Configuration.GetSection(SolarEstimationOptions.SectionName));

var pvgisSection = builder.Configuration.GetSection(PvgisOptions.SectionName);
builder.Services.Configure<PvgisOptions>(pvgisSection);

var pvgis = pvgisSection.Get<PvgisOptions>() ?? new PvgisOptions();

if (pvgis.Enabled)
{
    builder.Services.AddMemoryCache();

    builder.Services.AddHttpClient<ISolarProvider, PvgisSolarProvider>(client =>
    {
        client.BaseAddress = new Uri(pvgis.BaseUrl);
        client.Timeout = TimeSpan.FromSeconds(Math.Max(1, pvgis.TimeoutSeconds) + 5);
    });
}
else
{
    builder.Services.AddScoped<ISolarProvider, FakeSolarProvider>();
}

builder.Services.AddSingleton<ISolarEstimator, SolarEstimator>();

// ---- Auth (§12) ----
var authSection = builder.Configuration.GetSection(ApiKeyOptions.SectionName);
builder.Services.Configure<ApiKeyOptions>(authSection);

var auth = authSection.Get<ApiKeyOptions>() ?? new ApiKeyOptions();

// Nje API e hapur pa dashje ne prodhim osht ma keq se nje deploy qe deshton zhurmshem.
if (auth.Enabled && !auth.HasKeys && !builder.Environment.IsDevelopment())
{
    throw new InvalidOperationException(
        "Auth osht i aktivizuar po s'ka asnje API key. Vendos Auth__ApiKeys__0=<celes> " +
        "(ose Auth__Enabled=false, veq nese e din cka po bon).");
}

builder.Services
    .AddAuthentication(ApiKeyAuthenticationHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(
        ApiKeyAuthenticationHandler.SchemeName, _ => { });

builder.Services.AddAuthorization();

// ---- Rate limiting (§12.3) ----
var rateSection = builder.Configuration.GetSection(RateLimitOptions.SectionName);
builder.Services.Configure<RateLimitOptions>(rateSection);

var rate = rateSection.Get<RateLimitOptions>() ?? new RateLimitOptions();

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
    {
        if (!rate.Enabled)
            return RateLimitPartition.GetNoLimiter("off");

        // Health-checks kurre s'kufizohen: nje 429 mbi /health e bind orkestruesin
        // se container-i osht i semure edhe e vret pa nevoje.
        var path = context.Request.Path;

        if (path.StartsWithSegments("/health"))
            return RateLimitPartition.GetNoLimiter("health");

        // Ndaje sipas API key-t kur ka, perndryshe sipas IP-se.
        var partition = context.Request.Headers[auth.HeaderName].ToString();

        if (string.IsNullOrWhiteSpace(partition))
            partition = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        return RateLimitPartition.GetFixedWindowLimiter(partition, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = Math.Max(1, rate.PermitLimit),
            Window = TimeSpan.FromSeconds(Math.Max(1, rate.WindowSeconds)),
            QueueLimit = Math.Max(0, rate.QueueLimit),
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst
        });
    });
});

// ---- Health checks ----
builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("database", tags: ["ready"]);

var app = builder.Build();

// ---- Komanda e importit ----
// Nje here, jo endpoint: importi osht i shtrenjte edhe API-ja s'ka ende autentikim,
// keshtu qe s'guxon me kon i thirrshem prej rrjetit.
if (args.Contains("import-footprints", StringComparer.OrdinalIgnoreCase))
{
    using var scope = app.Services.CreateScope();
    var importer = scope.ServiceProvider.GetRequiredService<FootprintImporter>();

    var imported = await importer.ImportAsync(CancellationToken.None);

    app.Logger.LogInformation("Import i perfunduar: {Count} gjurme.", imported);
    return;
}

app.Logger.LogInformation("Imagery store: {Store}",
    r2.IsConfigured ? "Cloudflare R2" : "local folder (R2 s'osht konfiguruar)");

app.Logger.LogInformation("Solar provider: {Provider}",
    pvgis.Enabled ? $"PVGIS ({pvgis.BaseUrl})" : "fake (Pvgis:Enabled=false)");

app.Logger.LogInformation("Roof geometry: {Provider}",
    footprints.Enabled
        ? "Microsoft building footprints (MySQL)"
        : "fake (Footprints:Enabled=false)");

app.Logger.LogInformation("Auth: {Auth}",
    auth.Enabled ? $"API key ({auth.ApiKeys.Count(k => !string.IsNullOrWhiteSpace(k))} celesa)" : "FIKUR");

app.Logger.LogInformation("Rate limit: {Limit}",
    rate.Enabled ? $"{rate.PermitLimit}/{rate.WindowSeconds}s" : "FIKUR");

app.Logger.LogInformation("Imagery provider: {Provider}",
    mapbox.IsConfigured
        ? $"Mapbox ({mapbox.StyleOwner}/{mapbox.StyleId}, retina={mapbox.Retina})"
        : "local file (Mapbox:AccessToken s'osht vendosur)");

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();

    // Veq ne dev, ku launchSettings e jep nje port HTTPS. Ne container app-i degjon
    // veq HTTP dhe TLS mbaron te proxy-ja (Cloudflare/nginx); atje ky middleware
    // s'e gjen dot portin HTTPS edhe veq mbush log-un me warning per cdo kerkese.
    app.UseHttpsRedirection();
}

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

// Endpoint-et e analizave kerkojne API key.
app.MapAnalysesEndpoints().RequireAuthorization();

// Liveness: a osht gjalle procesi. S'prek DB-ne, keshtu qe nje DB poshte
// s'shkakton ri-startim te panevojshem te container-it.
app.MapHealthChecks("/health", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = _ => false
}).AllowAnonymous();

// Readiness: a mundet app-i me sherbye kerkesa reale (DB e arritshme).
app.MapHealthChecks("/health/ready", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready")
}).AllowAnonymous();

app.MapGet("/", () => Results.Ok(new {
    name = "SolarRoofAI.Api",
    status = "running",
    utc = DateTime.UtcNow
})).AllowAnonymous();

app.Run();
