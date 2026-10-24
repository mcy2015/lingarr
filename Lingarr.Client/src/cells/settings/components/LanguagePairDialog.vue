<template>
    <!-- R10-2 每服务语言对路由编辑弹窗:由 FallbackOrderCard 的 langcap chip
         打开(「不限」= 从 service_language_pairs map 删除该服务条目);双多选
         只能产出文化表内的码,保存前对全局语言矩阵跑 chainCoverage 预检,
         任一对 available=0 阻断写库;内建能力表只读展示作参考。 -->
    <Teleport to="body">
        <Transition
            appear
            enter-active-class="transition-opacity duration-200 ease-in-out"
            leave-active-class="transition-opacity duration-200 ease-in-out"
            enter-from-class="opacity-0"
            leave-to-class="opacity-0">
            <div
                class="fixed inset-0 z-50 flex items-center justify-center bg-black/50 p-4"
                @click="$emit('close')"
                @keydown.escape="$emit('close')">
                <div
                    class="bg-secondary border-line max-h-[85vh] w-full max-w-md overflow-y-auto rounded-lg border p-5"
                    role="dialog"
                    aria-modal="true"
                    :aria-label="title"
                    data-test="pair-dialog"
                    @click.stop>
                    <h2 class="mb-4 text-[15px] font-semibold">{{ title }}</h2>

                    <div v-if="loading" class="text-secondary-content/60 text-sm">
                        {{ t('settings.languagePolicy.loading') }}
                    </div>
                    <template v-else>
                        <label
                            class="flex cursor-pointer items-center gap-2.5 text-[13px]"
                            data-test="pd-unrestricted-label">
                            <input
                                type="checkbox"
                                class="accent-accent cursor-pointer"
                                data-test="pd-unrestricted"
                                v-model="unrestricted" />
                            {{ t('settings.fallback.pairDialog.unrestricted') }}
                        </label>

                        <div class="mt-3 space-y-3">
                            <div>
                                <label class="text-secondary-content mb-1.5 block text-xs">
                                    {{ t('settings.fallback.pairDialog.sources') }}
                                </label>
                                <div data-test="pd-sources">
                                    <LanguageSelect
                                        v-model:selected="draftSources"
                                        :options="translateStore.getLanguages"
                                        :disabled="unrestricted" />
                                </div>
                            </div>
                            <div>
                                <label class="text-secondary-content mb-1.5 block text-xs">
                                    {{ t('settings.fallback.pairDialog.targets') }}
                                </label>
                                <div data-test="pd-targets">
                                    <LanguageSelect
                                        v-model:selected="draftTargets"
                                        :options="translateStore.getLanguages"
                                        :disabled="unrestricted" />
                                </div>
                            </div>
                        </div>
                        <p v-if="!canSave" class="text-danger mt-2 text-xs" data-test="pd-error">
                            {{ t('settings.fallback.pairDialog.noCodes') }}
                        </p>

                        <div class="border-line mt-4 rounded-md border px-3 py-2.5" data-test="pd-builtin">
                            <div class="text-secondary-content text-[11px] font-semibold">
                                {{ t('settings.fallback.pairDialog.builtinReference') }}
                            </div>
                            <div
                                class="mono text-secondary-content mt-1 text-[11.5px]"
                                :title="builtinCodes">
                                {{ builtinStatus }}<template v-if="builtinCodes"> · {{ builtinCodes }}</template>
                            </div>
                        </div>

                        <div class="mt-4 flex justify-end gap-2">
                            <button
                                type="button"
                                class="border-line text-primary-content hover:bg-tertiary cursor-pointer rounded-md border px-3 py-1.5 text-xs transition-colors"
                                data-test="pd-cancel"
                                @click="$emit('close')">
                                {{ t('settings.fallback.pairDialog.cancel') }}
                            </button>
                            <button
                                type="button"
                                class="bg-accent text-accent-content hover:bg-accent/90 cursor-pointer rounded-md px-3 py-1.5 text-xs font-semibold transition-colors disabled:cursor-not-allowed disabled:opacity-50"
                                :disabled="!canSave"
                                data-test="pd-save"
                                @click="save">
                                {{ t('settings.fallback.pairDialog.save') }}
                            </button>
                        </div>
                    </template>
                </div>
            </div>
        </Transition>
    </Teleport>
</template>

<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import axios from 'axios'
import { translateService } from '@/cells/app/api/translateService'
import { useSettingStore } from '@/cells/app/stores/setting'
import { useToastStore } from '@/cells/app/stores/toast'
import { useTranslateStore } from '@/cells/app/stores/translate'
import { ILanguage, IServiceLanguageResponse, SETTINGS } from '@/types'
import { parseServiceChain } from '@/cells/app/utils/serviceChain'
import {
    computeChainCoverage,
    ServiceConfiguredPairs,
    ServiceLanguageTable
} from '@/cells/settings/services/chainCoverage'
import LanguageSelect from '@/cells/settings/components/LanguageSelect.vue'

const props = defineProps<{
    serviceType: string
}>()

const emit = defineEmits<{
    (e: 'close'): void
}>()

const { t } = useI18n()
const settingStore = useSettingStore()
const toastStore = useToastStore()
const translateStore = useTranslateStore()
const translateApi = translateService(axios)

const title = computed(() => t('settings.fallback.pairDialog.title', { service: props.serviceType }))

// ── 数据:链上各服务的语言能力表(含 ConfiguredPairs) ────────────
const tables = ref<Record<string, ServiceLanguageTable>>({})
const loading = ref(true)

const chain = computed(() =>
    parseServiceChain(settingStore.getSetting(SETTINGS.SERVICE_TYPE) as string)
)

