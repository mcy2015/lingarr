import {
    DirectoryItem,
    IDailyTrendStatistics,
    ILanguage,
    IScannedSubtitleFile,
    ISettings,
    ISubtitle,
    ITranslationRequest,
    ITranslationRequestEvent,
    MediaType,
    IPathMapping,
    ILoginRequest,
    ILoginResponse,
    IAuthenticatedResponse,
    IChangePasswordRequest,
    IChangeUsernameRequest,
    IChangeUsernameResponse,
    IApiKeyResponse,
    IIncludeSummary,
    IPluginManifest,
    IPluginOptionsResponse,
    IPluginSettingField,
    IPluginStatus,
    IPluginSummary,
    IProofreadLineApplyRequest,
    IProofreadLineRequest,
    IQueueDepth,
    IScheduleTimeZone
} from '@/types'

export interface IPluginService {
    list(): Promise<IPluginSummary[]>
    getManifest(provider: string): Promise<IPluginManifest>
    getStatus(provider: string): Promise<IPluginStatus>
    getOptions(endpoint: string): Promise<IPluginOptionsResponse>
}

export interface IAuthService {
    authenticated(): Promise<IAuthenticatedResponse>
    login(request: ILoginRequest): Promise<ILoginResponse>
    logout(): Promise<void>
    /// P0-3: change the logged-in user's password. The server revokes every
    /// session on success, so the caller must sign in again afterwards.
    changePassword(request: IChangePasswordRequest): Promise<ILoginResponse>
    /// Rename the logged-in user (current-password confirmed). Unlike a
    /// password change the session stays valid.
    changeUsername(request: IChangeUsernameRequest): Promise<IChangeUsernameResponse>
    generateApiKey(): Promise<IApiKeyResponse>
    /// Security walk fix: explicit reveal of the stored API key. Same guard
    /// as generation on the server (cookie sessions only); the only other
    /// place the plaintext key exists is the generate response.
    getApiKey(): Promise<IApiKeyResponse>
    /// P2-4: revoke the current API key. Requires a browser session on the
    /// server side; clears the stored key so subsequent API-key calls 401.
    revokeApiKey(): Promise<void>
    hasAnyUsers(): Promise<boolean>
}

export interface IMediaService {
    movies<T>(
        pageNumber: number,
        searchQuery: string,
        sortBy: string,
        ascending: boolean
    ): Promise<T>
    library<T>(params: {
        pageNumber: number
        searchQuery: string
        sortBy: string
        ascending: boolean
        mediaType?: string | null
        state?: string | null
        targetLanguage?: string | null
        id?: number | null
    }): Promise<T>
    estimate<T>(items: { mediaType: string; id: number }[], targetLanguage: string): Promise<T>
    shows<T>(
        pageNumber: number,
        searchQuery: string,
        sortBy: string,
        ascending: boolean
    ): Promise<T>
    include<T>(mediaType: MediaType, id: number, include: boolean): Promise<T>
    includeAll<T>(mediaType: MediaType, include: boolean): Promise<T>
    includeSummary(mediaType: MediaType): Promise<IIncludeSummary>
    threshold<T>(mediaType: MediaType, id: number, hours: string): Promise<T>
    /// External files plus embedded tracks of one media item (see
    /// IMediaSubtitlesResponse).
    mediaSubtitles<T>(mediaType: MediaType, id: number): Promise<T>
    /// Requirement card A/B: set the manual「需要字幕」override of one media
    /// item (needed=true → needs subtitles, needed=false → lifts the mark
    /// and re-exempts). The response carries the resulting effective state
    /// (see ISubtitleNeedResponse).
    subtitleNeed<T>(mediaType: MediaType, id: number, needed: boolean | null): Promise<T>
    identifyAudio<T>(mediaType: MediaType, id: number): Promise<T>
    setAudioLanguages<T>(mediaType: MediaType, id: number, languages: string[]): Promise<T>
    /// B08: set the per-media target-language override (null = follow the
    /// global list again, [] = explicit「无目标」, otherwise the exact code
    /// set). Shows cover all their episodes.
    setTargetLanguages<T>(
        mediaType: MediaType,
        id: number,
        languages: string[] | null
    ): Promise<T>
    /// B04: extract one embedded track as an external sidecar
    /// ({videoBase}.{language}.srt next to the video). Idempotent — an
    /// existing sidecar answers created=false without touching the file.
    /// The response carries { path, fileName, created }.
    extractEmbeddedTrack<T>(mediaType: MediaType, id: number, streamIndex: number): Promise<T>
}

