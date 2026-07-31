using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace SolarRoofAI.Api.Services.Auth;

/// Autentikim me API key ne header. Skeme e plote ne vend te nje middleware-i
/// ad-hoc, qe `RequireAuthorization()` edhe `AllowAnonymous` te punojne normalisht.
public sealed class ApiKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory loggerFactory,
    UrlEncoder encoder,
    IOptions<ApiKeyOptions> apiKeyOptions)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, loggerFactory, encoder)
{
    public const string SchemeName = "ApiKey";

    private readonly ApiKeyOptions _opt = apiKeyOptions.Value;

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!_opt.Enabled)
            return Task.FromResult(AuthenticateResult.Success(Ticket("dev-open")));

        if (!Request.Headers.TryGetValue(_opt.HeaderName, out var provided) ||
            string.IsNullOrWhiteSpace(provided))
        {
            // NoResult, jo Fail: pa header thjesht s'ka identitet.
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var supplied = provided.ToString();

        foreach (var key in _opt.ApiKeys)
        {
            if (string.IsNullOrWhiteSpace(key)) continue;

            if (FixedTimeEquals(supplied, key))
                return Task.FromResult(AuthenticateResult.Success(Ticket(Fingerprint(key))));
        }

        // Celesi kurre s'logohet — as i plote, as pjeserisht.
        Logger.LogWarning("Kerkese me API key te pavlefshem.");

        return Task.FromResult(AuthenticateResult.Fail("API key i pavlefshem."));
    }

    private AuthenticationTicket Ticket(string name)
    {
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, name)], SchemeName);

        return new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName);
    }

    /// Krahasim me kohe fikse: nje krahasim i zakonshem stringjesh e rrjedh
    /// gjatesine e prefiksit te sakte permes kohes.
    private static bool FixedTimeEquals(string a, string b)
    {
        var x = Encoding.UTF8.GetBytes(a);
        var y = Encoding.UTF8.GetBytes(b);

        return x.Length == y.Length && CryptographicOperations.FixedTimeEquals(x, y);
    }

    /// Identifikues i qendrueshem per log-e, pa e zbulu celesin.
    private static string Fingerprint(string key)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));

        return "key-" + Convert.ToHexString(hash)[..8].ToLowerInvariant();
    }
}
