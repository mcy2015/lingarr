using System.Net;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Lingarr.Contracts.Exceptions;
using Lingarr.Contracts.Models;
using Lingarr.Contracts.Models.Batch;
using Lingarr.Core.Entities;
using Lingarr.Core.Enum;
using Lingarr.Server.Extensions;
using Lingarr.Server.Modules.Translation;
using Lingarr.Server.Models;
using Lingarr.Server.Models.FileSystem;
using Lingarr.Server.Modules.Subtitle;

namespace Lingarr.Server.Modules.Translation;

public class SubtitleTranslationService
{
    private const int MaxLineLength = 42;

    /// <summary>
    /// The wire shape of one context line when structured context is enabled: the position, the
    /// line text, and the translation for lines that already have one. Written only, Lingarr never
    /// reads it back; the shape is documented for plugin authors in the plugin docs.
    /// </summary>
    private sealed class ContextLine
    {
        [JsonPropertyName("position")]
        public int Position { get; init; }

        [JsonPropertyName("line")]
        public string Line { get; init; } = string.Empty;

        [JsonPropertyName("translation")]
        public string? Translation { get; init; }
    }

    /// <summary>
    /// Keeps non-ASCII text readable in context lines instead of \uXXXX escapes, and drops the
    /// translation property for lines that do not have one yet.
    /// </summary>
    private static readonly JsonSerializerOptions ContextLineJsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private int _lastProgression = -1;
    private readonly IReadOnlyList<TranslationServiceEntry> _services;
    private readonly IProgressService? _progressService;
    private readonly IRequestPauseGate? _pauseGate;
    private readonly ITranslationRequestEventService? _eventService;
    private readonly ILogger _logger;
    private readonly bool _useTranslatedContext;
    private readonly bool _mergeStackedLines;
    private readonly Dictionary<int, (string Service, LanguagePair Pair)> _translationByPosition = [];
    private readonly HashSet<string> _loggedSkips = [];
    private readonly HashSet<TranslationCandidate> _loggedFallbacks = [];
    /// <summary>Providers whose failure was already recorded for this request (P1-2).</summary>
    private readonly HashSet<string> _recordedProviderFailures = [];
    /// <summary>Degradation edges (from → to) already recorded for this request.</summary>
    private readonly HashSet<(string From, string To)> _recordedDegradations = [];
    /// <summary>Pair skips (service, source, target) already recorded for this request (R10-1).</summary>
    private readonly HashSet<(string Service, string Source, string Target)> _recordedPairSkips = [];
    private readonly Dictionary<(string Source, string Target), IReadOnlyList<TranslationCandidate>> _candidatesByPair = [];
    private readonly Dictionary<(string Source, string Target), List<PairSkipReason>> _skipReasonsByPair = [];
    private readonly ServiceLanguagePairFilter? _languagePairFilter;

    /// <param name="services">Ordered translation service chain; the first entry is the primary, the rest are fallbacks.</param>
    /// <param name="logger">Logger for progress and fallback diagnostics.</param>
    /// <param name="progressService">Progress reporter, required by <see cref="TranslateSubtitles"/> and <see cref="TranslateSubtitlesBatch"/>.</param>
    /// <param name="pauseGate">Cooperative pause gate consulted between lines and batches.</param>
    /// <param name="eventService">Optional timeline recorder for fallback visibility (P1-2); null for ad-hoc translations without a request.</param>
    /// <param name="useTranslatedContext">
    /// When true, context lines are passed as one JSON object per line carrying the position and
    /// line text, plus the translation for lines that already have one.
    /// When false, context lines are passed as plain source text.
    /// </param>
    /// <param name="mergeStackedLines">
    /// When true (the default), subtitles that share start time, end time and text are translated once
    /// and the result is reused, which collapses the stacked Dialogue layers of fansub .ass files.
    /// Pass false for input without timing information, where nothing can be stacked.
    /// </param>
    /// <param name="languagePairFilter">
    /// Optional per-service language-pair allowlist (R10-1) consulted before the
    /// provider capability table; null means no user narrowing. The proofread
    /// path deliberately does not pass it — proofreading follows provider
    /// capability rules only.
    /// </param>
    public SubtitleTranslationService(
        IReadOnlyList<TranslationServiceEntry> services,
        ILogger logger,
        IProgressService? progressService = null,
        bool useTranslatedContext = false,
        bool mergeStackedLines = true,
        IRequestPauseGate? pauseGate = null,
        ITranslationRequestEventService? eventService = null,
        ServiceLanguagePairFilter? languagePairFilter = null)
    {
        if (services.Count == 0)
        {
            throw new TranslationException("Subtitle translator could not be initialized, translation services list is empty.");
        }
        _services = services;
        _progressService = progressService;
        _pauseGate = pauseGate;
        _eventService = eventService;
        _logger = logger;
        _useTranslatedContext = useTranslatedContext;
        _mergeStackedLines = mergeStackedLines;
        _languagePairFilter = languagePairFilter;
    }

