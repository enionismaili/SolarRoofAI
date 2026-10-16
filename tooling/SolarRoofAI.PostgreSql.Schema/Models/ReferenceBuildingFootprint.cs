using NetTopologySuite.Geometries;

namespace SolarRoofAI.PostgreSql.Schema.Models;

/// <summary>Reference dataset geometry, independent of an analysis's historical snapshot.</summary>
public sealed class ReferenceBuildingFootprint
{
    public long Id { get; set; }
    public string QuadKey { get; set; } = "";
    public string? DatasetVersion { get; set; }
    public Geometry Geometry { get; set; } = null!;
    public double FootprintAreaM2 { get; set; }
    public string GeoJson { get; set; } = "";
}