/// One external subtitle file next to a media item; languages carries every
/// language of a dual-language file (scjp → ['zh', 'ja']).
export interface IMediaSubtitleFile {
    fileName: string
    directory: string
    languages: string[]
    format: string
    bytes: number
}

/// One embedded subtitle stream inside the media container (ffprobe scan,
/// F2a). Graphic tracks (PGS…) carry isTextBased=false — display-only. Since
/// F2b text tracks can be translated; mediaId names the owning movie/episode
/// (show payloads aggregate over episodes, so each row must stay attributable
/// for per-track actions).
export interface IMediaEmbeddedTrack {
    mediaId: number
    streamIndex: number
    language: string | null
    rawLanguage: string | null
    title: string | null
    codec: string
    isTextBased: boolean
}

/// GET api/media/{mediaType}/{id}/subtitles payload: the external files the
/// card always listed plus the embedded tracks of the last scan.
/// embeddedScanned is false until the media's files were probed (or
/// confirmed missing) at least once.
export interface IMediaSubtitlesResponse {
    files: IMediaSubtitleFile[]
    embedded: IMediaEmbeddedTrack[]
    embeddedScanned: boolean
    /// Requirement card A: normalized audio language codes of the media's
    /// container (['zh', 'en']); null = unknown (nothing probed / und only).
    audioLanguages: string[] | null
}

/// POST api/media/{mediaType}/{id}/subtitle-need response: the effective
///「无需字幕」state after applying the requested「需要字幕」mark.
export interface ISubtitleNeedResponse {
    needsNoSubtitles: boolean
    needsTranslation?: boolean
    audioLanguages?: string[] | null
    /// The persisted manual mark after the write: true = forced needed,
    /// false = forced not needed, null = mark cleared (automatic).
    audioOverride?: boolean | null
}

export interface ISettingService {
    getSetting<T>(key: string): Promise<T>
    getSettings<T>(keys: string[]): Promise<T>
    setSetting(key: string, value: string): Promise<void>
    setSettings(keys: ISettings): Promise<void>
    /// Security walk fix: the bulk encrypted read answers booleans only
    /// (configured per key) — the server never returns secret plaintext.
    /// T is the client-side states map (all-boolean values).
    getEncryptedSettingStates<T>(keys: string[]): Promise<T>
    /// Explicit per-key reveal: fetches one decrypted secret (cookie-session
    /// guarded endpoint, audited server-side). Empty string when unset.
    revealEncryptedSetting(key: string): Promise<string>
    setEncryptedSetting(key: string, value: string): Promise<void>
}

/// POST api/subtitle/bilingual-merge request (B06): merge two external
/// subtitle files of one media item into one bilingual file. The primary
/// file is the caller's main-language choice (its text renders on top and
/// its language becomes the output's primary tag).
export interface IBilingualMergeRequest {
    mediaType: 'Movie' | 'Episode'
    mediaId: number
    primaryPath: string
    primaryLanguage: string
    secondaryPath: string
    secondaryLanguage: string
}

/// POST api/subtitle/bilingual-merge response: the written output plus the
/// pairing verdict (cues that paired bilingual vs preserved monolingual).
export interface IBilingualMergeResponse {
    outputPath: string
    outputFileName: string
    primaryCues: number
    secondaryCues: number
    pairedCues: number
    primaryOnlyCues: number
    secondaryOnlyCues: number
}

