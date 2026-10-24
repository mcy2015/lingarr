<template>
    <!-- ═══ 回退顺序卡(原型 screen-06 A 组 .fb-row 形态):service_type
         JSON 数组的唯一编辑点 —— ↑↓/移除/添加全部写回数组,首位即默认服务。
         langcap chip 派生自 GET /api/translate/languages/{serviceType}:点击
         打开该服务的语言对编辑弹窗(R10-2),已配置服务显示第四态徽标。 -->
    <div class="border-line bg-secondary rounded-md border" data-test="fallback-card">
        <div class="border-line flex flex-wrap items-center gap-2.5 border-b px-4 py-3">
            <h2 class="text-[13px] font-semibold">{{ t('settings.fallback.title') }}</h2>
            <span class="text-secondary-content ml-auto text-[11px]">
                {{ t('settings.fallback.meta') }}
            </span>
        </div>

        <div
            v-for="(member, index) in rows"
            :key="member"
            class="border-line flex flex-wrap items-center gap-2.5 border-b px-4 py-2.5 text-[13px] last:border-b-0"
            :data-test="`fb-row-${index}`">
            <span class="mono text-secondary-content w-4 flex-none text-[11px]">{{ index + 1 }}</span>
            <span class="dot flex-none" :class="dotFor(member)"></span>
            <b class="min-w-0 truncate">{{ nameFor(member) }}</b>
            <span
                class="mono text-secondary-content rounded-[3px] border border-line bg-tertiary px-1.5 py-px text-[10.5px] flex-none"
                :data-test="`fb-role-${index}`">
                {{ index === 0 ? t('settings.fallback.primary') : t('settings.fallback.fallbackSlot') }}
            </span>
            <!-- langcap chip:能力三态 + 已配置第四态,点击打开语言对编辑弹窗 -->
            <button
                type="button"
                class="mono cursor-pointer rounded-[3px] border px-1.5 py-px text-[10.5px] transition-colors"
                :class="langcapClass(member)"
                :data-test="`fb-langcap-${index}`"
                :title="langcapTitle(member)"
                @click="openPairDialog(member)">
                {{ langcapLabel(member) }}
            </button>
            <span class="ml-auto flex flex-none gap-1.5">
                <button
                    type="button"
                    class="border-line text-primary-content hover:bg-tertiary focus-visible:ring-accent cursor-pointer rounded-md border px-2 py-0.5 text-xs transition-colors focus-visible:ring-2 focus-visible:outline-none disabled:cursor-not-allowed disabled:opacity-40"
                    :disabled="index === 0"
                    :title="t('services.moveUp')"
                    :aria-label="t('services.moveUp')"
                    :data-test="`fb-up-${index}`"
                    @click="move(index, -1)">
                    ↑
                </button>
                <button
                    type="button"
                    class="border-line text-primary-content hover:bg-tertiary focus-visible:ring-accent cursor-pointer rounded-md border px-2 py-0.5 text-xs transition-colors focus-visible:ring-2 focus-visible:outline-none disabled:cursor-not-allowed disabled:opacity-40"
                    :disabled="index === rows.length - 1"
                    :title="t('services.moveDown')"
                    :aria-label="t('services.moveDown')"
                    :data-test="`fb-down-${index}`"
                    @click="move(index, 1)">
                    ↓
                </button>
                <button
                    type="button"
                    class="border-danger/50 text-danger hover:bg-danger/10 focus-visible:ring-danger cursor-pointer rounded-md border px-2 py-0.5 text-xs transition-colors focus-visible:ring-2 focus-visible:outline-none disabled:cursor-not-allowed disabled:opacity-40"
                    :disabled="rows.length <= 1"
                    :title="t('services.removeService')"
                    :aria-label="t('services.removeService')"
                    :data-test="`fb-remove-${index}`"
                    @click="remove(index)">
                    {{ t('services.removeService') }}
                </button>
            </span>
        </div>

        <!-- 末行:添加未上链的服务(①A 勾选确认)。卡片位于页面下部,面板行内
             向下展开 —— 正常文档流不会被滚动容器裁切,比 fixed 钳制菜单更稳。 -->
        <button
            type="button"
            class="text-secondary-content hover:text-primary-content w-full cursor-pointer px-4 py-2.5 text-left text-[13px] transition-colors"
            :aria-expanded="addPanelOpen"
            data-test="fb-add"
            @click="toggleAddPanel">
            {{ t('settings.fallback.add') }}
        </button>

        <!-- 复选面板:候选 = 未上链服务;点行仅勾选,确认才写链(支持全不选) -->
        <div
            v-if="addPanelOpen"
            class="border-line border-t px-4 py-3"
            data-test="fb-add-panel">
            <label
                v-for="candidate in addCandidates"
                :key="candidate.provider"
                class="hover:bg-tertiary flex cursor-pointer items-center gap-2.5 rounded px-1 py-1.5 text-[13px] transition-colors"
                :data-test="`fb-add-candidate-${candidate.provider}`">
                <input
                    type="checkbox"
                    class="accent-accent cursor-pointer"
                    :data-test="`fb-add-candidate-check-${candidate.provider}`"
                    :value="candidate.provider"
                    v-model="addSelection" />
                <b class="min-w-0 truncate">{{ candidate.displayName }}</b>
            </label>
            <div class="mt-2.5 flex justify-end gap-2">
                <button
                    type="button"
                    class="border-line text-primary-content hover:bg-tertiary cursor-pointer rounded-md border px-2.5 py-1 text-xs transition-colors"
                    data-test="fb-add-cancel"
                    @click="cancelAdd">
                    {{ t('settings.fallback.addCancel') }}
                </button>
                <button
                    type="button"
                    class="bg-accent text-accent-content hover:bg-accent/90 cursor-pointer rounded-md px-2.5 py-1 text-xs font-semibold transition-colors disabled:cursor-not-allowed disabled:opacity-50"
                    :disabled="addSelection.length === 0"
                    data-test="fb-add-confirm"
                    @click="confirmAdd">
                    {{ t('settings.fallback.addConfirm', { count: addSelection.length }) }}
                </button>
            </div>
        </div>
        <!-- R10-2 语言对编辑弹窗:仅链上成员的 chip 可打开;关闭后重取链上
             语言表,让「已配置」徽标与弹窗内状态保持一致 -->
        <LanguagePairDialog
            v-if="pairDialogService"
            :service-type="pairDialogService"
            @close="closePairDialog" />
    </div>
