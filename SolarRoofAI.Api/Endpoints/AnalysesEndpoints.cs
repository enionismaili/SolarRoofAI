using System.Linq;
using Microsoft.EntityFrameworkCore;
using SolarRoofAI.Api.Persistence;
using SolarRoofAI.Api.Contracts;
using SolarRoofAI.Api.Domain;
using SolarRoofAI.Api.Services;
using SolarRoofAI.Api.Services.Storage;
using System.Text.Json;

namespace SolarRoofAI.Api.Endpoints;

public static class AnalysesEndpoints
{
    /// Kthen grupin, jo builder-in, qe thirresi t'i shtoje konventa si RequireAuthorization.
    public static RouteGroupBuilder MapAnalysesEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/analyses").WithTags("Analyses");

        group.MapPost("/", Create);
        group.MapGet("/", List);
        group.MapGet("/{id:guid}", GetById);
        group.MapGet("/{id:guid}/imagery", GetImagery);
        group.MapPut("/{id:guid}/status", UpdateStatus);
        group.MapPost("/{id:guid}/segments", ReplaceSegments);
        group.MapDelete("/{id:guid}", Delete);
        group.MapPost("/{id:guid}/retry", Retry);
        group.MapPost("/{id:guid}/recalculate-solar", RecalculateSolar);
        group.MapGet("/{id:guid}/imagery/meta", GetImageryMeta);
        group.MapGet("/{id:guid}/status", GetStatus);
        group.MapGet("/{id:guid}/events", GetEvents);