/// POST api/timeline-sync/sync request (B05 endpoint; the B10 subtitle
/// tools panel is its second consumer). The subtitle path must provably
/// belong to the named media — the server rejects foreign paths.
export interface ITimelineSyncRequest {
    mediaType: 'Movie' | 'Episode'
    mediaId: number
    subtitlePath: string
}

/// POST api/timeline-sync/sync response: the sync verdict as data, never an
/// HTTP error — status is one of corrected | no-correction-needed |
/// already-corrected | failed, with the reason when it is not "corrected".
export interface ITimelineSyncResponse {
    status: string
    reason: string | null
    ratio: number
    offsetSeconds: number
    score: number
    cues: number
}

/// POST api/subtitle/tools/shift request (B10): move every cue of one owned
/// subtitle file by ±offsetMs — the R=1 case of the B05 timeline transform,
/// so a .lingarr-tl-bk backup gates it exactly like an automated correction.
export interface ISubtitleShiftRequest {
    mediaType: 'Movie' | 'Episode'
    mediaId: number
    subtitlePath: string
    offsetMs: number
}

/// POST api/subtitle/tools/shift response: the applied offset plus the
/// rewriter's real counts (clampedCues = cues lifted to zero / repaired).
export interface ISubtitleShiftResponse {
    subtitlePath: string
    offsetMs: number
    cues: number
    clampedCues: number
    lastEndSeconds: number
}

/// POST api/subtitle/tools/variant request (B10): convert one owned
/// subtitle file's Chinese variant — the manual counterpart of the B01
/// library batch (same conversion core, same idempotence).
export interface ISubtitleVariantRequest {
    mediaType: 'Movie' | 'Episode'
    mediaId: number
    subtitlePath: string
    mode: 'simplified' | 'traditional'
}

/// POST api/subtitle/tools/variant response: changed=false is a no-change
/// verdict (already in the target variant / nothing Chinese) delivered as
/// 200 — the batch's skip semantics, never an error.
export interface ISubtitleVariantResponse {
    changed: boolean
    reason: string | null
}

export interface ISubtitleService {
    collect<T>(path: string): Promise<T>
    /// B06: two-file bilingual merge (server-side pairing by cue overlap;
    /// unpaired cues pass through monolingual). The output lands next to
    /// the media as {base}.{primary}.{secondary}.srt|ass.
    mergeBilingual<T>(request: IBilingualMergeRequest): Promise<T>
    /// B05: sync one owned subtitle file against its media's audio. The
    /// response carries the verdict as data (see ITimelineSyncResponse).
    timelineSync<T>(request: ITimelineSyncRequest): Promise<T>
    /// B05: restore a synchronized/shifted subtitle file from its
    /// .lingarr-tl-bk backup (the backup moves back over the file).
    timelineRestore<T>(request: ITimelineSyncRequest): Promise<T>
    /// B10: shift one owned subtitle file's cues by ±offsetMs (the R=1 case
    /// of the B05 rewriter's transform; backup-gated like a correction).
    shiftSubtitle<T>(request: ISubtitleShiftRequest): Promise<T>
    /// B10: single-file Chinese variant conversion (the B01 batch's core).
    convertVariant<T>(request: ISubtitleVariantRequest): Promise<T>
}

export interface IParsedSubtitleFilename {
    fileName: string
    season: number | null
    episode: number | null
    matchTier: 'Exact' | 'Guess' | 'None'
    languageTags: string[]
}

export interface IImportedSubtitleResult {
    fileName: string
    success: boolean
    mediaBound?: boolean
    duplicateOfRequestId?: number | null
    warning?: string | null
    savedPath?: string | null
    translationRequestId?: number | null
    error?: string | null
}

export interface IImportSubtitlesResponse {
    results: IImportedSubtitleResult[]
}

