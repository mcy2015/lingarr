import { ILanguage } from '@/types'

/// Raw shape of the optional configuredPairs field on the R10-2
/// ServiceLanguageResponse payload: camelCase wire form (the API runs a
/// camelCase naming policy); absent or null when the service has no
/// configured pairs (unrestricted).
export interface ServiceConfiguredPairs {
    sources?: string[] | null
    targets?: string[] | null
}

/// Language capability of one chain member, as answered by
/// GET /api/translate/languages/{serviceType} (P1-3), plus the R10-2
/// per-service configured language pairs when present.
export interface ServiceLanguageTable {
    serviceType: string
    status: 'restricted' | 'unrestricted' | 'unknown'
    languages: ILanguage[]
    configuredPairs?: ServiceConfiguredPairs | null
}

/// Derived, read-only coverage of one source × target pair across the chain.
export interface CoverageRow {
    source: string
    target: string
    total: number
    available: number
    missing: string[]
    unknown: number
}

/// Two codes refer to the same language when equal (case-insensitive) or one
/// is the neutral root of the other ("en" vs "en-US") — the client-side
/// mirror of the server's GetBestMatch tiers, kept coarse on purpose.
function codeMatches(requested: string, offered: string): boolean {
    const a = requested.toLowerCase()
    const b = offered.toLowerCase()
    if (a === b) return true
    const rootA = a.split('-')[0]
    const rootB = b.split('-')[0]
    return rootA === rootB && rootA.length > 0
}

/// Whether the configured-pairs map (R10-2 service_language_pairs) allows
/// this service to take the pair. No entry (or a null field) = unrestricted;
/// a side left null/absent/empty or containing "*" = that side allows any
/// code; otherwise the side's codes are matched coarsely via codeMatches.
export function pairAllowedByConfig(
    table: ServiceLanguageTable,
    source: string,
    target: string
): boolean {
    const pairs = table.configuredPairs
    if (!pairs) return true
    /// A missing side is unrestricted (the backend reports omitted sides as
    /// ["*"]); an explicitly empty array is fail-closed, mirroring the
    /// server-side ReadSide semantics.
    const sideAllows = (side: string[] | null | undefined, code: string): boolean => {
        if (!side) return true
        if (side.length === 0) return false
        if (side.includes('*')) return true
        return side.some((entry) => codeMatches(code, entry))
    }
    return sideAllows(pairs.sources, source) && sideAllows(pairs.targets, target)
}

/// Whether a table can serve the pair — two layers stacked (R10-2):
/// built-in capability (unrestricted AI-style services serve anything;
/// restricted ones need both codes present) AND the configured-pairs filter
/// above. A config disallow wins even over an unknown capability (the pair
/// is provably not served); an allowed config does not rescue an unknown
/// table, which stays unknown (null) so coverage never guesses available.
export function pairSupported(
    table: ServiceLanguageTable,
    source: string,
    target: string
): boolean | null {
    if (!pairAllowedByConfig(table, source, target)) return false
    if (table.status === 'unrestricted') return true
    if (table.status === 'unknown') return null
    const hasSource = table.languages.some((language) => codeMatches(source, language.code))
    const hasTarget = table.languages.some((language) => codeMatches(target, language.code))
    return hasSource && hasTarget
}

/// Coverage of every source × target combination over the chain members
/// (P1-3): "3/3" when everyone can serve, missing lists the providers that
/// cannot, unknown counts tables that could not be retrieved. Since R10-2
/// "can serve" stacks built-in capability with the configured-pairs filter
/// (see pairSupported), so a narrowed service counts as missing for pairs
/// outside its configured set.
export function computeChainCoverage(
    chain: string[],
    tables: Record<string, ServiceLanguageTable>,
    sources: string[],
    targets: string[]
): CoverageRow[] {
    const rows: CoverageRow[] = []
    for (const source of sources) {
        for (const target of targets) {
            const missing: string[] = []
            let available = 0
            let unknown = 0
            for (const serviceType of chain) {
                const table = tables[serviceType]
                if (!table) {
                    unknown++
                    continue
                }
                const supported = pairSupported(table, source, target)
                if (supported === null) {
                    unknown++
                } else if (supported) {
                    available++
                } else {
                    missing.push(serviceType)
                }
            }
            rows.push({
                source: source.toUpperCase(),
                target: target.toUpperCase(),
                total: chain.length,
                available,
                missing,
                unknown
            })
        }
    }
    return rows
}
