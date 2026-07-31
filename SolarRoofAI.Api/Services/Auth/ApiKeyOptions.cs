namespace SolarRoofAI.Api.Services.Auth;

/// Lidhet me seksionin "Auth" ne appsettings.
///
/// Celesat vijne prej user-secrets ose environment variables, kurre prej
/// appsettings te versionuar (§12.1). Nje celes i vetem mjafton per fillim;
/// lista lejon rrotullim pa nderprerje.
public sealed class ApiKeyOptions
{
    public const string SectionName = "Auth";

    /// Fike VETEM per zhvillim lokal. Ne Production, nese osht true edhe s'ka
    /// celesa, app-i refuzon me u ngritur — nje API e hapur pa dashje osht ma keq
    /// se nje deploy qe deshton zhurmshem.
    public bool Enabled { get; set; } = true;

    public string HeaderName { get; set; } = "X-API-Key";

    /// Environment: Auth__ApiKeys__0=...  Auth__ApiKeys__1=...
    public string[] ApiKeys { get; set; } = [];

    public bool HasKeys => ApiKeys.Any(k => !string.IsNullOrWhiteSpace(k));
}

/// Kufizimi i shpejtesise per endpoint-et publike (§12.3).
public sealed class RateLimitOptions
{
    public const string SectionName = "RateLimit";

    public bool Enabled { get; set; } = true;

    /// Kerkesa te lejuara per dritare, per klient.
    public int PermitLimit { get; set; } = 60;

    public int WindowSeconds { get; set; } = 60;

    /// Sa kerkesa mbahen ne rradhe kur kuota mbaron. 0 = refuzo menjehere.
    public int QueueLimit { get; set; } = 0;
}