export interface IImportService {
    scanPath(path: string): Promise<IScannedSubtitleFile[]>
    importPaths<T>(params: {
        paths: string[]
        sourceLanguage: string
        targetLanguage: string
        translate: boolean
        mediaType?: 'Movie' | 'Show'
        mediaId?: number
        season?: number
        chineseConvert?: string
        isBilingual?: boolean
    }): Promise<T>
    parseFilenames(filenames: string[]): Promise<IParsedSubtitleFilename[]>
    importFiles(
        files: File[],
        sourceLanguage: string,
        targetLanguage: string,
        translate: boolean,
        mediaType?: 'Movie' | 'Show',
        mediaId?: number,
        season?: number,
        chineseConvert?: string,
        isBilingual?: boolean
    ): Promise<IImportSubtitlesResponse>
    /// Import cost estimate (PM analysis P0): the files queued for
    /// translation priced at the default provider's rate. cost is null
    /// when the provider has no rate ("unknown", not $0).
    estimate(params: {
        files: { name: string; characters: number }[]
    }): Promise<IImportEstimateResponse>
    /// F3 normalize preview: the rename plan for one movie's or show's
    /// external subtitles. Never writes.
    normalizePreview(
        mediaType: 'Movie' | 'Show',
        mediaId: number
    ): Promise<INormalizePreviewResponse>
    /// F3 normalize execution: renames the confirmed preview items.
    normalizeExecute(params: {
        mediaType: 'Movie' | 'Show'
        mediaId: number
        items: INormalizeExecuteItem[]
    }): Promise<INormalizeExecuteResponse>
}

export interface IImportEstimateResponse {
    cost: number | null
    currency: string
}

/// Skip reasons of the subtitle normalize preview (F3), mapped onto
/// import.normalize.reason.* keys. Mirrors the server's reason codes.
export type INormalizeSkipReason =
    | 'noVideoInDirectory'
    | 'ambiguousVideo'
    | 'noEpisodeMatch'
    | 'ambiguousEpisodeMatch'
    | 'languageUnknown'
    | 'dualLanguage'
    | 'targetConflict'
    | 'targetCollisionInBatch'
    | 'alreadyNormalized'

/// One planned rename of the normalize preview diff.
export interface INormalizePreviewItem {
    oldPath: string
    newPath: string
    oldName: string
    newName: string
    language: string
    mediaTitle: string
}

export interface INormalizeSkippedItem {
    path: string
    reason: INormalizeSkipReason
}

/// POST /api/subtitle/normalize/preview. Pure preview — writable=false with
/// error 'readOnly' | 'missingDirectory' is the blocking error state.
export interface INormalizePreviewResponse {
    items: INormalizePreviewItem[]
    skipped: INormalizeSkippedItem[]
    writable: boolean
    error: string | null
}

/// One user-confirmed rename sent back for execution.
export interface INormalizeExecuteItem {
    oldPath: string
    newPath: string
    language: string
    mediaTitle: string
}

export interface INormalizeExecuteResponse {
    renamed: number
    failed: { path: string; error: string }[]
}

export interface IVersionService {
    getVersion<T>(): Promise<T>
}

/// POST /api/translate/bulk response (R11): how many translation requests the
/// server actually created, plus the media items it had to skip. Field names
/// match the server's camelCase JSON wire shape letter for letter
/// (BulkRequestSummary / BulkSkip serialized with JsonNamingPolicy.CamelCase).
export interface IBulkTranslateSkip {
    /// Movie id for movie rows; show id for show rows (skips aggregate per show).
    mediaId: number
    title: string
    /// Stable code the UI localizes: 'no-path' | 'no-source'.
    reason: string
}

export interface IBulkTranslateSummary {
    created: number
    skipped: IBulkTranslateSkip[]
}

