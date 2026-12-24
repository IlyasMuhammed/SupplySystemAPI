import { Injectable, Pipe, PipeTransform, computed, inject, signal } from '@angular/core';
import { TenantService } from '../../pages/service/tenant.service';
import { industryLayout } from '../industry/industry-layouts';
import { MENU_FEATURES, MenuFeature } from '../industry/menu-features';
import { EN, EN_BY_INDUSTRY, LabelKey, LabelSet } from './labels.en';

/**
 * What the screens say. One list per language, and in it one short list per industry with only the words it says differently.
 *
 * Another industry (retail): add its words to EN_BY_INDUSTRY. Another language (Urdu): add labels.ur.ts and name it here. A label
 * missing from either is shown in the next best one: the language's industry word, the language's own, then English the same way.
 */
export interface Language { name: string; dir: 'ltr' | 'rtl'; all: LabelSet; byIndustry: Record<string, LabelSet>; }

export const LANGUAGES: Record<string, Language> = {
    en: { name: 'English', dir: 'ltr', all: EN, byIndustry: EN_BY_INDUSTRY }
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

@Injectable({ providedIn: 'root' })
export class Labels {
    private readonly tenants = inject(TenantService);
    readonly language = signal('en');
    readonly industry = computed(() => {
        const tenant = this.tenants.tenant();
        return !tenant || tenant.isSuperAdmin ? null : (industryLayout(tenant.enabledFeatureCodes)?.id ?? null);
    });

    get(key: LabelKey, values?: LabelValues): string { return labelText(key, this.industry(), values, this.language()); }
}

/** {{ 'receive.title' | label }}, or with values {{ 'receive.ordered' | label: { n: 40 } }}. Not pure: the business and language are known only later. */
@Pipe({ name: 'label', standalone: true, pure: false })
export class LabelPipe implements PipeTransform {
    private readonly labels = inject(Labels);
    transform(key: LabelKey, values?: LabelValues): string { return this.labels.get(key, values); }
}
