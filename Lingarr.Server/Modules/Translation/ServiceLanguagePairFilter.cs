using System.Text.Json;
using Lingarr.Server.Modules.Translation;
using Microsoft.Extensions.Logging;

namespace Lingarr.Server.Modules.Translation;

/// <summary>
/// Immutable per-service language-pair allowlist parsed from the
/// <c>service_language_pairs</c> setting (R10-1): a JSON map of service →
/// {"sources": [...], "targets": [...]}. A service absent from the map is
/// unconstrained (<see cref="IsAllowed"/> answers null); a configured service
/// only serves pairs inside its sources × targets cross product, where "*"
/// wildcards a whole side and an omitted side means the same as "*". The
/// filter is a narrowing layer on top of the provider capability table — it
/// never rewrites the codes sent to the provider (that stays with
/// <c>ITranslationService.GetLanguagePair</c>).
/// </summary>
public sealed class ServiceLanguagePairFilter
{
    private const string Wildcard = "*";

    /// <summary>Service names are matched case-insensitively, like chain entries.</summary>
    private readonly Dictionary<string, ServiceEntry> _entries;

    private ServiceLanguagePairFilter(Dictionary<string, ServiceEntry> entries)
    {
        _entries = entries;
    }

    private sealed record ServiceEntry(
        IReadOnlyList<string> RawSources,
        IReadOnlyList<string> RawTargets,
        IReadOnlyList<string> NormalizedSources,
        IReadOnlyList<string> NormalizedTargets);