export interface ITranslateService {
    translateSubtitle<T>(
        mediaId: number,
        subtitle: ISubtitle,
        source: string,
        target: ILanguage,
        mediaType: MediaType
    ): Promise<T>
    /// Submits a bulk translate; the response body reports created and skipped
    /// counts so the caller can surface them instead of failing silently.
    bulkTranslate(
        mediaIds: number[],
        targetLanguage: string,
        mediaType: MediaType
    ): Promise<IBulkTranslateSummary>
    /// F2b: translate one text-based embedded subtitle track. The server
    /// extracts the stream with ffmpeg and creates a regular request.
    translateEmbeddedTrack<T>(request: ITranslateEmbeddedTrackRequest): Promise<T>
    getLanguages<T>(): Promise<T>
    getHealth(): Promise<ITranslationServiceHealth[]>
    /// Language capability of one named service (P1-3): its concrete
    /// language table, or "unrestricted" for AI-style services with none.
    getServiceLanguages(serviceType: string): Promise<IServiceLanguageResponse>
    proofreadStatus<T>(): Promise<T>
    proofreadLine<T>(request: IProofreadLineRequest): Promise<T>
    /// Active connection probe (PM analysis P0): one real minimal
    /// translation per provider, measured end to end.
    testConnection(serviceType: string): Promise<ITranslationTestResponse>
    /// Single-line translation preview through a named service's saved
    /// request template, with glossary hits and per-call cost.
    previewTranslation(request: ITranslationPreviewRequest): Promise<ITranslationPreviewResponse>
}

/// POST /api/translate/embedded-track body (F2b): translate one text-based
/// embedded subtitle stream of a movie/episode container.
export interface ITranslateEmbeddedTrackRequest {
    /// The media type that owns the container file ('Movie' | 'Episode').
    mediaType: MediaType
    /// Movie or episode id whose container carries the track.
    mediaId: number
    /// ffprobe stream index of the track inside the container.
    streamIndex: number
    /// Normalized source language of the track (informational — the scan row wins).
    sourceLanguage: string
    /// Target language code to translate into.
    targetLanguage: string
}

/// Inline result of the「测试连接」probe on the settings provider cards
/// (prototype screen-06). ok=false carries the provider failure message.
export interface ITranslationTestResponse {
    ok: boolean
    status: number | null
    latencyMs: number
    message: string
}

export interface ITranslationPreviewRequest {
    serviceType: string
    text: string
    sourceLanguage?: string
    targetLanguage?: string
}

export interface ITranslationPreviewGlossaryHit {
    sourceTerm: string
    targetTerm: string
    isLocked: boolean
}

/// Response of the「试译预览」card (prototype screen-10). Failures keep the
/// same shape with ok=false and a message.
export interface ITranslationPreviewResponse {
    ok: boolean
    translated: string | null
    latencyMs: number
    cost: number | null
    glossaryHits: ITranslationPreviewGlossaryHit[]
    message: string | null
}

/// Health row per provider for the overview card and settings provider
/// cards (server gap-audit A1): config status plus a rolling request window.
export interface ITranslationServiceHealth {
    provider: string
    displayName: string
    configured: boolean
    latencyMs: number | null
    successRate: number | null
    lastError: string | null
    lastRequestAt: string | null
    sampleCount: number
    monthlyCost: number | null
    /// Requests counted in the current calendar month (0 when none yet);
    /// optional because older payloads predate the field — consumers fall
    /// back to 0 via `?? 0`, same as an empty month.
    monthlyRequests?: number
}

/// Language capability of one service (P1-3): "restricted" = concrete
/// language table, "unrestricted" = AI-style no gating, "unknown" = table
/// could not be retrieved (missing key / provider offline).
export interface IServiceLanguageResponse {
    serviceType: string
    status: 'restricted' | 'unrestricted' | 'unknown'
    languages: ILanguage[]
    message?: string | null
    /// R10-2 per-service configured language pairs (camelCase wire form);
    /// null/absent when the service is not narrowed by configuration.
    configuredPairs?: { sources?: string[] | null; targets?: string[] | null } | null
}

/// Overview pipeline strip payload (server gap-audit A2).
export interface IPipelineStatistics {
    mediaCount: number
    missingSubtitles: number
    queueDepth: number
    servicesOnline: number
    writtenThisMonth: number
    successRate30Days: number | null
    monthlyCost: number | null
}

