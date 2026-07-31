using Microsoft.EntityFrameworkCore;
using SolarRoofAI.Api.Persistence;
using SolarRoofAI.Api.Contracts;
using SolarRoofAI.Api.Domain;
using SolarRoofAI.Api.Services;

namespace SolarRoofAI.Api.Endpoints;

public static class AnalysesEndpoints
{
    public static IEndpointRouteBuilder MapAnalysesEndpoints(this IEndpointRouteBuilder app)    
    {
        var group = app.MapGroup("/api/analyses").WithTags("Analyses");

        group.MapPost("/", Create);
        group.MapGet("/", List);
        group.MapGet("/{id:guid}", GetById);
        group.MapPut("/{id:guid}/status", UpdateStatus);
        group.MapPost("/{id:guid}/segments", ReplaceSegments);
        group.MapDelete("/{id:guid}", Delete);
        group.MapPost("/{id:guid}/retry", Retry);

        return app;
    }

    static async Task<IResult> Create(CreateAnalysisRequest request, SolarRoofDbContext dbContext, IAnalysisQueue queue)
    {
        if(request.Latitude is < -90 or > 90)
            return Results.BadRequest("Latitude duhet të jetë në intervaln [-90, 90].");

        if(request.Longitude is < -180 or > 180)
            return Results.BadRequest("Longitude duhet të jetë në intervaln [-180, 180].");

        var analysis = new Analysis
        {
            Latitude = request.Latitude,
            Longitude = request.Longitude,
            Status = "Pending"
        };

        dbContext.Analyses.Add(analysis);
        await dbContext.SaveChangesAsync();
        await queue.EnqueueAsync(analysis.Id);

        var dto = new AnalysisDetailsDto
        (
            analysis.Id,
            analysis.Latitude,
            analysis.Longitude,
            analysis.CreatedAtUtc,
            analysis.Status,
            analysis.FailureReason,
            new List<RoofSegmentDto>()
        );

        return Results.Created($"/api/analyses/{analysis.Id}", dto);
    }
    static async Task<IResult> List(SolarRoofDbContext dbContext)
    {
        var items = await dbContext.Analyses
            .AsNoTracking()
            .OrderByDescending(a => a.CreatedAtUtc)
            .Select(a => new AnalysisListItem
            (
                a.Id,
                a.Latitude,
                a.Longitude,
                a.CreatedAtUtc,
                a.Status,
                a.RoofSegments.Count
            ))
            .ToListAsync();
        return Results.Ok(items);
    }
    static async Task<IResult> GetById(Guid id, SolarRoofDbContext dbContext)
    {
        var analysis = await dbContext.Analyses
            .AsNoTracking()
            .Include(a => a.RoofSegments)
            .FirstOrDefaultAsync(a => a.Id == id);

        if (analysis is null)
            return Results.NotFound();

        var dto = new AnalysisDetailsDto (
        
            analysis.Id,
            analysis.Latitude,
            analysis.Longitude,
            analysis.CreatedAtUtc,
            analysis.Status,
            analysis.FailureReason,
            analysis.RoofSegments
            .Select(rs => new RoofSegmentDto(rs.Id, rs.GeoJson, rs.AreaM2, rs.Confidence))
            .ToList()
        );      
        return Results.Ok(dto);
    }
    static async Task<IResult> UpdateStatus(Guid id, UpdateAnalysisStatusRequest request, SolarRoofDbContext dbContext)
    {
        if(string.IsNullOrWhiteSpace(request.Status))
            return Results.BadRequest("Status nuk duhet të jetë bosh.");

        var analysis = await dbContext.Analyses.FirstOrDefaultAsync(a => a.Id == id);
        if (analysis is null)
            return Results.NotFound();
        
        analysis.Status = request.Status.Trim();
        await dbContext.SaveChangesAsync();

        return Results.NoContent();
    }
    static async Task<IResult> ReplaceSegments(Guid id, UpsertRoofSegmentsRequest request, SolarRoofDbContext dbContext)
    {
        var analysis = await dbContext.Analyses.FirstOrDefaultAsync(a => a.Id == id);
        if (analysis is null)
            return Results.NotFound();
        
        var existing = await dbContext.RoofSegments
            .Where(rs => rs.AnalysisId == id)
            .ToListAsync();

        if(existing.Count > 0)
            dbContext.RoofSegments.RemoveRange(existing);

        var incoming = request.RoofSegments ?? new List<CreateRoofSegmentRequest>();

        var segments = incoming.Select(rs => new RoofSegment
        {
            AnalysisId = id,
            GeoJson = rs.GeoJson,
            AreaM2 = rs.AreaM2,
            Confidence = rs.Confidence
        }).ToList();

        if(segments.Count > 0)
            analysis.Status = "Completed";

        await dbContext.SaveChangesAsync();
        return Results.NoContent();       
            
    }
    static async Task<IResult> Delete(Guid id, SolarRoofDbContext dbContext)
    {
        var analysis = await dbContext.Analyses.FirstOrDefaultAsync(a => a.Id == id);
        if( analysis is null)
            return Results.NotFound();

        var segments = await dbContext.RoofSegments
            .Where(rs => rs.AnalysisId == id)
            .ToListAsync();
        
        if(segments.Count > 0)
            dbContext.RoofSegments.RemoveRange(segments);

        dbContext.Analyses.Remove(analysis);
        await dbContext.SaveChangesAsync();
        return Results.NoContent();
    }

    static async Task<IResult> Retry(Guid id, SolarRoofDbContext dbContext, IAnalysisQueue queue)
    {
        var analysis = await dbContext.Analyses.FirstOrDefaultAsync(a => a.Id == id);
        if (analysis is null)
            return Results.NotFound();
        
        if(analysis.Status == "Processing")
            return Results.BadRequest("Analiza eshte 'Processing', nuk mund te provohet prape.");

        if (analysis.Status != "Failed")
            return Results.BadRequest("Retry lejohet vetem kur statusi i analizes eshte 'Failed'.");

        //nese ka mbet naj segment n'gjysme, fshije komplet
        var segments = await dbContext.RoofSegments
            .Where(rs => rs.AnalysisId == id)
            .ToListAsync();

        if (segments.Count > 0)
            dbContext.RoofSegments.RemoveRange(segments);

        analysis.Status = "Pending";
        analysis.FailureReason = null;
        await dbContext.SaveChangesAsync();
        await queue.EnqueueAsync(analysis.Id);

        return Results.Accepted($"/api/analyses/{analysis.Id}", new { analysis.Id, status = "Pending" });
    }
}