    private readonly record struct TranslationCandidate(TranslationServiceEntry Entry, LanguagePair Pair, int ChainIndex);

    /// <summary>Why one chain provider was skipped for a pair (R10-1), used for the all-skipped error.</summary>
    private readonly record struct PairSkipReason(string Service, string Reason);

    /// <summary>
    /// The provider that actually produced this run's output, derived from the
    /// per-position provenance of the walk (<c>_translationByPosition</c>):
    /// the provider covering the majority of positions, ties broken towards
    /// the highest position (the most recently produced line) so a provider
    /// that took over mid-run wins against an equally-counted earlier one.
    /// Positions carried over from a resumed run are not re-translated and do
    /// not count. Null when this run translated nothing new (full resume /
    /// whitespace-only content).
    /// </summary>
    public string? ResolveProducingService()
    {
        if (_translationByPosition.Count == 0)
        {
            return null;
        }

        return _translationByPosition
            .GroupBy(entry => entry.Value.Service)
            .Select(group => new
            {
                Service = group.Key,
                Count = group.Count(),
                LastPosition = group.Max(entry => entry.Key)
            })
            .OrderByDescending(summary => summary.Count)
            .ThenByDescending(summary => summary.LastPosition)
            .First()
            .Service;
    }

    /// <summary>
    /// Translates a list of subtitle items from the source language to the target language.
    /// </summary>
    /// <param name="subtitles">The list of subtitle items to translate.</param>
    /// <param name="translationRequest">Contains the source and target language specifications.</param>
    /// <param name="stripSubtitleFormatting">Boolean used for indicating that styles need to be stripped from the subtitle</param>
    /// <param name="preserveLineBreaks">When true, multi-line subtitles are translated keeping their line breaks intact</param>
    /// <param name="contextBefore">Amount of context before the subtitle line</param>
    /// <param name="contextAfter">Amount of context after the subtitle line</param>
    /// <param name="cancellationToken">Token to support cancellation of the translation operation.</param>
    public async Task<List<SubtitleItem>> TranslateSubtitles(
        List<SubtitleItem> subtitles,
        TranslationRequest translationRequest,
        bool stripSubtitleFormatting,
        bool preserveLineBreaks,
        int contextBefore,
        int contextAfter,
        CancellationToken cancellationToken)
    {
        if (_progressService == null)
        {
            throw new TranslationException("Subtitle translator could not be initialized, progress service is null.");
        }

        var iteration = 0;
        var totalSubtitles = subtitles.Count;

        // Many fansub .ass files stack multiple Dialogue lines at the same
        // timestamp with identical plaintext (shadow, glow, border, main
        // layers). Translate each unique (Start, End, plaintext) once per
        // file and reuse the result for the rest. SRT/VTT files almost never
        // share timestamps, so this is a no-op there.
        var translationCache = new Dictionary<string, string>();

        for (var index = 0; index < totalSubtitles; index++)
        {
            var subtitle = subtitles[index];

            if (cancellationToken.IsCancellationRequested)
            {
                _lastProgression = -1;
                break;
            }

            if (_pauseGate is not null)
            {
                await _pauseGate.WaitAsync(translationRequest.Id, cancellationToken);
            }

            if (subtitle.TranslatedLines.Count > 0)
            {
                var existingContentLines = stripSubtitleFormatting ? subtitle.PlaintextLines : subtitle.Lines;
                if (_mergeStackedLines && !(preserveLineBreaks && existingContentLines.Count > 1))
                {
                    var sourceLine = string.Join(" ", existingContentLines);
                    if (!string.IsNullOrWhiteSpace(sourceLine))
                    {
                        var cacheKey = $"{subtitle.StartTime}|{subtitle.EndTime}|{sourceLine}";
                        translationCache.TryAdd(cacheKey, string.Join(" ", subtitle.TranslatedLines));
                    }
                }

                iteration++;
                await EmitProgress(translationRequest, iteration, totalSubtitles);
                continue;
            }

            var contextLinesBefore = BuildContext(subtitles, index, contextBefore, stripSubtitleFormatting, true);
            var contextLinesAfter = BuildContext(subtitles, index, contextAfter, stripSubtitleFormatting, false);

            var contentLines = stripSubtitleFormatting ? subtitle.PlaintextLines : subtitle.Lines;
            var subtitleLines = preserveLineBreaks && contentLines.Count > 1
                ? contentLines
                : [string.Join(" ", contentLines)];

            var translatedLines = new List<string>(subtitleLines.Count);
            string? service = null;
            LanguagePair? pair = null;
            foreach (var subtitleLine in subtitleLines)
            {
                if (string.IsNullOrWhiteSpace(subtitleLine))
                {
                    translatedLines.Add(subtitleLine);
                    continue;
                }

                var cacheKey = $"{subtitle.StartTime}|{subtitle.EndTime}|{subtitleLine}";
                if (_mergeStackedLines && translationCache.TryGetValue(cacheKey, out var cachedTranslation))
                {
                    translatedLines.Add(cachedTranslation);
                    continue;
                }

                var result = await TranslateSubtitleLine(new TranslateAbleSubtitleLine
                {
                    SubtitleLine = subtitleLine,
                    SourceLanguage = translationRequest.SourceLanguage,
                    TargetLanguage = translationRequest.TargetLanguage,
                    ContextLinesBefore = contextLinesBefore.Count > 0 ? contextLinesBefore : null,
                    ContextLinesAfter = contextLinesAfter.Count > 0 ? contextLinesAfter : null,
                    RequestId = translationRequest.Id
                }, cancellationToken);
                if (_mergeStackedLines)
                {
                    translationCache[cacheKey] = result.Translation;
                }
                translatedLines.Add(result.Translation);
                service ??= result.Service;
                pair ??= result.Pair;
            }

            subtitle.TranslatedLines = translatedLines.Count > 1
                ? translatedLines
                : ToSubtitleLines(translatedLines[0], contentLines.Count, preserveLineBreaks, stripSubtitleFormatting, subtitle.Position);

            var sourceText = string.Join(" ", contentLines);
            var translatedText = string.Join(" ", subtitle.TranslatedLines);
            if (service != null && pair != null)
            {
                _translationByPosition[subtitle.Position] = (service, pair);
            }

            await _progressService!.EmitLine(
                translationRequest,
                subtitle.Position,
                sourceText,
                translatedText,
                service,
                pair);

            iteration++;
            await EmitProgress(translationRequest, iteration, totalSubtitles);
        }

        _lastProgression = -1;
        return subtitles;
    }