/// One status-transition row of the overview activity feed (server gap-audit A3).
export interface ITranslationRequestEventSummary {
    id: number
    requestId: number
    requestTitle: string
    status: string
    eventType?: string | null
    provider?: string | null
    message: string | null
    createdAt: string
}

export interface ITranslationRequestService {
    get<T>(id: number): Promise<T>
    getActiveTranslations<T>(): Promise<T>
    requests<T>(
        pageNumber: number,
        searchQuery: string,
        sortBy: string,
        ascending: boolean,
        status?: string | null,
        mediaIds?: string | null,
        mediaParentId?: number | null
    ): Promise<T>
    statusCounts(): Promise<Record<string, number>>
    getRecentEvents(take: number): Promise<ITranslationRequestEventSummary[]>
    /// Full typed event timeline of one request, oldest first (P1-2).
    getEvents(id: number): Promise<ITranslationRequestEvent[]>
    pause<T>(translationRequest: ITranslationRequest): Promise<T>
    resumePaused<T>(translationRequest: ITranslationRequest): Promise<T>
    cancel<T>(translationRequest: ITranslationRequest): Promise<T>
    convert<T>(id: number, bilingual: boolean): Promise<T>
    convertAll<T>(bilingual: boolean): Promise<T>
    remove<T>(translationRequest: ITranslationRequest): Promise<T>
    retry<T>(translationRequest: ITranslationRequest): Promise<T>
    resume<T>(translationRequest: ITranslationRequest): Promise<T>
    proofread<T>(translationRequest: ITranslationRequest): Promise<T>
    applyProofreadLine<T>(request: IProofreadLineApplyRequest): Promise<T>
}

export interface IScheduleService {
    startJob<T>(jobName: string): Promise<T>
    recurringJobs<T>(): Promise<T>
    remove<T>(jobId: string): Promise<T>
    indexShows<T>(): Promise<T>
    indexMovies<T>(): Promise<T>
    /// Live per-queue Hangfire depth (screen-12 qdepth strip).
    depth(): Promise<IQueueDepth[]>
    /// Re-register a recurring job under the same id.
    enableJob<T>(jobId: string): Promise<T>
    /// Remove a recurring job registration; persisted across restarts.
    disableJob<T>(jobId: string): Promise<T>
    /// Update a recurring job's cron — the single edit entry for schedules;
    /// 400 invalid cron, 404 unknown id, 409 missing settings row.
    updateJobCron<T>(jobId: string, cron: string): Promise<T>
    /// Effective schedule time zone: crons are interpreted in it and
    /// schedule times displayed in it; warning is set when the server
    /// fell back to UTC.
    timeZone(): Promise<IScheduleTimeZone>
}

export interface IMappingService {
    getMappings(): Promise<IPathMapping[]>
    setMappings(mappings: IPathMapping[]): Promise<void>
    /// Ground truth: which stored media directories are not on this filesystem.
    status(): Promise<IMappingStatus>
    /// Tries an *arr-style path against the saved mappings (verdict, not 5xx).
    testMapping(path: string, mediaType: string): Promise<ITestMappingResult>
}

/// GET /api/mapping/status — reachability of the stored media directories.
export interface IMappingStatus {
    checked: number
    unreachable: { mediaType: string; path: string }[]
}

/// POST /api/mapping/test — one conversion through the sync pipeline's mapper.
export interface ITestMappingResult {
    ok: boolean
    matched: boolean
    mappedPath: string
    exists: boolean
}

export interface IDirectoryService {
    get(path: string): Promise<DirectoryItem[]>
}

export interface IStatisticsService {
    getStatistics<T>(): Promise<T>
    getDailyStatistics<T>(days?: number): Promise<T>
    getPipelineStatistics(): Promise<IPipelineStatistics>
    /// Daily write-back/cost series for the overview trend card (P1-1).
    getDailyTrendStatistics(days?: number): Promise<IDailyTrendStatistics>
    resetStatistics(): Promise<void>
}

