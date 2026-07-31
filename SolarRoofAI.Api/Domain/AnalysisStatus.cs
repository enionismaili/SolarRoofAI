namespace SolarRoofAI.Api.Domain;

public static class AnalysisStatus
{
    public const string Pending = "Pending";
    public const string Processing = "Processing";
    public const string Completed = "Completed";
    public const string Failed = "Failed";

    public static readonly HashSet<string> All = new(StringComparer.OrdinalIgnoreCase)
    {
        Pending, Processing, Completed, Failed
    };

    /// Kthen true nese input-i osht status i njohur, dhe e jep ne casing-un kanonik.
    public static bool TryNormalize(string? input, out string status)
    {
        status = "";

        if (string.IsNullOrWhiteSpace(input))
            return false;

        if (!All.TryGetValue(input.Trim(), out var canonical))
            return false;

        status = canonical;
        return true;
    }
}