</template>

<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import axios from 'axios'
import { ITranslationServiceHealth, SETTINGS } from '@/types'
import { useSettingStore } from '@/cells/app/stores/setting'
import { useToastStore } from '@/cells/app/stores/toast'
import useServiceChain from '@/cells/settings/composables/useServiceChain'
import { translateService } from '@/cells/app/api/translateService'
import { ServiceLanguageTable } from '@/cells/settings/services/chainCoverage'
import LanguagePairDialog from '@/cells/settings/components/LanguagePairDialog.vue'

const props = defineProps<{
    /// health rows for the dots (the providers grid fetches them already)
    health: ITranslationServiceHealth[]
}>()

const { t } = useI18n()
const settingStore = useSettingStore()
const toastStore = useToastStore()
const translateApi = translateService(axios)

// 链派生与页面网格共用 useServiceChain(同一 store 派生 computed,不再各自 parse)
const { chain, offChain } = useServiceChain()
const rows = chain

const healthFor = (member: string) => props.health.find((row) => row.provider === member)

const nameFor = (member: string): string => healthFor(member)?.displayName ?? member

function dotFor(member: string): string {
    const row = healthFor(member)
    if (!row || !row.configured) return 'bg-line'
    if (row.successRate == null || row.successRate >= 0.8) return 'bg-success'
    if (row.successRate >= 0.5) return 'bg-warning'
    return 'bg-danger'
}

// ── langcap 派生(能力三态 + R10-2 已配置第四态) ────────────────
const tables = ref<Record<string, ServiceLanguageTable>>({})

/// 设置 store 异步加载完成可能晚于挂载(mount 时链常为空),immediate
/// watch 保证链到位即取数,链增删/重排也自然刷新。
watch(chain, () => void fetchTables(), { immediate: true })

async function fetchTables(): Promise<void> {
    const members = [...new Set(chain.value)]
    if (members.length === 0) {
        tables.value = {}
        return
    }
    const results = await Promise.allSettled(
        members.map((serviceType) => translateApi.getServiceLanguages(serviceType))
    )
    const next: Record<string, ServiceLanguageTable> = {}
    results.forEach((result, index) => {
        if (result.status === 'fulfilled') {
            next[members[index]] = {
                serviceType: result.value.serviceType,
                status: result.value.status,
                languages: result.value.languages,
                configuredPairs: result.value.configuredPairs ?? null
            }
        } else {
            next[members[index]] = { serviceType: members[index], status: 'unknown', languages: [] }
        }
    })
    tables.value = next
}

