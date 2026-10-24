import { ILanguage } from '@/types/language'
import { ITheme } from '@/types/store'

export const SETTINGS = {
    RADARR_URL: 'radarr_url',
    AUDIO_ID_URL: 'audio_id_url',
    AUDIO_ID_MODEL: 'audio_id_model',
    AUDIO_ID_WRITEBACK: 'audio_id_writeback',
    SONARR_URL: 'sonarr_url',
    SOURCE_LANGUAGES: 'source_languages',
    TARGET_LANGUAGES: 'target_languages',
    SERVICE_LANGUAGE_PAIRS: 'service_language_pairs',
    SONARR_SETTINGS_COMPLETED: 'sonarr_settings_completed',
    RADARR_SETTINGS_COMPLETED: 'radarr_settings_completed',
    SERVICE_TYPE: 'service_type',
    LIBRETRANSLATE_URL: 'libretranslate_url',
    SHOW_SCHEDULE: 'show_schedule',
    MOVIE_SCHEDULE: 'movie_schedule',
    MAX_TRANSLATIONS_PER_RUN: 'max_translations_per_run',
    AUTOMATION_ENABLED: 'automation_enabled',
    TRANSLATION_SCHEDULE: 'translation_schedule',
    OPENAI_MODEL: 'openai_model',
    ANTHROPIC_MODEL: 'anthropic_model',
    ANTHROPIC_VERSION: 'anthropic_version',
    LOCAL_AI_ENDPOINT: 'local_ai_endpoint',
    LOCAL_AI_MODEL: 'local_ai_model',
    GEMINI_MODEL: 'gemini_model',
    DEEPSEEK_MODEL: 'deepseek_model',
    MISTRAL_MODEL: 'mistral_model',
    XAI_MODEL: 'xai_model',
    AI_PROMPT: 'ai_prompt',
    AI_USER_PROMPT: 'ai_user_prompt',
    PROOFREAD_PROMPT: 'proofread_prompt',
    PROOFREAD_USER_PROMPT: 'proofread_user_prompt',
    THEME: 'theme',
    MOVIE_AGE_THRESHOLD: 'movie_age_threshold',
    SHOW_AGE_THRESHOLD: 'show_age_threshold',
    FIX_OVERLAPPING_SUBTITLES: 'fix_overlapping_subtitles',
    STRIP_SUBTITLE_FORMATTING: 'strip_subtitle_formatting',
    PRESERVE_LINE_BREAKS: 'preserve_line_breaks',
    BILINGUAL_SUBTITLE_OUTPUT: 'bilingual_subtitle_output',
    ADD_TRANSLATOR_INFO: 'add_translator_info',
    SUBTITLE_VALIDATION_ENABLED: 'subtitle_validation_enabled',
    SUBTITLE_VALIDATION_MAXDURATIONSECS: 'subtitle_validation_maxdurationsecs',
    SUBTITLE_VALIDATION_MINDURATIONMS: 'subtitle_validation_mindurationms',
    SUBTITLE_VALIDATION_MINSUBTITLELENGTH: 'subtitle_validation_minsubtitlelength',
    SUBTITLE_VALIDATION_MAXSUBTITLELENGTH: 'subtitle_validation_maxsubtitlelength',
    SUBTITLE_VALIDATION_MAXFILESIZEBYTES: 'subtitle_validation_maxfilesizebytes',
    AI_CONTEXT_BEFORE: 'ai_context_before',
    AI_CONTEXT_AFTER: 'ai_context_after',
    AI_CONTEXT_USE_TRANSLATED: 'ai_context_use_translated',
    USE_BATCH_TRANSLATION: 'use_batch_translation',
    MAX_BATCH_SIZE: 'max_batch_size',
    USE_SUBTITLE_TAGGING: 'use_subtitle_tagging',
    REMOVE_LANGUAGE_TAG: 'remove_language_tag',
    SUBTITLE_TAG: 'subtitle_tag',
    SUBTITLE_NAMING_TEMPLATE: 'subtitle_naming_template',
    IGNORE_CAPTIONS: 'ignore_captions',
    CONSUME_EMBEDDED_TRACKS: 'consume_embedded_tracks',
    REQUEST_TIMEOUT: 'request_timeout',
    MAX_RETRIES: 'max_retries',
    RETRY_DELAY: 'retry_delay',
    RETRY_DELAY_MULTIPLIER: 'retry_delay_multiplier',
    AUTH_ENABLED: 'auth_enabled',
    NAVIGATE_TO_DETAILS_ON_REQUEST: 'navigate_to_details_on_request',
    OPENAI_REQUEST_TEMPLATE: 'openai_request_template',
    ANTHROPIC_REQUEST_TEMPLATE: 'anthropic_request_template',
    LOCAL_AI_CHAT_REQUEST_TEMPLATE: 'local_ai_chat_request_template',
    LOCAL_AI_GENERATE_REQUEST_TEMPLATE: 'local_ai_generate_request_template',
    DEEPSEEK_REQUEST_TEMPLATE: 'deepseek_request_template',
    GEMINI_REQUEST_TEMPLATE: 'gemini_request_template',
    MISTRAL_REQUEST_TEMPLATE: 'mistral_request_template',
    XAI_REQUEST_TEMPLATE: 'xai_request_template',
    LANGUAGE_CODE_FORMAT: 'language_code_format',
    RADARR_DEFAULT_INCLUDE: 'radarr_default_include',
    SONARR_DEFAULT_INCLUDE: 'sonarr_default_include',
    PLEX_URL: 'plex_url',
    PLEX_REFRESH_ENABLED: 'plex_refresh_enabled',
    WHISPER_ENDPOINT: 'whisper_endpoint',
    WHISPER_MODEL: 'whisper_model',
    NOTIFICATIONS_ENABLED: 'notifications_enabled',
    NOTIFY_WEBHOOK_URL: 'notify_webhook_url',
    NOTIFY_TELEGRAM_CHAT_ID: 'notify_telegram_chat_id',
    NOTIFY_EVENTS: 'notify_events'
} as const

