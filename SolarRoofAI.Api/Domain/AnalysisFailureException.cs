namespace SolarRoofAI.Api.Domain;

/// Deshtim me kod te lexueshem prej makines, mesazh te sigurt publik edhe flamur
/// retryable. §10: klienti merr keto, jo tekstin e brendshem te perjashtimit.
public class AnalysisFailureException(
    string code,
    string publicMessage,
    bool retryable,
    string? diagnostic = null)
    : Exception(diagnostic ?? publicMessage)
{
    public string Code { get; } = code;

    /// Mesazh i sigurt per t'u kthyer nga API-ja.
    public string PublicMessage { get; } = publicMessage;

    /// A ka kuptim me e provu perseri pa nderhyrje.
    public bool Retryable { get; } = retryable;
}

public sealed class BuildingNotFoundException(double latitude, double longitude)
    : AnalysisFailureException(
        AnalysisFailureCode.BuildingNotFound,
        "S'u gjet asnje ndertese ne kete lokacion. Verifiko koordinatat ose zgjedh saktesisht catine.",
        retryable: false,
        diagnostic: string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"S'u gjet gjurme ndertese per ({latitude},{longitude})."));

public sealed class ImageryUnavailableException(string diagnostic)
    : AnalysisFailureException(
        AnalysisFailureCode.ImageryUnavailable,
        "Imazheria per kete lokacion s'osht e disponueshme per momentin.",
        retryable: true,
        diagnostic: diagnostic);
