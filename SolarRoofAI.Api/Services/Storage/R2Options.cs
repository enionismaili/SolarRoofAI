namespace SolarRoofAI.Api.Services.Storage;

public sealed class R2Options
{
    public const string SectionName = "R2";

    /// Cloudflare account id (Dashboard -> R2 -> Overview, djathtas).
    public string AccountId { get; set; } = "";

    public string BucketName { get; set; } = "";

    /// R2 API token -> Access Key ID. Vjen prej user-secrets, jo prej appsettings.
    public string AccessKeyId { get; set; } = "";

    /// R2 API token -> Secret Access Key. Vjen prej user-secrets, jo prej appsettings.
    public string SecretAccessKey { get; set; } = "";

    /// S3-compatible endpoint i R2-shit.
    public string ServiceUrl => $"https://{AccountId}.r2.cloudflarestorage.com";

    /// Nese te katert vlerat jane te mbushura, app-i perdor R2. Perndryshe bjen ne local folder store.
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(AccountId) &&
        !string.IsNullOrWhiteSpace(BucketName) &&
        !string.IsNullOrWhiteSpace(AccessKeyId) &&
        !string.IsNullOrWhiteSpace(SecretAccessKey);
}
