using Microsoft.EntityFrameworkCore;
using SolarRoofAI.Api.Persistence;
using SolarRoofAI.Api.Contracts;
using SolarRoofAI.Api.Domain;
using SolarRoofAI.Api.Endpoints;



var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<SolarRoofDbContext>(options =>
{
    var cs = builder.Configuration.GetConnectionString("DefaultConnection");
    options.UseMySql(cs, ServerVersion.AutoDetect(cs),
        mySqlOptions => mySqlOptions.EnableRetryOnFailure());
});

builder.Services.AddOpenApi();

builder.Services.AddSingleton<SolarRoofAI.Api.Services.IAnalysisQueue, SolarRoofAI.Api.Services.AnalysisQueue>();
builder.Services.AddScoped<SolarRoofAI.Api.Services.IAnalysisProcessor, SolarRoofAI.Api.Services.MockAnalysisProcessor>();
builder.Services.AddHostedService<SolarRoofAI.Api.Services.AnalysisWorker>();
builder.Services.AddScoped<SolarRoofAI.Api.Services.Imagery.IImageryProvider, SolarRoofAI.Api.Services.Imagery.FakeImageryProvider>();


var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.MapAnalysesEndpoints();

app.MapGet("/", () => Results.Ok(new {
    name = "SolarRoofAI.Api",
    status = "running",
    utc = DateTime.UtcNow
}));

app.Run();

