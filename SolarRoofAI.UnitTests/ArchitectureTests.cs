using System.Xml.Linq;
using SolarRoofAI.Api.Domain;
using SolarRoofAI.Api.Services;
using SolarRoofAI.Api.Services.Solar;

namespace SolarRoofAI.UnitTests;

public sealed class ArchitectureTests
{
    private static readonly IReadOnlyDictionary<string, string[]> AllowedReferences =
        new Dictionary<string, string[]>
        {
            ["SolarRoofAI.Api"] = ["SolarRoofAI.Application", "SolarRoofAI.Domain", "SolarRoofAI.Infrastructure"],
            ["SolarRoofAI.Application"] = ["SolarRoofAI.Domain"],
            ["SolarRoofAI.Domain"] = [],
            ["SolarRoofAI.Infrastructure"] = ["SolarRoofAI.Application", "SolarRoofAI.Domain"]
        };

    [Theory]
    [InlineData("SolarRoofAI.Api")]
    [InlineData("SolarRoofAI.Application")]
    [InlineData("SolarRoofAI.Domain")]
    [InlineData("SolarRoofAI.Infrastructure")]
    public void ProductionProjectReferencesFollowApprovedBoundaries(string project)
    {
        Assert.Equal(AllowedReferences[project].Order(), References(project).Order());
    }

    [Fact]
    public void ProductionProjectGraphIsAcyclic()
    {
        var visiting = new HashSet<string>();
        var visited = new HashSet<string>();

        foreach (var project in AllowedReferences.Keys)
            Visit(project);

        void Visit(string project)
        {
            Assert.True(AllowedReferences.ContainsKey(project), $"Unexpected production dependency: {project}");
            if (visited.Contains(project)) return;

            Assert.True(visiting.Add(project), $"Circular project reference through {project}");
            foreach (var dependency in References(project))
                Visit(dependency);

            visiting.Remove(project);
            visited.Add(project);
        }
    }

    [Fact]
    public void DomainHasNoExternalPackageOrFrameworkDependencies()
    {
        var project = ReadProject("SolarRoofAI.Domain");
        Assert.Empty(project.Descendants("PackageReference"));
        Assert.Empty(project.Descendants("FrameworkReference"));
        Assert.Empty(project.Descendants("Reference"));
    }

    [Fact]
    public void RuntimeTypesBelongToTheirIntendedAssemblies()
    {
        var domain = typeof(Analysis).Assembly;
        var application = typeof(MockAnalysisProcessor).Assembly;
        var infrastructure = typeof(PvgisSolarProvider).Assembly;

        Assert.Equal("SolarRoofAI.Domain", domain.GetName().Name);
        Assert.Equal("SolarRoofAI.Application", application.GetName().Name);
        Assert.Equal("SolarRoofAI.Infrastructure", infrastructure.GetName().Name);
        Assert.Equal(application, typeof(IAnalysisProcessor).Assembly);
        Assert.Equal(application, typeof(ISolarProvider).Assembly);
        Assert.Equal(application, typeof(SolarEstimator).Assembly);

        // Also check emitted references, so changing a project file cannot mask
        // an accidental dependency introduced through an assembly reference.
        foreach (var assembly in new[] { domain, application, infrastructure })
        {
            var productionReferences = assembly.GetReferencedAssemblies()
                .Select(reference => reference.Name!)
                .Where(name => name.StartsWith("SolarRoofAI.", StringComparison.Ordinal));
            Assert.All(productionReferences,
                reference => Assert.Contains(reference, AllowedReferences[assembly.GetName().Name!]));
        }
    }

    private static XDocument ReadProject(string project) =>
        XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Architecture", $"{project}.csproj"));

    private static IEnumerable<string> References(string project) =>
        ReadProject(project).Descendants("ProjectReference")
            .Select(reference => Path.GetFileNameWithoutExtension(
                reference.Attribute("Include")!.Value.Replace('\\', '/')));
}