export interface ILogsService {
    getStream(): EventSource
}

export interface IRequestTemplateService {
    getDefaults<T>(): Promise<T>
}

export interface ITranslationGlossary {
    id: number
    sourceTerm: string
    targetTerm: string
    note?: string | null
    isLocked: boolean
}

/// One row of a glossary CSV import (screen-06 C「导入 CSV」):
/// matchMode mirrors the per-entry enum — "locked" | "context".
export interface IGlossaryBulkEntry {
    sourceTerm: string
    targetTerm: string
    matchMode: 'locked' | 'context'
}

export interface IGlossaryBulkResult {
    imported: number
    skipped: number
}

export interface IGlossaryService {
    getAll(): Promise<ITranslationGlossary[]>
    create<T>(entry: Partial<ITranslationGlossary>): Promise<T>
    update<T>(id: number, entry: Partial<ITranslationGlossary>): Promise<T>
    remove<T>(id: number): Promise<T>
    bulkImport(entries: IGlossaryBulkEntry[]): Promise<IGlossaryBulkResult>
}

// ── Subtitle search ────────────────────────────────────────────
/// One scoring contribution of a candidate (B09 detail drawer): the stable
/// dimension key ("title", "year", "releaseTokens"…), the points earned
/// (0 on a miss; negative for the wrong-episode cap row) and whether the
/// dimension hit. The points always sum to the candidate's matchScore.
export interface ISubtitleSignal {
    name: string
    points: number
    hit: boolean
}

/// Mirrors the backend SubtitleCandidateResponse record verbatim: the
/// release line is `releaseInfo` (nullable — the UI falls back to
/// provider+externalId) and the size is a raw byte count the UI formats
/// itself. There is no `sizeLabel`/`release` field on the wire.
/// `signals` is the B09 score breakdown — optional because the null-dropping
/// response serializer omits it for pre-score shapes.
export interface ISubtitleCandidate {
    provider: string
    externalId: string
    language: string
    matchScore: number
    hashMatch: boolean
    forced: boolean
    hearingImpaired: boolean
    format: string
    releaseInfo: string | null
    uploader: string | null
    size: number | null
    signals?: ISubtitleSignal[] | null
}

/// One cue of POST /api/subtitle-search/preview: millisecond bounds plus
/// the plain-text lines (B09 — the preview is a zero-side-effect peek, the
/// download endpoint stays the only writer).
export interface ISubtitlePreviewCue {
    startMs: number
    endMs: number
    lines: string[]
}

/// Preview answer of POST /api/subtitle-search/preview: the parsed entry's
/// format, the TOTAL cue count of the file and the first 30 cues.
export interface ISubtitlePreviewResponse {
    format: string
    cueCount: number
    cues: ISubtitlePreviewCue[]
}

export interface ISubtitleSourceOutcome {
    provider: string
    reason: string
    error: string | null
}

/// Web-search escape hatch (the assrt throttling closure): provider key →
/// public-site deep link carrying the current media's search term. The
/// backend derives every entry from the one media-level request, so each
/// per-source fan-out response carries the full map — a source that errored
/// or was skipped still gets its deep link once any sibling response
/// arrives. xunlei/shooter have no public search page and stay absent;
/// absent/null means "no link to render".
export type SubtitleWebSearchUrlMap = Record<string, string>

export interface ISubtitleSearchOutcome {
    cacheKey: string
    candidates: ISubtitleCandidate[]
    sourceOutcomes: ISubtitleSourceOutcome[]
    webSearchUrls?: SubtitleWebSearchUrlMap | null
}