        return group;
    }

    internal static async Task<IResult> Create(CreateAnalysisRequest request, SolarRoofDbContext dbContext, IAnalysisQueue queue)
    {
        if(!double.IsFinite(request.Latitude) || request.Latitude is < -90 or > 90)
            return Results.BadRequest("Latitude duhet të jetë në intervaln [-90, 90].");

        if(!double.IsFinite(request.Longitude) || request.Longitude is < -180 or > 180)
            return Results.BadRequest("Longitude duhet të jetë në intervaln [-180, 180].");

        var analysis = new Analysis
        {
            Latitude = request.Latitude,
            Longitude = request.Longitude,
            Status = AnalysisStatus.Pending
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
            analysis.FailureCode,
            analysis.FailureRetryable,
            [],
            null,
            new List<RoofSegmentDto>(),
            null,
            null,
            [],
            []
        );

        return Results.Created($"/api/analyses/{analysis.Id}", dto);
    }
    internal const int DefaultPageSize = 20;
    internal const int MaxPageSize = 100;

    internal static async Task<IResult> List(SolarRoofDbContext dbContext, int? page, int? pageSize)
    {
        // Clamp ne vend te 400-s: nje liste s'ka pse me thye klientin per parametra te keqij.
        var currentPage = page is null or < 1 ? 1 : page.Value;
        var size = pageSize is null or < 1 ? DefaultPageSize : Math.Min(pageSize.Value, MaxPageSize);

        var query = dbContext.Analyses.AsNoTracking();

        var totalCount = await query.CountAsync();

        var items = await query
            .OrderByDescending(a => a.CreatedAtUtc)
            .ThenByDescending(a => a.Id)          // rend stabil kur CreatedAtUtc perputhet
            .Skip((currentPage - 1) * size)
            .Take(size)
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

        var totalPages = (int)Math.Ceiling(totalCount / (double)size);

        return Results.Ok(new PagedResult<AnalysisListItem>(items, currentPage, size, totalCount, totalPages));
    }
    internal static async Task<IResult> GetById(Guid id, SolarRoofDbContext dbContext)
    {
        var analysis = await dbContext.Analyses
            .AsNoTracking()
            .Include(a => a.RoofSegments)
            .Include(a => a.SolarSummary)
            .Include(a => a.BuildingFootprint)
            .Include(a => a.RoofModel)
            .FirstOrDefaultAsync(a => a.Id == id);

        if (analysis is null)
            return Results.NotFound();

        var segments = analysis.RoofSegments
            .Select(rs => new RoofSegmentDto(rs.Id, rs.GeoJson, rs.AreaM2, rs.Confidence))
            .ToList();

        var f = analysis.BuildingFootprint;
        var r = analysis.RoofModel;

        var dto = new AnalysisDetailsDto(
            analysis.Id,
            analysis.Latitude,
            analysis.Longitude,
            analysis.CreatedAtUtc,
            analysis.Status,
            analysis.FailureReason,
            analysis.FailureCode,
            analysis.FailureRetryable,
            AnalysisNotes.FromJson(analysis.WarningCodesJson),
            null,
            segments,
            f is null ? null : new BuildingFootprintDto(
                f.GeoJson, f.FootprintAreaM2, f.Source, f.DatasetVersion,
                f.SelectionMethod, f.MatchDistanceM, f.SelectionConfidence),
            r is null ? null : new RoofModelDto(
                r.Method, r.EstimatedRoofSurfaceAreaM2, r.UsableAreaM2,
                r.TiltDeg, r.AzimuthDegNorthClockwise, r.Confidence),
            AnalysisNotes.FromJson(analysis.AssumptionsJson),
            AnalysisNotes.FromJson(analysis.WarningsJson)
        );

        if (analysis.SolarSummary is not null)
        {
            dto = dto with
            {
                SolarSummary = new SolarSummaryDto(
                    analysis.SolarSummary.Id,
                    analysis.SolarSummary.AnalysisId,
                    analysis.SolarSummary.EstimatedKwhPerYear,
                    analysis.SolarSummary.PeakSunHoursPerDay,
                    analysis.SolarSummary.EstimatedPanelsFit,
                    analysis.SolarSummary.EstimatedSystemKw,
                    analysis.SolarSummary.Provider,
                    PanelCountMethod.AreaHeuristic,
                    analysis.SolarSummary.SpecificYieldKwhPerKwp,
                    analysis.SolarSummary.Scenario,
                    analysis.SolarSummary.ScenarioTiltDeg,
                    analysis.SolarSummary.ScenarioPvgisAspect
                )
            };
        }
        return Results.Ok(dto);
    }
    internal static async Task<IResult> UpdateStatus(Guid id, UpdateAnalysisStatusRequest request, SolarRoofDbContext dbContext)
    {
        if(string.IsNullOrWhiteSpace(request.Status))
            return Results.BadRequest("Status nuk duhet të jetë bosh.");

        if (!AnalysisStatus.TryNormalize(request.Status, out var status))
            return Results.BadRequest(
                $"Status '{request.Status.Trim()}' s'osht valid. Te lejuara: {string.Join(", ", AnalysisStatus.All)}.");

        var analysis = await dbContext.Analyses.FirstOrDefaultAsync(a => a.Id == id);
        if (analysis is null)
            return Results.NotFound();

        if (analysis.Status == status) return Results.NoContent();
        if (status != AnalysisStatus.Cancelled ||
            analysis.Status is not (AnalysisStatus.Pending or AnalysisStatus.Processing))
            return Results.Conflict("Ky tranzicion nuk lejohet. Perdore retry, segments ose recalculate-solar.");

        analysis.Status = status;
        analysis.Revision = Guid.NewGuid();
        analysis.CompletedAtUtc = null;
        analysis.FailedAtUtc = null;
        analysis.FailureReason = null;
        analysis.FailureCode = null;
        analysis.FailureRetryable = null;
        if (!await SaveMutationAsync(dbContext)) return Results.Conflict("Analiza ndryshoi; provo perseri.");

        return Results.NoContent();
    }
    internal static async Task<IResult> ReplaceSegments(
        Guid id,
        UpsertRoofSegmentsRequest request,
        SolarRoofDbContext dbContext,
        Microsoft.Extensions.Options.IOptions<SolarRoofAI.Api.Services.Solar.SolarEstimationOptions> solarOptions)
    {
        var validationError = AnalysisInputValidator.Validate(request);
        if (validationError is not null) return Results.BadRequest(validationError);

        var analysis = await dbContext.Analyses
            .Include(a => a.RoofModel)
            .Include(a => a.SolarSummary)
            .FirstOrDefaultAsync(a => a.Id == id);
        if (analysis is null)
            return Results.NotFound();
        
        if (analysis.Status is AnalysisStatus.Pending or AnalysisStatus.Processing)
            return Results.Conflict("Anulo ose prit perfundimin e analizes para redaktimit.");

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

        if (segments.Count > 0)
            dbContext.RoofSegments.AddRange(segments);

        // Modeli C: gjeometria e vizatuar prej perdoruesit e zevendeson gjurmen 2D.
        // Orientimi edhe forma jane zgjidhur prej tij, keshtu qe mbetet veq setback-u.
        if (segments.Count > 0)
        {
            var roofSurfaceM2 = segments.Sum(x => x.AreaM2);
            var usableM2 = roofSurfaceM2 *
                Math.Clamp(solarOptions.Value.DrawnRoofUsableFactor, 0, 1);

            // Celesi osht Guid i vendosur nga klienti, keshtu qe EF-i nje entitet te ri
            // te lidhur me navigation e merr si ekzistues edhe leshon UPDATE. Shtoje shprehimisht.
            if (analysis.RoofModel is null)
            {
                analysis.RoofModel = new SolarRoofAI.Api.Domain.RoofModel { AnalysisId = id };
                dbContext.RoofModels.Add(analysis.RoofModel);
            }

            analysis.RoofModel.Method = SolarRoofAI.Api.Domain.RoofModelMethod.UserSupplied;
            analysis.RoofModel.EstimatedRoofSurfaceAreaM2 = Math.Round(roofSurfaceM2, 2);
            analysis.RoofModel.UsableAreaM2 = Math.Round(usableM2, 2);
            analysis.RoofModel.TiltDeg = request.TiltDeg;
            analysis.RoofModel.AzimuthDegNorthClockwise = request.AzimuthDegNorthClockwise;
            analysis.RoofModel.Confidence = SolarRoofAI.Api.Domain.RoofModelConfidence.Medium;

            analysis.AssumptionsJson = SolarRoofAI.Api.Domain.AnalysisNotes.ToJson(
            [
                "Gjeometria e catise osht dhene prej perdoruesit, jo prej dataset-it.",
                $"Siperfaqja e instalueshme osht {(solarOptions.Value.DrawnRoofUsableFactor * 100):0.#}% e faqeve te vizatuara (setback edhe pengesa).",
                request.TiltDeg is null
                    ? "Pjerresia s'osht dhene; prodhimi perdor skenarin e konfiguruar."
                    : $"Pjerresia osht dhene prej perdoruesit: {request.TiltDeg}°.",
                request.AzimuthDegNorthClockwise is null
                    ? "Orientimi s'osht dhene; prodhimi perdor skenarin e konfiguruar."
                    : $"Orientimi osht dhene prej perdoruesit: {request.AzimuthDegNorthClockwise}° (0=veri, orar).",
            ]);

            analysis.WarningsJson = SolarRoofAI.Api.Domain.AnalysisNotes.ToJson(
            [
                "Ky osht vleresim paraprak, jo projekt inxhinierik.",
                "Numri i paneleve osht nxjerre me pjesetim siperfaqeje, pa panel packing gjeometrik.",
                "Hijezimi prej ndertesave ose pemeve s'osht modeluar.",
            ]);
        }

        // Invalidate all derived output, including when the last segment is removed.
        if (analysis.SolarSummary is not null)
            dbContext.SolarSummaries.Remove(analysis.SolarSummary);
        if (segments.Count == 0)
        {
            if (analysis.RoofModel is not null) dbContext.RoofModels.Remove(analysis.RoofModel);
            analysis.AssumptionsJson = null;
            analysis.WarningsJson = null;
        }
        analysis.Status = AnalysisStatus.NeedsReview;
        analysis.Revision = Guid.NewGuid();
        analysis.CompletedAtUtc = null;
        analysis.FailedAtUtc = null;
        analysis.FailureReason = null;
        analysis.FailureCode = null;
        analysis.FailureRetryable = null;
        analysis.WarningCodesJson = null;
        if (!await SaveMutationAsync(dbContext)) return Results.Conflict("Analiza ndryshoi; provo perseri.");
        return Results.NoContent();
    }
    internal static async Task<IResult> Delete(Guid id, SolarRoofDbContext dbContext, IImageryStore imageryStore, CancellationToken ct)
    {
        var analysis = await dbContext.Analyses.FirstOrDefaultAsync(a => a.Id == id, ct);
        if( analysis is null)
            return Results.NotFound();

        var segments = await dbContext.RoofSegments
            .Where(rs => rs.AnalysisId == id)
            .ToListAsync(ct);

        if(segments.Count > 0)
            dbContext.RoofSegments.RemoveRange(segments);

        // Mos u mbeshtet te cascade e DB-se: pa foreign keys keta rreshta do te mbesnin
        // pa analize.
        dbContext.SolarSummaries.RemoveRange(
            await dbContext.SolarSummaries.Where(s => s.AnalysisId == id).ToListAsync(ct));
        dbContext.RoofModels.RemoveRange(
            await dbContext.RoofModels.Where(r => r.AnalysisId == id).ToListAsync(ct));
        dbContext.BuildingFootprints.RemoveRange(
            await dbContext.BuildingFootprints.Where(f => f.AnalysisId == id).ToListAsync(ct));

        var objectKey = analysis.ImageryObjectKey;

        dbContext.Analyses.Remove(analysis);
        if (!await SaveMutationAsync(dbContext, ct)) return Results.Conflict("Analiza ndryshoi; provo perseri.");

        // Fshije objektin mas DB-se: nese kjo deshton, mbetet orphan ne storage,
        // s'mbetet rresht ne DB qe pikon te ni objekt te fshire.
        if (!string.IsNullOrWhiteSpace(objectKey))
            await imageryStore.DeleteAsync(objectKey, ct);

        return Results.NoContent();
    }

    internal static async Task<IResult> Retry(Guid id, SolarRoofDbContext dbContext, IAnalysisQueue queue)
    {
        var analysis = await dbContext.Analyses.FirstOrDefaultAsync(a => a.Id == id);
        if (analysis is null)
            return Results.NotFound();
        
        if(analysis.Status == AnalysisStatus.Processing)
            return Results.BadRequest("Analiza eshte 'Processing', nuk mund te provohet prape.");

        if (analysis.Status != AnalysisStatus.Failed)
            return Results.BadRequest("Retry lejohet vetem kur statusi i analizes eshte 'Failed'.");

        //nese ka mbet naj segment n'gjysme, fshije komplet
        var segments = await dbContext.RoofSegments
            .Where(rs => rs.AnalysisId == id)
            .ToListAsync();

        if (segments.Count > 0)
            dbContext.RoofSegments.RemoveRange(segments);

        analysis.Status = AnalysisStatus.Pending;
        analysis.Revision = Guid.NewGuid();
        analysis.StartedAtUtc = null;
        analysis.CompletedAtUtc = null;
        analysis.FailedAtUtc = null;
        analysis.FailureReason = null;
        analysis.FailureCode = null;
        analysis.FailureRetryable = null;
        analysis.WarningCodesJson = null;
        if (!await SaveMutationAsync(dbContext)) return Results.Conflict("Analiza ndryshoi; provo perseri.");
        await queue.EnqueueAsync(analysis.Id);

        return Results.Accepted($"/api/analyses/{analysis.Id}", new { analysis.Id, analysis.Status });
    }

    internal static async Task<IResult> GetImagery(Guid id, SolarRoofDbContext dbContext, IImageryStore imageryStore, CancellationToken ct)
    {
        // Veq key-i + content type — pa e terhek BLOB-in e vjeter pa nevoje.
        var analysis = await dbContext.Analyses
            .AsNoTracking()
            .Where(a => a.Id == id)
            .Select(a => new { a.ImageryObjectKey, a.ImageryContentType })
            .FirstOrDefaultAsync(ct);

        if (analysis is null)
            return Results.NotFound();

        if (!string.IsNullOrWhiteSpace(analysis.ImageryObjectKey))
        {
            var stored = await imageryStore.GetAsync(analysis.ImageryObjectKey, ct);

            if (stored is null)
                return Results.NotFound("Imagery object nuk u gjet ne storage.");

            return Results.Stream(stored.Content, stored.ContentType);
        }

        // LEGACY: rreshtat e shkruar para kalimit ne R2 e kane imazhin si BLOB ne DB.
        var legacyBytes = await dbContext.Analyses
            .AsNoTracking()
            .Where(a => a.Id == id)
            .Select(a => a.ImageryBytes)
            .FirstOrDefaultAsync(ct);

        if (legacyBytes is null || legacyBytes.Length == 0)
            return Results.NotFound("Imagery nuk është ruajtur për këtë analizë.");

        return Results.File(legacyBytes, analysis.ImageryContentType ?? "application/octet-stream");
    }

    internal static async Task<IResult> RecalculateSolar(Guid id, SolarRoofDbContext dbContext, SolarRoofAI.Api.Services.Solar.ISolarProvider solarProvider, SolarRoofAI.Api.Services.Solar.ISolarEstimator solarEstimator, Microsoft.Extensions.Options.IOptions<SolarRoofAI.Api.Services.Solar.SolarEstimationOptions> solarOptions, CancellationToken ct)
    {
        var analysis = await dbContext.Analyses
            .Include(a => a.RoofSegments)
            .Include(a => a.SolarSummary)
            .Include(a => a.RoofModel)
            .FirstOrDefaultAsync(a => a.Id == id, ct);

        if (analysis is null)
            return Results.NotFound();

        if (analysis.Status is not (AnalysisStatus.NeedsReview or AnalysisStatus.Completed or AnalysisStatus.CompletedWithWarnings))
            return Results.Conflict("Rillogaritja kerkon nje analize te perfunduar ose NeedsReview.");
        if (analysis.RoofModel is null)
            return Results.Conflict("Mungon modeli i catise. Jep segmente te vlefshme para rillogaritjes.");

        // Segmentet e vizatuara jane siperfaqe REALE catie: mbetet veq setback-u,
        // jo faktori i Modelit A qe mbulon edhe orientimin.
        var usableAreaM2 = analysis.RoofSegments.Count > 0
            ? analysis.RoofSegments.Sum(s => s.AreaM2) *
              Math.Clamp(solarOptions.Value.DrawnRoofUsableFactor, 0, 1)
            : analysis.RoofModel?.UsableAreaM2 ?? 0;

        // burimi diellor merret prej solarProvider; llogaritja tjeter osht e njejta
        // qe perdor edhe worker-i — nje kopje e vetme.
        // Kendet e dhena prej perdoruesit e mbivendosin skenarin e konfiguruar.
        var resource = await solarProvider.GetResourceAsync(
            new SolarRoofAI.Api.Services.Solar.SolarQuery(
                analysis.Latitude,
                analysis.Longitude,
                analysis.RoofModel?.TiltDeg,
                analysis.RoofModel?.AzimuthDegNorthClockwise),
            ct);
        var solar = solarEstimator.EstimateFromArea(usableAreaM2, resource);

        // upsert SolarSummary
        if (analysis.SolarSummary is null)
        {
            analysis.SolarSummary = new SolarSummary { AnalysisId = analysis.Id };
            dbContext.SolarSummaries.Add(analysis.SolarSummary);
        }

        analysis.SolarSummary.EstimatedPanelsFit = solar.EstimatedPanelsFit;
        analysis.SolarSummary.EstimatedSystemKw = solar.EstimatedSystemKw;
        analysis.SolarSummary.PeakSunHoursPerDay = solar.PeakSunHoursPerDay;
        analysis.SolarSummary.EstimatedKwhPerYear = solar.EstimatedKwhPerYear;
        analysis.SolarSummary.Provider = solar.Provider;

        // Perndryshe metadata e skenarit mbetet e llogaritjes se meparshme.
        analysis.SolarSummary.SpecificYieldKwhPerKwp = resource?.SpecificYieldKwhPerKwp;
        analysis.SolarSummary.Scenario = resource?.Scenario;
        analysis.SolarSummary.ScenarioTiltDeg = resource?.TiltDeg;
        analysis.SolarSummary.ScenarioPvgisAspect = resource?.PvgisAspect;

        var codes = AnalysisNotes.FromJson(analysis.WarningCodesJson);
        codes.RemoveAll(code => code == AnalysisWarningCode.SolarProviderUnavailable);
        if (resource?.SpecificYieldKwhPerKwp is not > 0)
            codes.Add(AnalysisWarningCode.SolarProviderUnavailable);
        analysis.WarningCodesJson = AnalysisNotes.ToJson(codes);
        analysis.Status = codes.Count > 0 ? AnalysisStatus.CompletedWithWarnings : AnalysisStatus.Completed;
        analysis.CompletedAtUtc = DateTime.UtcNow;
        analysis.FailedAtUtc = null;
        analysis.FailureReason = null;
        analysis.FailureCode = null;
        analysis.FailureRetryable = null;
        analysis.Revision = Guid.NewGuid();
        if (!await SaveMutationAsync(dbContext, ct)) return Results.Conflict("Analiza ndryshoi; rillogarite perseri.");

        // ktheje komplet analysis dto (qe me i pa edhe segments + solarSummary)
        var segments = analysis.RoofSegments
            .Select(rs => new RoofSegmentDto(rs.Id, rs.GeoJson, rs.AreaM2, rs.Confidence))
            .ToList();

        var dto = new AnalysisDetailsDto(
            analysis.Id,
            analysis.Latitude,
            analysis.Longitude,
            analysis.CreatedAtUtc,
            analysis.Status,
            analysis.FailureReason,
            analysis.FailureCode,
            analysis.FailureRetryable,
            AnalysisNotes.FromJson(analysis.WarningCodesJson),
            new SolarSummaryDto(
                analysis.SolarSummary.Id,
                analysis.SolarSummary.AnalysisId,
                analysis.SolarSummary.EstimatedKwhPerYear,
                analysis.SolarSummary.PeakSunHoursPerDay,
                analysis.SolarSummary.EstimatedPanelsFit,
                analysis.SolarSummary.EstimatedSystemKw,
                analysis.SolarSummary.Provider,
                PanelCountMethod.AreaHeuristic,
                analysis.SolarSummary.SpecificYieldKwhPerKwp,
                analysis.SolarSummary.Scenario,
                analysis.SolarSummary.ScenarioTiltDeg,
                analysis.SolarSummary.ScenarioPvgisAspect
            ),
            segments,
            null,
            analysis.RoofModel is null ? null : new RoofModelDto(
                analysis.RoofModel.Method,
                analysis.RoofModel.EstimatedRoofSurfaceAreaM2,
                analysis.RoofModel.UsableAreaM2,
                analysis.RoofModel.TiltDeg,
                analysis.RoofModel.AzimuthDegNorthClockwise,
                analysis.RoofModel.Confidence),
            AnalysisNotes.FromJson(analysis.AssumptionsJson),
            AnalysisNotes.FromJson(analysis.WarningsJson)
        );

        return Results.Ok(dto);
    }

    internal static async Task<IResult> GetImageryMeta(Guid id, SolarRoofDbContext dbContext, SolarRoofAI.Api.Services.Imagery.IImageryProvider imagery, CancellationToken ct)
    {
        var analysis = await dbContext.Analyses
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == id, ct);

        if (analysis is null)
            return Results.NotFound();

        var meta = await imagery.GetRoofImageryMetaAsync(
            new SolarRoofAI.Api.Services.Imagery.ImageryRequest(analysis.Latitude, analysis.Longitude),
            ct);

        return Results.Ok(new ImageryMetaDto(
            meta.HasImagery,
            meta.ContentType,
            meta.Source,
            meta.CapturedAtUtc
        ));
    }

    internal static async Task<IResult> GetStatus(Guid id, SolarRoofDbContext dbContext)
    {
        // Projeksioni behet ne SQL, keshtu qe JSON-i i kodeve deserializohet pas materializimit.
        var row = await dbContext.Analyses
            .AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new
            {
                x.Id,
                x.Status,
                x.CreatedAtUtc,
                x.StartedAtUtc,
                x.CompletedAtUtc,
                x.FailedAtUtc,
                x.FailureReason,
                x.FailureCode,
                x.FailureRetryable,
                x.WarningCodesJson
            })
            .FirstOrDefaultAsync();

        if (row is null) return Results.NotFound();

        return Results.Ok(new AnalysisStatusDto(
            row.Id,
            row.Status,
            row.CreatedAtUtc,
            row.StartedAtUtc,
            row.CompletedAtUtc,
            row.FailedAtUtc,
            row.FailureReason,
            row.FailureCode,
            row.FailureRetryable,
            AnalysisNotes.FromJson(row.WarningCodesJson)));
    }


    private static async Task<bool> SaveMutationAsync(SolarRoofDbContext db, CancellationToken ct = default)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }

    internal static async Task GetEvents(HttpContext ctx, Guid id, IAnalysisEventHub hub, CancellationToken ct)
    {
        ctx.Response.Headers["Content-Type"] = "text/event-stream";
        ctx.Response.Headers["Cache-Control"] = "no-cache";
        ctx.Response.Headers["Connection"] = "keep-alive";

        await ctx.Response.Body.FlushAsync(ct);

        var jsonOptions = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

        await foreach (var ev in hub.Subscribe(id, ct))
        {
            var json = JsonSerializer.Serialize(ev, jsonOptions);

            // SSE format
            await ctx.Response.WriteAsync($"event: {ev.Type}\n", ct);
            await ctx.Response.WriteAsync($"data: {json}\n\n", ct);
            await ctx.Response.Body.FlushAsync(ct);
        }
    }
    
}