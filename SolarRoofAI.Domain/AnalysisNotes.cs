using System.Text.Json;

namespace SolarRoofAI.Api.Domain;

/// Supozimet edhe paralajmerimet ruhen si JSON array ne nje kolone teksti.
/// Nje tabele e vecante s'do te shtonte asgje: kurre s'i pyesim, veq i kthejme.
public static class AnalysisNotes
{
    public static string? ToJson(IReadOnlyCollection<string>? notes) =>
        notes is null || notes.Count == 0 ? null : JsonSerializer.Serialize(notes);

    public static List<string> FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];

        try
        {
            return JsonSerializer.Deserialize<List<string>>(json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