export interface ISettings {
    radarr_url: string
    sonarr_url: string
    audio_id_url: string
    audio_id_model: string
    audio_id_writeback: string
    service_type: string
    libretranslate_url: string
    show_schedule: string
    movie_schedule: string
    max_translations_per_run: string
    translation_schedule: string
    source_languages: string | ILanguage[]
    target_languages: string | ILanguage[]
    /// R10-2 per-service language-pair routing map, stored as a JSON string
    /// (e.g. {"deepl":{"sources":["en"],"targets":["zh"]}}); absence = no restriction.
    service_language_pairs: string
    automation_enabled: string
    sonarr_settings_completed: string
    radarr_settings_completed: string
    openai_model: string
    anthropic_model: string
    anthropic_version: string
    local_ai_endpoint: string
    local_ai_model: string
    gemini_model: string
    deepseek_model: string
    mistral_model: string
    xai_model: string
    ai_prompt: string
    ai_user_prompt: string
    proofread_prompt: string
    proofread_user_prompt: string
    movie_age_threshold: string
    show_age_threshold: string
    fix_overlapping_subtitles: string
    strip_subtitle_formatting: string
    preserve_line_breaks: string
    bilingual_subtitle_output: string
    add_translator_info: string
    theme: ITheme
    subtitle_validation_enabled: string
    subtitle_validation_maxfilesizebytes: string
    subtitle_validation_minsubtitlelength: string
    subtitle_validation_maxsubtitlelength: string
    subtitle_validation_mindurationms: string
    subtitle_validation_maxdurationsecs: string
    ai_context_before: string
    ai_context_after: string
    ai_context_use_translated: string
    use_batch_translation: string
    max_batch_size: string
    use_subtitle_tagging: string
    remove_language_tag: string
    subtitle_tag: string
    subtitle_naming_template: string
    ignore_captions: string
    consume_embedded_tracks: string
    request_timeout: string
    max_retries: string
    retry_delay: string
    retry_delay_multiplier: string
    auth_enabled: string
    navigate_to_details_on_request: string
    openai_request_template: string
    anthropic_request_template: string
    local_ai_chat_request_template: string
    local_ai_generate_request_template: string
    deepseek_request_template: string
    gemini_request_template: string
    mistral_request_template: string
    xai_request_template: string
    language_code_format: string
    radarr_default_include: string
    sonarr_default_include: string
    plex_url: string
    plex_refresh_enabled: string
    whisper_endpoint: string
    whisper_model: string
    notifications_enabled: string
    notify_webhook_url: string
    notify_telegram_chat_id: string
    notify_events: string
}

