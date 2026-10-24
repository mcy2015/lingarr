// @vitest-environment happy-dom
// R10-2 LanguagePairDialog: per-service language-pair editor opened from the
// FallbackOrderCard langcap chip. Unrestricted (default) saves by deleting the
// service entry from the service_language_pairs map; picking codes writes the
// merged map as JSON through the setting store — but only after the precheck
// (computeChainCoverage over the global source × target matrix, draft filter
// applied) proves every pair still has an available service. The two
// ConfiguredPairs payload shapes (value / null) must initialize the draft.
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils'
import LanguagePairDialog from '@/cells/settings/components/LanguagePairDialog.vue'
import { useSettingStore } from '@/cells/app/stores/setting'
import { useToastStore } from '@/cells/app/stores/toast'
import { ILanguage, IServiceLanguageResponse, SETTINGS } from '@/types'
import en from '@/i18n/locales/en.json'

const getServiceLanguages = vi.hoisted(() => vi.fn())
const getLanguages = vi.hoisted(() => vi.fn())
const setSetting = vi.hoisted(() => vi.fn().mockResolvedValue(undefined))

vi.mock('@/cells/app/api/translateService', () => ({
    translateService: () => ({
        getServiceLanguages,
        getLanguages
    })
}))

vi.mock('@/cells/app/api/settingService', () => ({
    settingService: () => ({
        setSetting,
        getSettings: vi.fn().mockResolvedValue({}),
        getEncryptedSettingStates: vi.fn().mockResolvedValue({})
    })
}))

const i18n = createI18n({
    legacy: false,
    locale: 'en',
    messages: { en },
    missingWarn: false,
    fallbackWarn: false
})

const language = (code: string): ILanguage => ({ code, name: code })

interface MountOptions {
    chain: string
    pairs?: string
    sources?: ILanguage[]
    targets?: ILanguage[]
}

/// The dialog teleports to document.body — unmount after each test so a
/// failing case cannot leak its modal into the next one's document queries.
let activeWrapper: VueWrapper | null = null

afterEach(() => {
    activeWrapper?.unmount()
    activeWrapper = null
})

beforeEach(() => {
    getServiceLanguages.mockReset()
    getLanguages.mockReset()
    setSetting.mockClear()
    getLanguages.mockResolvedValue([
        { code: 'en', name: 'English' },
        { code: 'ja', name: 'Japanese' },
        { code: 'zh', name: 'Chinese' }
    ])
})

async function mountDialog(serviceType: string, options: MountOptions) {
    const pinia = createPinia()
    const settingStore = useSettingStore(pinia)
    settingStore.storeSetting(SETTINGS.SERVICE_TYPE, options.chain)
    settingStore.storeSetting(SETTINGS.SOURCE_LANGUAGES, options.sources ?? [language('en'), language('ja')])
    settingStore.storeSetting(SETTINGS.TARGET_LANGUAGES, options.targets ?? [language('zh')])
    if (options.pairs !== undefined) {
        settingStore.storeSetting(SETTINGS.SERVICE_LANGUAGE_PAIRS, options.pairs)
    }

    const wrapper = mount(LanguagePairDialog, {
        props: { serviceType },
        global: { plugins: [pinia, i18n] }
    })
    activeWrapper = wrapper
    await flushPromises()
    return { wrapper, settingStore, toastStore: useToastStore(pinia) }
}

const deeplTable = (codes: string[]): IServiceLanguageResponse => ({
    serviceType: 'deepl',
    status: 'restricted',
    languages: codes.map((code) => ({ code, name: code }))
})

describe('LanguagePairDialog · 初始化(ConfiguredPairs 两形态)', () => {
    it('prefills sources/targets and unticks unrestricted when ConfiguredPairs has a value', async () => {
        getServiceLanguages.mockImplementation(async (serviceType: string) =>
            serviceType === 'deepl'
                ? {
                      serviceType,
                      status: 'restricted',
                      languages: [language('en'), language('zh')],
                      configuredPairs: { sources: ['en'], targets: ['zh'] }
                  }
                : { serviceType, status: 'unrestricted', languages: [] }
        )

        await mountDialog('deepl', { chain: '["deepl","openai"]' })

        const modal = document.querySelector('[data-test="pair-dialog"]')!
        expect(
            (modal.querySelector('[data-test="pd-unrestricted"]') as HTMLInputElement).checked
        ).toBe(false)
        expect(modal.querySelector('[data-test="pd-sources"] [data-test="language-chip-EN"]')).not.toBeNull()
        expect(modal.querySelector('[data-test="pd-targets"] [data-test="language-chip-ZH"]')).not.toBeNull()

        // built-in capability stays visible as the read-only reference
        const builtin = modal.querySelector('[data-test="pd-builtin"]')!
        expect(builtin.textContent).toContain(en.settings.fallback.langcapAll)
        expect(builtin.textContent).toContain('en, zh')
        // the title names the service being edited (teleported → document)
        expect(modal.textContent).toContain(
            en.settings.fallback.pairDialog.title.replace('{service}', 'deepl')
        )
    })

    it('defaults to unrestricted with empty drafts when ConfiguredPairs is null', async () => {
        getServiceLanguages.mockImplementation(async (serviceType: string) =>
            serviceType === 'deepl'
                ? {
                      serviceType,
                      status: 'restricted',
                      languages: [language('en'), language('zh')],
                      configuredPairs: null
                  }
                : { serviceType, status: 'unrestricted', languages: [] }
        )

        await mountDialog('deepl', { chain: '["deepl","openai"]' })

        const modal = document.querySelector('[data-test="pair-dialog"]')!
        expect(
            (modal.querySelector('[data-test="pd-unrestricted"]') as HTMLInputElement).checked
        ).toBe(true)
        expect(modal.querySelector('[data-test="language-chip-EN"]')).toBeNull()
    })
})

