using Lingarr.Contracts.Models;

namespace Lingarr.Server.Models.Api;

/// <summary>
/// Language capability of one translation service (PM analysis P1-3,
/// language-policy card). Status semantics:
/// "restricted" — a concrete language table gates the pair;
/// "unrestricted" — no language list (AI-style), any culture-valid pair;
/// "unknown" — the table could not be retrieved (missing key, offline).
/// </summary>
public class ServiceLanguageResponse
{
    public required string ServiceType { get; set; }
    public required string Status { get; set; }
    public List<SourceLanguage> Languages { get; set; } = [];
    public string? Message { get; set; }

    /// <summary>
    /// The user-configured allowlist slice for this service (R10-1), null
    /// when the service is not narrowed by configuration (the property is
    /// then omitted — JSON nulls are suppressed). Omitted sides are reported
    /// as ["*"], matching their wildcard semantics.
    /// </summary>
    public ConfiguredLanguagePairs? ConfiguredPairs { get; set; }
}

/// <summary>
/// Configured allowlist of one service (R10-1): the raw written codes, in
/// the stored form (never the normalized internals).
/// </summary>
public sealed class ConfiguredLanguagePairs
{
    public required List<string> Sources { get; set; }
    public required List<string> Targets { get; set; }
}