/// R10-2: configuredPairs 已归位 IServiceLanguageResponse(驼峰 wire 形态);
/// 缺省或 null 都归一为 null。
function readConfiguredPairs(response: IServiceLanguageResponse): ServiceConfiguredPairs | null {
    return response.configuredPairs ?? null
}

async function fetchTables(): Promise<void> {
    const members = [...new Set(chain.value)]
    const next: Record<string, ServiceLanguageTable> = {}
    if (members.length > 0) {
        const results = await Promise.allSettled(
            members.map((serviceType) => translateApi.getServiceLanguages(serviceType))
        )
        results.forEach((result, index) => {
            if (result.status === 'fulfilled') {
                next[members[index]] = {
                    serviceType: result.value.serviceType,
                    status: result.value.status,
                    languages: result.value.languages,
                    configuredPairs: readConfiguredPairs(result.value)
                }
            } else {
                next[members[index]] = {
                    serviceType: members[index],
                    status: 'unknown',
                    languages: []
                }
            }
        })
    }
    tables.value = next
}

// ── 草稿:「不限」默认开(=未配置);关掉才能勾选 sources/targets ──
const unrestricted = ref(true)
const draftSources = ref<ILanguage[]>([])
const draftTargets = ref<ILanguage[]>([])

/// 存量码回填 ILanguage:文化表内同名者以表内 name 为准,表外码原样保留。
function toLanguage(code: string): ILanguage {
    const known = translateStore.getLanguages.find(
        (candidate) => candidate.code.toLowerCase() === code.toLowerCase()
    )
    return known ? { code: known.code, name: known.name } : { code, name: code }
}

function initDraft(): void {
    const pairs = tables.value[props.serviceType]?.configuredPairs ?? null
    if (pairs) {
        unrestricted.value = false
        draftSources.value = (pairs.sources ?? []).map(toLanguage)
        draftTargets.value = (pairs.targets ?? []).map(toLanguage)
    } else {
        unrestricted.value = true
        draftSources.value = []
        draftTargets.value = []
    }
}

const canSave = computed(
    () => unrestricted.value || (draftSources.value.length > 0 && draftTargets.value.length > 0)
)

// ── 内建能力只读参考(同一 langcap 数据源) ──────────────────────
const builtinStatus = computed(() => {
    const table = tables.value[props.serviceType]
    if (!table || table.status === 'unknown') return t('settings.fallback.langcapUnknown')
    if (table.status === 'unrestricted') return t('settings.fallback.langcapUnrestricted')
    return t('settings.fallback.langcapAll')
})

const builtinCodes = computed(() => {
    const table = tables.value[props.serviceType]
    if (!table || table.status !== 'restricted') return ''
    return table.languages.map((language) => language.code).join(', ')
})

// ── 保存:组装整链 map → 矩阵预检 → 写库 ────────────────────────
type PairsMap = Record<string, { sources: string[]; targets: string[] }>

function parsePairsMap(): PairsMap {
    const raw = settingStore.getSetting(SETTINGS.SERVICE_LANGUAGE_PAIRS)
    if (typeof raw !== 'string' || raw.trim() === '') return {}
    try {
        const parsed: unknown = JSON.parse(raw)
        return parsed && typeof parsed === 'object' && !Array.isArray(parsed)
            ? (parsed as PairsMap)
            : {}
    } catch {
        return {}
    }
}

/// 对全局语言矩阵(与 LanguagePolicyCard 同源)跑含草稿过滤器的覆盖:
/// 任一对 available=0 → 返回该对,保存阻断。其他服务的存量配置也一并
/// 应用到预检表上;「不限」(条目被删)必须清掉本服务可能存在的旧配置。
const toCodes = (value: string | ILanguage[]): string[] =>
    (Array.isArray(value) ? value : []).map((language) => language.code)

function findBlockedPair(map: PairsMap): { source: string; target: string } | null {
    const sources = toCodes(settingStore.getSettings.source_languages)
    const targets = toCodes(settingStore.getSettings.target_languages)
    if (chain.value.length === 0 || sources.length === 0 || targets.length === 0) return null

    const precheck: Record<string, ServiceLanguageTable> = { ...tables.value }
    for (const [service, entry] of Object.entries(map)) {
        precheck[service] = {
            ...(precheck[service] ?? {
                serviceType: service,
                status: 'unknown',
                languages: []
            }),
            serviceType: service,
            configuredPairs: { sources: entry.sources, targets: entry.targets }
        }
    }
    if (!(props.serviceType in map)) {
        const own = precheck[props.serviceType]
        if (own) precheck[props.serviceType] = { ...own, configuredPairs: null }
    }

    for (const row of computeChainCoverage(chain.value, precheck, sources, targets)) {
        if (row.available === 0) return { source: row.source, target: row.target }
    }
    return null
}

async function save(): Promise<void> {
    if (!canSave.value) return

    const map = parsePairsMap()
    if (unrestricted.value) {
        delete map[props.serviceType]
    } else {
        map[props.serviceType] = {
            sources: draftSources.value.map((language) => language.code),
            targets: draftTargets.value.map((language) => language.code)
        }
    }

    const blocked = findBlockedPair(map)
    if (blocked) {
        toastStore.push({
            message: t('settings.fallback.pairDialog.blockedZero', {
                source: blocked.source,
                target: blocked.target
            }),
            type: 'error'
        })
        return
    }

    await settingStore.updateSetting(
        SETTINGS.SERVICE_LANGUAGE_PAIRS,
        JSON.stringify(map),
        true
    )
    toastStore.push({ message: t('common.saved'), type: 'success' })
    emit('close')
}

onMounted(() => {
    void translateStore.setLanguages()
    void (async () => {
        await fetchTables()
        initDraft()
        loading.value = false
    })()
})
</script>