    /// <summary>
    /// Translates a single subtitle line, walking configured services in best-match order and falling back on per-service failure.
    /// </summary>
    /// <returns>The translated line, the service name that produced it, and the language pair used.</returns>
    public async Task<(string Translation, string Service, LanguagePair Pair)> TranslateSubtitleLine(
        TranslateAbleSubtitleLine translateAbleSubtitle,
        CancellationToken cancellationToken)
    {
        var (candidates, skipReasons) = await GetTranslationCandidates(
            translateAbleSubtitle.SourceLanguage,
            translateAbleSubtitle.TargetLanguage,
            batch: false,
            translateAbleSubtitle.RequestId,
            cancellationToken);

        if (candidates.Count == 0)
        {
            throw new TranslationException(
                $"All configured translation services were skipped, no service supports {translateAbleSubtitle.SourceLanguage}->{translateAbleSubtitle.TargetLanguage}.{FormatSkipReasons(skipReasons)}");
        }

        Exception? lastError = null;
        string? failedProvider = null;
        foreach (var candidate in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var translated = await candidate.Entry.Service.TranslateAsync(
                    translateAbleSubtitle.SubtitleLine,
                    candidate.Pair.Source,
                    candidate.Pair.Target,
                    translateAbleSubtitle.ContextLinesBefore,
                    translateAbleSubtitle.ContextLinesAfter,
                    cancellationToken);
                LogFallback(candidate, translateAbleSubtitle.SourceLanguage, translateAbleSubtitle.TargetLanguage);
                await RecordDegradationAsync(translateAbleSubtitle.RequestId, failedProvider, candidate.Entry.Name);
                return (translated, candidate.Entry.Name, candidate.Pair);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                lastError = ex;
                failedProvider = candidate.Entry.Name;
                _logger.LogWarning(ex, "Translation service {Service} failed.", candidate.Entry.Name);
                await RecordProviderFailureAsync(translateAbleSubtitle.RequestId, candidate.Entry.Name, ex);
            }
        }