export const ENCRYPTED_SETTINGS = {
    API_KEY: 'api_key',
    RADARR_API_KEY: 'radarr_api_key',
    SONARR_API_KEY: 'sonarr_api_key',
    OPENAI_API_KEY: 'openai_api_key',
    ANTHROPIC_API_KEY: 'anthropic_api_key',
    GEMINI_API_KEY: 'gemini_api_key',
    DEEPSEEK_API_KEY: 'deepseek_api_key',
    MISTRAL_API_KEY: 'mistral_api_key',
    XAI_API_KEY: 'xai_api_key',
    DEEPL_API_KEY: 'deepl_api_key',
    LIBRETRANSLATE_API_KEY: 'libretranslate_api_key',
    LOCAL_AI_API_KEY: 'local_ai_api_key',
    AUDIO_ID_API_KEY: 'audio_id_api_key',
    PLEX_TOKEN: 'plex_token',
    WHISPER_API_KEY: 'whisper_api_key',
    NOTIFY_TELEGRAM_BOT_TOKEN: 'notify_telegram_bot_token'
} as const

export interface IEncryptedSettingStates {
    api_key: boolean
    radarr_api_key: boolean
    sonarr_api_key: boolean
    openai_api_key: boolean
    anthropic_api_key: boolean
    gemini_api_key: boolean
    deepseek_api_key: boolean
    mistral_api_key: boolean
    xai_api_key: boolean
    deepl_api_key: boolean
    libretranslate_api_key: boolean
    local_ai_api_key: boolean
    audio_id_api_key: boolean
    plex_token: boolean
    whisper_api_key: boolean
    notify_telegram_bot_token: boolean
}

/**
 * Value domain of notify_events (B11): the comma-separated server-side
 * allow-list may only ever hold these keys — the settings card renders one
 * checkbox per entry and persists the selection joined with ",". Blank or
 * missing rows fall back to "downloaded,upgraded" server-side, and the
 * card keeps the last checked box checked so the UI never saves an empty
 * selection the runtime would silently re-expand into the default.
 */
export const NOTIFY_EVENTS = ['downloaded', 'upgraded', 'translation_failed', 'job_failed'] as const

export type NotifyEvent = (typeof NOTIFY_EVENTS)[number]

export const SERVICE_TYPE = {
    LIBRETRANSLATE: 'libretranslate',
    OPENAI: 'openai',
    ANTHROPIC: 'anthropic',
    LOCALAI: 'localai',
    DEEPL: 'deepl',
    GEMINI: 'gemini',
    DEEPSEEK: 'deepseek',
    MISTRAL: 'mistral',
    XAI: 'xai',
    GOOGLE: 'google',
    BING: 'bing',
    MICROSOFT: 'microsoft',
    YANDEX: 'yandex'
} as const

export type ServiceType = (typeof SERVICE_TYPE)[keyof typeof SERVICE_TYPE]

export interface IFilterOptions {
    logLevel: string
}

export interface ILogEntry {
    logLevel: string
    message: string
    timestamp: string
    formattedSource: string
    category: string
    stackTrace?: string
    /** Monotonic sequence from the SSE stream (L1b) — reconnect dedupe key. */
    seq?: number
    /** L2 correlation keys, stamped server-side at write time. */
    jobId?: string
    requestId?: string
    searchSessionId?: number
    mediaKey?: string
    provider?: string
}