    /// <summary>
    /// Parses the stored setting value. Null/blank input, an empty map, an
    /// unparsable value (hand-edited database row) and a non-object root all
    /// yield null — "not configured" — instead of throwing, so a corrupt row
    /// can never brick translation. When <paramref name="logger"/> is given,
    /// a parse failure is reported as a warning. Individual stored codes that
    /// fail <see cref="LanguageCodeService.GetNormalizedCode"/> are dropped:
    /// write-side validation rejects them up front, so a stored invalid code
    /// means the row was edited manually, and dropping the code keeps the
    /// service restricted (fail-closed) rather than silently unrestricted.
    /// </summary>
    public static ServiceLanguagePairFilter? Parse(string? raw, ILogger? logger = null)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(raw);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                logger?.LogWarning(
                    "Stored service language pair configuration is not a JSON object; treating it as not configured.");
                return null;
            }

            var entries = new Dictionary<string, ServiceEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in root.EnumerateObject())
            {
                var rawSources = ReadSide(property.Value, "sources");
                var rawTargets = ReadSide(property.Value, "targets");
                entries[property.Name] = new ServiceEntry(
                    rawSources,
                    rawTargets,
                    NormalizeCodes(rawSources),
                    NormalizeCodes(rawTargets));
            }

            return entries.Count > 0 ? new ServiceLanguagePairFilter(entries) : null;
        }
        catch (JsonException ex)
        {
            logger?.LogWarning(
                ex,
                "Stored service language pair configuration is unparsable; treating it as not configured.");
            return null;
        }
    }

    /// <summary>
    /// Whether the configured allowlist admits this pair for this service.
    /// Null when the service is not configured here (no user constraint) —
    /// callers then fall through to the provider capability table. Matching
    /// is deliberately coarse: case-insensitive equality or a shared neutral
    /// root ("en" vs "en-US") — mirrored from the client
    /// chainCoverage.codeMatches helper, coarse on purpose. Region-precise
    /// narrowing stays with the provider capability table; the codes sent to
    /// the provider are resolved there, never here.
    /// </summary>
    public bool? IsAllowed(string service, string source, string target)
    {
        if (!_entries.TryGetValue(service, out var entry))
        {
            return null;
        }

        return SideAdmits(entry.NormalizedSources, source)
               && SideAdmits(entry.NormalizedTargets, target);
    }

    /// <summary>
    /// Raw configured lists of one service, for API serialization. Returns
    /// false when the service is not configured. Lists are the written form
    /// — an omitted side comes back as ["*"], matching its wildcard
    /// semantics; the normalized internals are never exposed.
    /// </summary>
    public bool TryGet(string service, out IReadOnlyList<string> sources, out IReadOnlyList<string> targets)
    {
        if (_entries.TryGetValue(service, out var entry))
        {
            sources = entry.RawSources;
            targets = entry.RawTargets;
            return true;
        }

        sources = [];
        targets = [];
        return false;
    }

    /// <summary>
    /// Write-side validation for the setting value: a JSON object where every
    /// value carries optional "sources"/"targets" string arrays (an omitted
    /// side is unconstrained, same as "*"). Every non-"*" code must normalize
    /// through <see cref="LanguageCodeService.GetNormalizedCode"/>. Returns
    /// null when valid, otherwise an error message naming the offending code
    /// and its service.
    /// </summary>
    public static string? ValidateJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            // Blank clears the allowlist; the read side parses it as "not configured".
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return "The value must be a JSON object mapping service names to { \"sources\": [...], \"targets\": [...] }.";
            }

            foreach (var property in root.EnumerateObject())
            {
                if (property.Value.ValueKind != JsonValueKind.Object)
                {
                    return $"'{property.Name}' must be an object with optional \"sources\" and \"targets\" arrays.";
                }

                foreach (var side in new[] { "sources", "targets" })
                {
                    if (!property.Value.TryGetProperty(side, out var codes))
                    {
                        continue;
                    }
                    if (codes.ValueKind != JsonValueKind.Array)
                    {
                        return $"'{side}' of service '{property.Name}' must be an array of language codes.";
                    }
                    foreach (var item in codes.EnumerateArray())
                    {
                        if (item.ValueKind != JsonValueKind.String)
                        {
                            return $"'{side}' of service '{property.Name}' must contain language codes as strings.";
                        }
                        var code = item.GetString()!.Trim();
                        if (code == Wildcard)
                        {
                            continue;
                        }
                        try
                        {
                            LanguageCodeService.GetNormalizedCode(code);
                        }
                        catch (ArgumentException)
                        {
                            return $"Invalid language code '{code}' in '{side}' of service '{property.Name}'.";
                        }
                    }
                }
            }

            return null;
        }
        catch (JsonException)
        {
            return "The value is not valid JSON.";
        }
    }

    /// <summary>
    /// Reads one side as written. An omitted (or null) side is unconstrained,
    /// canonicalized to ["*"] like an explicit wildcard; an explicitly empty
    /// array stays empty (fail-closed: nothing matches). Blank codes are
    /// dropped (the write side rejects them, so a stored blank means the row
    /// was edited manually).
    /// </summary>
    private static IReadOnlyList<string> ReadSide(JsonElement serviceObject, string name)
    {
        if (!serviceObject.TryGetProperty(name, out var side) || side.ValueKind == JsonValueKind.Null)
        {
            return [Wildcard];
        }
        if (side.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException($"'{name}' of a service entry must be an array of strings.");
        }

        var codes = new List<string>();
        foreach (var item in side.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String)
            {
                throw new JsonException($"'{name}' of a service entry must contain strings only.");
            }
            var code = item.GetString()!.Trim();
            if (code.Length > 0)
            {
                codes.Add(code);
            }
        }
        return codes;
    }

    /// <summary>
    /// Pre-normalizes one side for matching. A side containing "*" is
    /// unconstrained; otherwise each code runs through
    /// <see cref="LanguageCodeService.GetNormalizedCode"/> and codes that
    /// fail are dropped (fail-closed, see <see cref="Parse"/>).
    /// </summary>
    private static IReadOnlyList<string> NormalizeCodes(IReadOnlyList<string> rawCodes)
    {
        if (rawCodes.Contains(Wildcard, StringComparer.Ordinal))
        {
            return [Wildcard];
        }

        var normalized = new List<string>(rawCodes.Count);
        foreach (var code in rawCodes)
        {
            try
            {
                normalized.Add(LanguageCodeService.GetNormalizedCode(code));
            }
            catch (ArgumentException)
            {
                // dropped on purpose: keeps the service restricted
            }
        }
        return normalized;
    }

    private static bool SideAdmits(IReadOnlyList<string> normalizedCodes, string requested)
    {
        if (normalizedCodes.Count == 0)
        {
            // An explicitly empty stored side admits nothing (fail-closed).
            return false;
        }
        if (normalizedCodes.Contains(Wildcard, StringComparer.Ordinal))
        {
            return true;
        }

        var requestedCode = NormalizeRequestCode(requested);
        foreach (var configured in normalizedCodes)
        {
            if (CodesMatch(requestedCode, configured))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Mirrors the client's chainCoverage.codeMatches: equal ignoring case,
    /// or sharing the neutral root before the first '-'. Coarse on purpose —
    /// region/script-precise narrowing stays with the provider capability
    /// table.
    /// </summary>
    private static bool CodesMatch(string requested, string configured)
    {
        return string.Equals(requested, configured, StringComparison.OrdinalIgnoreCase)
               || NeutralRoot(requested).Equals(NeutralRoot(configured), StringComparison.OrdinalIgnoreCase);
    }

    private static string NeutralRoot(string code) => code.Split('-')[0];

    /// <summary>
    /// Request codes are validated upstream (request creation, settings), but
    /// ad-hoc input such as the /translate/line endpoint can carry anything —
    /// a code that fails normalization is matched by its raw lowercased form
    /// so the allowlist still narrows instead of throwing.
    /// </summary>
    private static string NormalizeRequestCode(string code)
    {
        try
        {
            return LanguageCodeService.GetNormalizedCode(code);
        }
        catch (ArgumentException)
        {
            return code.Trim().ToLowerInvariant();
        }
    }
}
