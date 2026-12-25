import { Injectable, Pipe, PipeTransform, computed, effect, inject, signal } from '@angular/core';
import { TenantService } from '../../pages/service/tenant.service';
import { industryLayout } from '../industry/industry-layouts';
import { MENU_FEATURES, MenuFeature } from '../industry/menu-features';
import { EN, EN_BY_INDUSTRY, LabelKey, LabelSet } from './labels.en';
import { UR, UR_BY_INDUSTRY } from './labels.ur';

/**
 * What the screens say. One list per language, and in it one short list per industry with only the words it says differently.
 *
 * Another industry (retail): add its words to EN_BY_INDUSTRY. Another language: add its list beside labels.ur.ts and name it here. A label
 * missing from either is shown in the next best one: the language's industry word, the language's own, then English the same way.
 */
/** `name` is the language's own name for itself. `dir` is the way its text runs; the pages keep their left to right layout. */
export interface Language { name: string; dir: 'ltr' | 'rtl'; all: LabelSet; byIndustry: Record<string, LabelSet>; }

export const LANGUAGES: Record<string, Language> = {
    en: { name: 'English', dir: 'ltr', all: EN, byIndustry: EN_BY_INDUSTRY },
    ur: { name: 'اردو', dir: 'rtl', all: UR, byIndustry: UR_BY_INDUSTRY }
};

export type LabelValues = Record<string, string | number>;
const WORD = 'word.';

/** The label, or undefined when no list has it. */
export function findLabel(key: LabelKey, industry: string | null, language = 'en', languages: Record<string, Language> = LANGUAGES): string | undefined {
    for (const list of language === 'en' ? [languages['en']] : [languages[language], languages['en']]) {
        const text = (industry ? list?.byIndustry[industry]?.[key] : undefined) ?? list?.all[key];
        if (text !== undefined) return text;
    }
    return undefined;
}

/** The label with the business's words and the page's values in it. */
export function labelText(key: LabelKey, industry: string | null, values: LabelValues = {}, language = 'en', languages: Record<string, Language> = LANGUAGES): string {
    // A menu name no list has is the feature's generic one.
    const text = findLabel(key, industry, language, languages) ?? (key.startsWith('menu.') ? MENU_FEATURES[key.slice(5) as MenuFeature]?.name : undefined) ?? key;
    return text.replace(/\{(\w+)\}/g, (whole, name: string) => {
        if (name in values) return String(values[name]);
        const lower = name[0].toLowerCase() + name.slice(1);
        const word = findLabel(`${WORD}${lower}` as LabelKey, industry, language, languages);
        if (word === undefined) return whole;
        return lower === name ? word : word[0].toUpperCase() + word.slice(1);
    });
}

const SAVED = 'scm.language';
function savedLanguage(): string {
    try { const saved = localStorage.getItem(SAVED); return saved && saved in LANGUAGES ? saved : 'en'; } catch { return 'en'; }
}

@Injectable({ providedIn: 'root' })
export class Labels {
    private readonly tenants = inject(TenantService);
    /** Chosen by each person on their own computer. */
    readonly language = signal(savedLanguage());
    readonly industry = computed(() => {
        const tenant = this.tenants.tenant();
        return !tenant || tenant.isSuperAdmin ? null : (industryLayout(tenant.enabledFeatureCodes)?.id ?? null);
    });

    constructor() {
        effect(() => { document.documentElement.lang = this.language(); });
    }

    use(language: string): void {
        if (!(language in LANGUAGES)) return;
        this.language.set(language);
        try { localStorage.setItem(SAVED, language); } catch { /* It lasts until the page is closed. */ }
    }

    get(key: LabelKey, values?: LabelValues): string { return labelText(key, this.industry(), values, this.language()); }

    /** The English words, whatever the reader's language: the PDFs made here have no Urdu letters. */
    english(key: LabelKey, values?: LabelValues): string { return labelText(key, this.industry(), values); }

    /** A code the server sends, in the reader's words: word('payWay', 'CASH'). One with no label is shown as it came. */
    word(kind: string, code: string | null | undefined): string {
        const key = `${kind}.${code}` as LabelKey, text = code ? this.get(key) : '';
        return text === key ? code! : text;
    }

    /** The choices of a dropdown, with the one that means no choice first when it has a label. */
    options(kind: string, codes: readonly string[], none?: LabelKey): { label: string; value: string }[] {
        return [...(none ? [{ label: this.get(none), value: '' }] : []), ...codes.map(value => ({ label: this.word(kind, value), value }))];
    }
}

/** {{ 'receive.title' | label }}, or with values {{ 'receive.ordered' | label: { n: 40 } }}. Not pure: the business and language are known only later. */
@Pipe({ name: 'label', standalone: true, pure: false })
export class LabelPipe implements PipeTransform {
    private readonly labels = inject(Labels);
    transform(key: LabelKey, values?: LabelValues): string { return this.labels.get(key, values); }
}