describe('LanguagePairDialog · 保存', () => {
    it('saving the unrestricted default deletes the service entry from the map', async () => {
        getServiceLanguages.mockImplementation(async (serviceType: string) =>
            serviceType === 'deepl'
                ? { serviceType, status: 'restricted', languages: [language('en'), language('zh')] }
                : { serviceType, status: 'unrestricted', languages: [] }
        )

        const { settingStore, toastStore } = await mountDialog('deepl', {
            chain: '["deepl","openai"]',
            pairs: '{"deepl":{"sources":["en"],"targets":["zh"]},"openai":{"sources":["ja"],"targets":["zh"]}}'
        })

        ;(document.querySelector('[data-test="pd-save"]') as HTMLButtonElement).click()
        await flushPromises()

        expect(settingStore.getSetting(SETTINGS.SERVICE_LANGUAGE_PAIRS)).toBe(
            '{"openai":{"sources":["ja"],"targets":["zh"]}}'
        )
        expect(setSetting).toHaveBeenCalledWith(
            'service_language_pairs',
            '{"openai":{"sources":["ja"],"targets":["zh"]}}'
        )
        expect(toastStore.toasts[0].type).toBe('success')
    })

    it('picking codes writes the merged map as JSON and validates before enabling save', async () => {
        getServiceLanguages.mockImplementation(async (serviceType: string) =>
            serviceType === 'deepl'
                ? { serviceType, status: 'restricted', languages: [language('en'), language('ja'), language('zh')] }
                : { serviceType, status: 'unrestricted', languages: [] }
        )

        const { settingStore } = await mountDialog('deepl', {
            chain: '["deepl","openai"]',
            pairs: '{"openai":{"sources":["ja"],"targets":["zh"]}}'
        })

        // the dialog teleports to body — drive it through the document,
        // not wrapper.find (LanguagePolicyCard.spec precedent)
        const modal = document.querySelector('[data-test="pair-dialog"]')!

        // leave unrestricted, pick one source and one target
        const unrestricted = modal.querySelector('[data-test="pd-unrestricted"]') as HTMLInputElement
        unrestricted.checked = false
        unrestricted.dispatchEvent(new Event('change'))
        await flushPromises()

        // one side still empty → save blocked with the noCodes hint
        ;(modal.querySelector('[data-test="pd-sources"] [data-test="language-select-trigger"]') as HTMLElement).click()
        await flushPromises()
        ;(modal.querySelector('[data-test="pd-sources"] [data-test="language-option-en"]') as HTMLElement).click()
        await flushPromises()
        expect((modal.querySelector('[data-test="pd-save"]') as HTMLButtonElement).disabled).toBe(true)
        expect(modal.querySelector('[data-test="pd-error"]')).not.toBeNull()

        ;(modal.querySelector('[data-test="pd-targets"] [data-test="language-select-trigger"]') as HTMLElement).click()
        await flushPromises()
        ;(modal.querySelector('[data-test="pd-targets"] [data-test="language-option-zh"]') as HTMLElement).click()
        await flushPromises()
        const saveButton = modal.querySelector('[data-test="pd-save"]') as HTMLButtonElement
        expect(saveButton.disabled).toBe(false)

        saveButton.click()
        await flushPromises()

        expect(
            JSON.parse(settingStore.getSetting(SETTINGS.SERVICE_LANGUAGE_PAIRS) as string)
        ).toEqual({
            openai: { sources: ['ja'], targets: ['zh'] },
            deepl: { sources: ['en'], targets: ['zh'] }
        })
    })

    it('blocks the write with an error toast when a matrix pair would end up with zero available services', async () => {
        // single-service chain whose table lacks ja → JA→ZH has 0 available
        getServiceLanguages.mockImplementation(
            async () => await Promise.resolve(deeplTable(['en', 'zh']))
        )

        const { settingStore, toastStore } = await mountDialog('deepl', {
            chain: '["deepl"]'
        })

        ;(document.querySelector('[data-test="pd-save"]') as HTMLButtonElement).click()
        await flushPromises()

        expect(settingStore.getSetting(SETTINGS.SERVICE_LANGUAGE_PAIRS)).toBeUndefined()
        expect(setSetting).not.toHaveBeenCalled()
        expect(toastStore.toasts[0].type).toBe('error')
        expect(toastStore.toasts[0].message).toBe(
            en.settings.fallback.pairDialog.blockedZero
                .replace('{source}', 'JA')
                .replace('{target}', 'ZH')
        )
        // the dialog stays open for the user to adjust
        expect(document.querySelector('[data-test="pair-dialog"]')).not.toBeNull()
    })
})