        throw new TranslationException("All configured translation services failed for subtitle line.", lastError);
    }


    /// <summary>
    /// Walks the configured services for a pair in best-match order. Skips a
    /// provider when the user allowlist (R10-1) excludes the pair or when the
    /// provider capability table (<c>GetLanguagePair</c>) cannot serve it;
    /// every skip is returned with its reason so the all-skipped error can
    /// enumerate them. Results (candidates and skip reasons) are cached per
    /// pair — the per-request event dedup keeps the timeline clean anyway.
    /// </summary>
    private async Task<(IReadOnlyList<TranslationCandidate> Candidates, List<PairSkipReason> SkipReasons)> GetTranslationCandidates(
        string sourceLanguage,
        string targetLanguage,
        bool batch,
        int? requestId,
        CancellationToken cancellationToken)
    {
        if (_candidatesByPair.TryGetValue((sourceLanguage, targetLanguage), out var cached))
        {
            return (cached, _skipReasonsByPair[(sourceLanguage, targetLanguage)]);
        }

        var candidates = new List<TranslationCandidate>(_services.Count);
        var skipReasons = new List<PairSkipReason>();
        for (var index = 0; index < _services.Count; index++)
        {
            var entry = _services[index];

            // R10-1: the user allowlist gates entry before any provider
            // capability call; null (service not configured) falls through
            // to GetLanguagePair as before.
            var allowed = _languagePairFilter?.IsAllowed(entry.Name, sourceLanguage, targetLanguage);
            if (allowed == false)
            {
                if (_loggedSkips.Add(entry.Name))
                {
                    _logger.LogInformation(
                        "Skipping {Kind}translation service {Service}: {Source}->{Target} not in configured pairs.",
                        batch ? "batch " : string.Empty, entry.Name, sourceLanguage, targetLanguage);
                }
                await RecordPairSkippedAsync(requestId, entry.Name, sourceLanguage, targetLanguage, "not in configured pairs");
                skipReasons.Add(new PairSkipReason(entry.Name, $"{sourceLanguage}->{targetLanguage} not in configured pairs"));
                continue;
            }

            var pair = await entry.Service.GetLanguagePair(sourceLanguage, targetLanguage, cancellationToken);
            if (pair is null)
            {
                if (_loggedSkips.Add(entry.Name))
                {
                    _logger.LogInformation(
                        "Skipping {Kind}translation service {Service}: no support for {Source}->{Target}.",
                        batch ? "batch " : string.Empty, entry.Name, sourceLanguage, targetLanguage);
                }
                await RecordPairSkippedAsync(requestId, entry.Name, sourceLanguage, targetLanguage, "not supported by provider");
                skipReasons.Add(new PairSkipReason(entry.Name, $"{sourceLanguage}->{targetLanguage} not supported by provider"));
                continue;
            }
            candidates.Add(new TranslationCandidate(entry, pair, index));
        }

        var sorted = candidates
            .OrderBy(candidate => candidate.Pair.Tier)
            .ThenBy(candidate => candidate.ChainIndex)
            .ToList();

        _candidatesByPair[(sourceLanguage, targetLanguage)] = sorted;
        _skipReasonsByPair[(sourceLanguage, targetLanguage)] = skipReasons;
        return (sorted, skipReasons);
    }

    private void LogFallback(TranslationCandidate candidate, string requestedSource, string requestedTarget)
    {
        if (candidate.Pair.Tier == MatchTier.Exact)
        {
            return;
        }
        if (!_loggedFallbacks.Add(candidate))
        {
            return;
        }

        _logger.LogInformation(
            "Translation service {Service} matched {RequestedSource}->{RequestedTarget} as {MatchedSource}->{MatchedTarget} ({Tier}).",
            candidate.Entry.Name,
            requestedSource,
            requestedTarget,
            candidate.Pair.Source,
            candidate.Pair.Target,
            candidate.Pair.Tier);
    }

    /// <summary>
    /// Renders the per-service skip reasons for the all-skipped error, e.g.
    /// " (deepl: ja-&gt;zh not in configured pairs; …)" — an empty list keeps
    /// the message shape unchanged.
    /// </summary>
    private static string FormatSkipReasons(List<PairSkipReason> skipReasons) => skipReasons.Count == 0
        ? string.Empty
        : $" ({string.Join("; ", skipReasons.Select(skip => $"{skip.Service}: {skip.Reason}"))})";

    /// <summary>
    /// Persists a provider failure on the request timeline (P1-2), once per
    /// provider per request — the walk retries the primary on every line, so
    /// unthrottled rows would drown the timeline. The message carries the
    /// HTTP status when the failure chain exposes one.
    /// </summary>
    private async Task RecordProviderFailureAsync(int? requestId, string provider, Exception exception)
    {
        if (_eventService is null || requestId is not { } id || !_recordedProviderFailures.Add(provider))
        {
            return;
        }

        var status = ExtractHttpStatus(exception);
        var message = status is { } code ? $"{code} · {exception.Message}" : exception.Message;
        await _eventService.LogTimelineEvent(
            id,
            TranslationEventType.ProviderFailed,
            TranslationStatus.InProgress,
            provider,
            message);
    }

    /// <summary>
    /// Persists a degradation (failed provider → fallback that succeeded) on
    /// the request timeline (P1-2), once per edge per request.
    /// </summary>
    private async Task RecordDegradationAsync(int? requestId, string? failedProvider, string succeededProvider)
    {
        if (_eventService is null || requestId is not { } id || failedProvider is null)
        {
            return;
        }
        if (!_recordedDegradations.Add((failedProvider, succeededProvider)))
        {
            return;
        }

        await _eventService.LogTimelineEvent(
            id,
            TranslationEventType.Degraded,
            TranslationStatus.InProgress,
            succeededProvider,
            $"{failedProvider} -> {succeededProvider}");
    }

    /// <summary>
    /// Persists a chain provider skipped before translation (R10-1) on the
    /// request timeline, once per service and pair per request — the message
    /// carries the pair and why (user allowlist vs provider capability).
    /// </summary>
    private async Task RecordPairSkippedAsync(int? requestId, string service, string source, string target, string reason)
    {
        if (_eventService is null || requestId is not { } id || !_recordedPairSkips.Add((service, source, target)))
        {
            return;
        }

        await _eventService.LogTimelineEvent(
            id,
            TranslationEventType.PairSkipped,
            TranslationStatus.InProgress,
            service,
            $"{source}->{target}: {reason}");
    }

    /// <summary>
    /// Provider HTTP status from a failure, walking the inner-exception chain —
    /// the shared retry pipeline wraps HttpRequestExceptions inside
    /// TranslationException, so the outermost exception alone loses 429/503.
    /// </summary>
    private static int? ExtractHttpStatus(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is HttpRequestException { StatusCode: not null } httpException)
            {
                return (int)httpException.StatusCode!;
            }
        }

        return null;
    }

    /// <summary>
    /// Translates subtitles in batch mode.
    /// </summary>
    public async Task<List<SubtitleItem>> TranslateSubtitlesBatch(
        List<SubtitleItem> subtitles,
        TranslationRequest translationRequest,
        bool stripSubtitleFormatting,
        bool preserveLineBreaks,
        int batchSize = 0,
        CancellationToken cancellationToken = default)
    {
        if (_progressService == null)
        {
            throw new TranslationException("Subtitle translator could not be initialized, progress service is null.");
        }

        if (batchSize <= 0)
        {
            batchSize = subtitles.Count;
        }

        var totalBatches = (int)Math.Ceiling((double)subtitles.Count / batchSize);
        var processedSubtitles = 0;

        for (var batchIndex = 0; batchIndex < totalBatches; batchIndex++)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                _lastProgression = -1;
                break;
            }

            if (_pauseGate is not null)
            {
                await _pauseGate.WaitAsync(translationRequest.Id, cancellationToken);
            }

            var currentBatch = subtitles
                .Skip(batchIndex * batchSize)
                .Take(batchSize)
                .ToList();

            var newlyTranslated = await ProcessSubtitleBatch(
                currentBatch,
                translationRequest.SourceLanguage,
                translationRequest.TargetLanguage,
                stripSubtitleFormatting,
                preserveLineBreaks,
                cancellationToken,
                translationRequest.Id);

            if (newlyTranslated.Count > 0)
            {
                var lineData = newlyTranslated.Select(subtitle =>
                {
                    _translationByPosition.TryGetValue(subtitle.Position, out var entry);
                    return new TranslatedLineData
                    {
                        Position = subtitle.Position,
                        Source = string.Join(" ", stripSubtitleFormatting ? subtitle.PlaintextLines : subtitle.Lines),
                        Target = string.Join(" ", subtitle.TranslatedLines),
                        Service = entry.Service,
                        Pair = entry.Pair
                    };
                }).ToList();
                await _progressService!.EmitLines(translationRequest, lineData);
            }

            processedSubtitles += currentBatch.Count;
            if (_eventService is not null && newlyTranslated.Count > 0)
            {
                await _eventService.LogTimelineEvent(
                    translationRequest.Id,
                    TranslationEventType.BatchCompleted,
                    TranslationStatus.InProgress,
                    message: $"batch {batchIndex + 1}/{totalBatches} · {processedSubtitles}/{subtitles.Count} lines");
            }
            await EmitProgress(translationRequest, processedSubtitles, subtitles.Count);
        }

        _lastProgression = -1;
        return subtitles;
    }

    /// <summary>
    /// Translates a batch of subtitles, walking batch-capable services in best-match order
    /// and falling back on per-service failure.
    /// </summary>
    public async Task<List<SubtitleItem>> ProcessSubtitleBatch(
        List<SubtitleItem> currentBatch,
        string sourceLanguage,
        string targetLanguage,
        bool stripSubtitleFormatting,
        bool preserveLineBreaks,
        CancellationToken cancellationToken,
        int? requestId = null)
    {
        var toTranslate = currentBatch.Where(subtitle => subtitle.TranslatedLines.Count == 0).ToList();
        if (toTranslate.Count == 0)
        {
            return [];
        }

        if (!_services.Any(service => service.BatchService is not null))
        {
            throw new TranslationException("No batch-capable translation services are configured.");
        }

        var (candidates, skipReasons) = await GetTranslationCandidates(sourceLanguage, targetLanguage, batch: true, requestId, cancellationToken);
        var capableCandidates = candidates.Where(candidate => candidate.Entry.BatchService is not null).ToList();

        if (capableCandidates.Count == 0)
        {
            throw new TranslationException(
                $"All configured batch translation services were skipped, no service supports {sourceLanguage}->{targetLanguage}.{FormatSkipReasons(skipReasons)}");
        }

        Exception? lastError = null;
        string? failedProvider = null;
        foreach (var candidate in capableCandidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await RunBatch(
                    candidate,
                    toTranslate,
                    stripSubtitleFormatting,
                    preserveLineBreaks,
                    cancellationToken);
                LogFallback(candidate, sourceLanguage, targetLanguage);
                await RecordDegradationAsync(requestId, failedProvider, candidate.Entry.Name);
                return toTranslate;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                lastError = ex;
                failedProvider = candidate.Entry.Name;
                _logger.LogWarning(ex, "Batch translation service {Service} failed.", candidate.Entry.Name);
                await RecordProviderFailureAsync(requestId, candidate.Entry.Name, ex);
            }
        }

        throw new TranslationException("All configured batch translation services failed.", lastError);
    }

    private async Task RunBatch(
        TranslationCandidate candidate,
        List<SubtitleItem> toTranslate,
        bool stripSubtitleFormatting,
        bool preserveLineBreaks,
        CancellationToken cancellationToken)
    {
        var lineSeparator = preserveLineBreaks ? "\n" : " ";
        var batchItems = toTranslate.Select(subtitle =>
        {
            var contentLines = stripSubtitleFormatting ? subtitle.PlaintextLines : subtitle.Lines;
            return new BatchSubtitleItem
            {
                Position = subtitle.Position,
                Line = string.Join(lineSeparator, contentLines)
            };
        }).ToList();

        var batchResults = await candidate.Entry.BatchService!.TranslateBatchAsync(
            batchItems,
            candidate.Pair.Source,
            candidate.Pair.Target,
            cancellationToken);

        foreach (var subtitle in toTranslate)
        {
            var contentLines = stripSubtitleFormatting ? subtitle.PlaintextLines : subtitle.Lines;
            if (!batchResults.TryGetValue(subtitle.Position, out var translated))
            {
                _logger.LogWarning("Translation not found for subtitle at position {Position} using original line.", subtitle.Position);
                subtitle.TranslatedLines = contentLines;
                continue;
            }

            if (stripSubtitleFormatting)
            {
                translated = SubtitleFormatterService.RemoveMarkup(translated);
            }

            subtitle.TranslatedLines = ToSubtitleLines(
                translated,
                contentLines.Count,
                preserveLineBreaks,
                stripSubtitleFormatting,
                subtitle.Position);
            _translationByPosition[subtitle.Position] = (candidate.Entry.Name, candidate.Pair);
        }
    }

    /// <summary>
    /// Resolves a raw translated string back into a list of subtitle lines.
    /// </summary>
    private List<string> ToSubtitleLines(
        string translated,
        int originalLineCount,
        bool preserveLineBreaks,
        bool stripSubtitleFormatting,
        int position)
    {
        if (preserveLineBreaks && originalLineCount > 1)
        {
            var splitLines = translated.Split('\n').Select(l => l.TrimEnd('\r')).ToList();
            if (splitLines.Count == originalLineCount)
            {
                return splitLines;
            }

            _logger.LogWarning(
                "Line break count mismatch at position {Position} (expected {Expected}, got {Actual}); collapsing to single line.",
                position, originalLineCount, splitLines.Count);
            return [string.Join(" ", splitLines)];
        }

        return originalLineCount > 1 && stripSubtitleFormatting
            ? translated.SplitIntoLines(MaxLineLength)
            : [translated];
    }

    /// <summary>
    /// Builds a list of subtitle text strings as context around a given subtitle index.
    /// </summary>
    /// <param name="subtitles">The list of subtitle items.</param>
    /// <param name="startIndex">The index around which to build context.</param>
    /// <param name="count">The number of subtitles to include before or after the index.</param>
    /// <param name="stripSubtitleFormatting">Whether to strip formatting from subtitles.</param>
    /// <param name="isBeforeContext">If true, builds context before the index; otherwise, builds after.</param>
    /// <remarks>
    /// With <c>useTranslatedContext</c> enabled every context line becomes one JSON object with its
    /// position and text; "before" lines that already carry a non-empty translation include it, so
    /// the model sees how earlier lines were translated. "After" lines never have a translation yet.
    /// With the option disabled, lines are plain source text.
    /// </remarks>
    private List<string> BuildContext(
        List<SubtitleItem> subtitles, 
        int startIndex, 
        int count,
        bool stripSubtitleFormatting, 
        bool isBeforeContext)
    {
        List<string> context = [];

        var start = isBeforeContext
            ? Math.Max(0, startIndex - count)
            : startIndex + 1;

        var end = isBeforeContext
            ? startIndex
            : Math.Min(subtitles.Count, startIndex + 1 + count);

        for (var i = start; i < end; i++)
        {
            var contextSubtitle = subtitles[i];
            var sourceText = string.Join(" ",
                stripSubtitleFormatting ? contextSubtitle.PlaintextLines : contextSubtitle.Lines);

            if (!_useTranslatedContext)
            {
                context.Add(sourceText);
                continue;
            }

            // An empty stored translation (the model answered nothing) is not an example to follow,
            // so such a line is passed like one that has not been translated yet.
            var translatedText = isBeforeContext && contextSubtitle.TranslatedLines.Count > 0
                ? string.Join(" ", contextSubtitle.TranslatedLines)
                : null;
            if (string.IsNullOrWhiteSpace(translatedText))
            {
                translatedText = null;
            }

            context.Add(JsonSerializer.Serialize(
                new ContextLine { Position = contextSubtitle.Position, Line = sourceText, Translation = translatedText },
                ContextLineJsonOptions));
        }

        return context.Count > 0 ? context : [];
    }

    /// <summary>
    /// Emits translation progress updates if progress has changed since the last emission.
    /// </summary>
    /// <param name="request">The translation request being processed.</param>
    /// <param name="iteration">The current subtitle index being processed.</param>
    /// <param name="total">The total number of subtitles in the request.</param>
    private async Task EmitProgress(TranslationRequest request, int iteration, int total)
    {
        var progress = (int)Math.Round((double)iteration * 100 / total);

        if (progress != _lastProgression)
        {
            _logger.LogInformation($"Progress: {progress}% (Subtitle {iteration} of {total})");
            await _progressService!.Emit(request, progress);
            _lastProgression = progress;
        }
    }
}
