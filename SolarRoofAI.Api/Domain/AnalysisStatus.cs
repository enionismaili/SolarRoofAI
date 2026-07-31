namespace SolarRoofAI.Api.Domain;

public static class AnalysisStatus
{
    public const string Pending = "Pending";
    public const string Processing = "Processing";

    /// Rezultati osht i paqarte — p.sh. disa ndertesa kandidate. §5.2.
    public const string NeedsReview = "NeedsReview";

    public const string Completed = "Completed";

    /// Perfundoi, po me kushte qe ia ulin besueshmerine — shih WarningCodes.
    public const string CompletedWithWarnings = "CompletedWithWarnings";

    public const string Failed = "Failed";
    public const string Cancelled = "Cancelled";

    public static readonly HashSet<string> All = new(StringComparer.OrdinalIgnoreCase)
    {
        Pending, Processing, NeedsReview, Completed, CompletedWithWarnings, Failed, Cancelled
    };

    /// Statuse ku analiza ka perfunduar me rezultat te perdorshem.
    public static bool IsSuccessful(string status) =>
        status is Completed or CompletedWithWarnings;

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

/// Kodet e deshtimit, te lexueshme prej makines. §10 — API-ja s'guxon me ekspozu
/// ex.Message si kontrate.
public static class AnalysisFailureCode
{
    public const string BuildingNotFound = "BuildingNotFound";
    public const string MultipleBuildingsFound = "MultipleBuildingsFound";
    public const string InvalidFootprintGeometry = "InvalidFootprintGeometry";
    public const string FootprintDatasetUnavailable = "FootprintDatasetUnavailable";
    public const string ImageryUnavailable = "ImageryUnavailable";
    public const string PvgisUnavailable = "PvgisUnavailable";
    public const string PvgisInvalidResponse = "PvgisInvalidResponse";
    public const string PanelLayoutFailed = "PanelLayoutFailed";
    public const string UnsupportedLocation = "UnsupportedLocation";
    public const string AnalysisTimedOut = "AnalysisTimedOut";

    /// Cdo gje e paparashikuar. Detajet shkojne ne log, jo te klienti.
    public const string UnexpectedError = "UnexpectedError";
}

/// Kushte qe s'e ndalin analizen po ia ulin besueshmerine. Kur ka ndonje,
/// statusi behet CompletedWithWarnings.
public static class AnalysisWarningCode
{
    /// Pika s'ra brenda asnje ndertese; osht marre ma e afërta.
    public const string FootprintNearestMatch = "FootprintNearestMatch";

    /// PVGIS s'u pergjigj; prodhimi vjen prej heuristikes lokale.
    public const string SolarProviderUnavailable = "SolarProviderUnavailable";
}