function langcapLabel(member: string): string {
    const table = tables.value[member]
    if (!table) return t('settings.fallback.langcapUnknown')
    if (table.configuredPairs != null) return t('settings.fallback.langcapConfigured')
    if (table.status === 'unrestricted') return t('settings.fallback.langcapUnrestricted')
    if (table.status === 'restricted') return t('settings.fallback.langcapAll')
    return t('settings.fallback.langcapUnknown')
}

/// title 附带语言表前几个语言码(restricted 且表非空时);已配置态提示点击编辑
function langcapTitle(member: string): string {
    const table = tables.value[member]
    if (!table) return t('settings.fallback.langcapUnknownTitle')
    if (table.configuredPairs != null) return t('settings.fallback.langcapConfiguredTitle')
    if (table.status === 'unrestricted') return t('settings.fallback.langcapUnrestrictedTitle')
    if (table.status === 'restricted') {
        const codes = table.languages.map((language) => language.code)
        const preview =
            codes.length > 0 ? ` · ${codes.slice(0, 5).join(', ')}${codes.length > 5 ? ', …' : ''}` : ''
        return `${t('settings.fallback.langcapAllTitle')}${preview}`
    }
    return t('settings.fallback.langcapUnknownTitle')
}

function langcapClass(member: string): string {
    const table = tables.value[member]
    if (table?.configuredPairs != null) {
        return 'border-accent bg-accent/10 text-accent'
    }
    if (table?.status === 'restricted') {
        return 'border-success/40 bg-success/10 text-success-content'
    }
    if (table?.status === 'unrestricted') {
        return 'border-line bg-tertiary text-secondary-content'
    }
    return 'border-line bg-tertiary text-secondary-content/70'
}

// ── 语言对编辑弹窗(R10-2) ─────────────────────────────────
const pairDialogService = ref<string | null>(null)

function openPairDialog(member: string): void {
    pairDialogService.value = member
}

function closePairDialog(): void {
    pairDialogService.value = null
    // 弹窗可能改写了该服务的语言对配置,重取链上表刷新徽标态
    void fetchTables()
}

// ── 写回 service_type 数组 ──────────────────────────────────────
async function writeChain(next: string[]): Promise<void> {
    await settingStore.updateSetting(SETTINGS.SERVICE_TYPE, JSON.stringify(next), true)
}

function move(index: number, delta: number): void {
    const target = index + delta
    if (target < 0 || target >= rows.value.length) return
    const next = [...rows.value]
    const moved = next[index]
    next[index] = next[target]
    next[target] = moved
    writeChain(next)
}

function remove(index: number): void {
    if (rows.value.length <= 1) return
    const member = rows.value[index]
    writeChain(rows.value.filter((_, currentIndex) => currentIndex !== index))
    toastStore.push({ message: t('settings.fallback.removed', { service: nameFor(member) }), type: 'success' })
}

// ── 添加未上链服务(①A 勾选确认)─────────────────────────────────
// 候选 = 全部未上链服务(与页面网格「＋添加服务」同源 offChain 派生);
// 勾选只改本地 selection,「添加 N 项」确认才逐个追加链尾并写回 service_type。
const addPanelOpen = ref(false)
const addSelection = ref<string[]>([])

const addCandidates = computed(() => offChain(props.health))

function toggleAddPanel(): void {
    if (addCandidates.value.length === 0) {
        toastStore.push({ message: t('settings.fallback.allChained'), type: 'info' })
        return
    }
    addPanelOpen.value = !addPanelOpen.value
    if (!addPanelOpen.value) addSelection.value = []
}

function cancelAdd(): void {
    addPanelOpen.value = false
    addSelection.value = []
}

async function confirmAdd(): Promise<void> {
    const picked = addCandidates.value.filter((row) => addSelection.value.includes(row.provider))
    if (picked.length === 0) return
    const next = [...rows.value, ...picked.map((row) => row.provider)]
    addPanelOpen.value = false
    addSelection.value = []
    await writeChain(next)
    toastStore.push({
        message: t('settings.fallback.addedCount', { count: picked.length }),
        type: 'success'
    })
}
</script>

<style scoped>
.dot {
    width: 7px;
    height: 7px;
    border-radius: 50%;
    display: inline-block;
}
</style>