/// Mirrors the backend SubtitleDownloadResponse record: filePath non-empty
/// means the file landed; translationRequestId non-null means the download
/// also entered the translation queue; translationDuplicate flags an already
/// existing equivalent request. cooldownUntilUtc only rides a
/// `CooldownSkipped` result (the source sat in its rate-limit window, no
/// upstream request was made) — an ISO-8601 UTC timestamp of the retry
/// moment, absent/null otherwise (the response serializer drops nulls).
export interface ISubtitleDownloadResponse {
    historyId: number
    filePath: string | null
    result: string
    error: string | null
    translationRequestId: number | null
    translationDuplicate: boolean
    cooldownUntilUtc?: string | null
}

export interface ISubtitleBacklog {
    backlog: number
    nextRoundCount: number
    pinnedCount: number
    webhookBoostedCount: number
}

/// Subtitle attempt outcomes on the wire (SubtitleDownloadResult enum
/// names — the same strings the download response's `result` carries).
/// CooldownSkipped = the source sat in its rate-limit window and no
/// upstream request was made (distinct from Failed — never matches the
/// Failed filter).
export type SUBTITLE_HISTORY_RESULT =
    | 'Succeeded'
    | 'Failed'
    | 'LowConfidenceSkipped'
    | 'AlreadyExistsSkipped'
    | 'CooldownSkipped'

/// How the attempt was started (SubtitleDownloadSource enum names).
/// Upgrade = the upgrade re-search round replaced a previously landed
/// low-score file (B02).
export type SUBTITLE_HISTORY_SOURCE = 'Manual' | 'Auto' | 'Webhook' | 'Upgrade'

/// One row of GET /api/subtitle-search/history: a subtitle_downloads row
/// joined with its library title. mediaTitle is null when the owning
/// movie/episode no longer exists (no FK by design) — render without a
/// detail link. fileName is null when nothing landed (failed attempts).
export interface ISubtitleHistoryItem {
    id: number
    mediaType: 'Movie' | 'Episode'
    mediaId: number
    mediaTitle: string | null
    /// Episode rows: the owning show's library id — episode detail links go
    /// to the SHOW route and must not route with mediaId (an episode id).
    showId?: number | null
    provider: string
    language: string
    source: SUBTITLE_HISTORY_SOURCE
    result: SUBTITLE_HISTORY_RESULT
    error: string | null
    fileName: string | null
    createdAt: string
}

/// One keyset page of the history: rows newest first plus the opaque
/// cursor of the next page (null on the last page).
export interface ISubtitleHistoryResponse {
    items: ISubtitleHistoryItem[]
    nextCursor: string | null
}

/// GET /api/subtitle-search/providers row extended with the cooldown
/// health state (design ⑧): a non-null cooldownUntil means the source
/// currently sits out automated rounds, with the bucketed failure name in
/// cooldownReason. Declared here rather than on ISubtitleProviderManifest
/// (types/plugin.ts) because the manifest type is the shared plugin-ABI
/// shape; the cooldown fields only exist on the subtitle-sources card
/// contract. Undefined (legacy payload without the fields) reads as null.
/// `enabled` is the per-source switch (subtitle_{provider}_enabled, design
/// ⑧ polish): false = aggregate/automated rounds skip the source. Optional
/// because legacy payloads predate it — undefined reads as enabled.
/// `quotaRemaining`/`quotaResetUtc` are the R3 quota observability pair:
/// the source's own latest claim about its daily download quota (captured
/// from /download response headers, kept in-memory server-side). Only
/// sources with a verified quota contract ever set them (OpenSubtitles
/// today); null/undefined means no quota state and renders no badge.
/// `websiteUrl` is the web-search escape hatch's fallback: the source's
/// public site homepage, absent for xunlei/shooter (no usable public
/// search page) and for legacy payloads predating the field.
export interface ISubtitleProviderHealthState {
    provider: string
    displayName: string
    description: string | null
    requiresAuth: boolean
    credentialsConfigured: boolean
    settings: IPluginSettingField[]
    cooldownUntil: string | null
    cooldownReason: string | null
    enabled?: boolean
    quotaRemaining?: number | null
    quotaResetUtc?: string | null
    websiteUrl?: string | null
}
