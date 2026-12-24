import { EN, EN_BY_INDUSTRY } from './labels.en';
import { MENU_FEATURES } from '../industry/menu-features';
import { LANGUAGES, Language, findLabel, labelText } from './labels';
import { UR, UR_BY_INDUSTRY } from './labels.ur';

describe('Labels', () => {
  it('uses the business\'s own words in one shared sentence', () => {
    expect(labelText('receive.add', 'pharmacy')).toBe('Add a medicine');
    expect(labelText('receive.add', null)).toBe('Add an item');
    expect(labelText('receive.item', 'pharmacy')).toBe('Medicine');
    expect(labelText('receive.orderWaiting', 'pharmacy', { n: 40 })).toBe('40 packs waiting');
  });

  it('needs only its own words for another industry, and only its own list for another language', () => {
    const ur: Language = { name: 'Urdu', dir: 'rtl', all: { 'receive.free': 'مفت' }, byIndustry: { pharmacy: { 'word.item': 'دوا' } } };
    const languages = { ...LANGUAGES, ur, en: { ...LANGUAGES['en'], byIndustry: { ...EN_BY_INDUSTRY, retail: { 'word.anItem': 'a product' } } } };
    expect(labelText('receive.add', 'retail', {}, 'en', languages)).toBe('Add a product');
    expect(labelText('receive.quantity', 'retail', {}, 'en', languages)).toBe('Quantity');
    expect(labelText('receive.free', 'pharmacy', {}, 'ur', languages)).toBe('مفت');
    expect(labelText('receive.item', 'pharmacy', {}, 'ur', languages)).toBe('دوا');
    // Not translated yet: English, the pharmacy's way.
    expect(labelText('receive.quantity', 'pharmacy', {}, 'ur', languages)).toBe('Packs');
  });

  it('has every label and menu name in Urdu, with the same blanks to fill', () => {
    const blanks = (s: string) => (s.match(/\{\w+\}/g) ?? []).filter((b) => !/^\{(an)?item|^\{units?\}|^\{items?\}/i.test(b)).sort();
    const en = EN as Record<string, string>, ur = UR as Record<string, string>;
    expect([...Object.keys(en), ...Object.keys(MENU_FEATURES).map((k) => `menu.${k}`)].filter((k) => !ur[k])).toEqual([]);
    expect(Object.keys(en).filter((k) => blanks(en[k]).join() !== blanks(ur[k]).join())).toEqual([]);
    for (const [k, text] of Object.entries(UR_BY_INDUSTRY['pharmacy'])) if (en[k]) expect(blanks(text!)).withContext(k).toEqual(blanks(en[k]));
    expect(labelText('receive.orderWaiting', 'pharmacy', { n: 40 }, 'ur')).toBe('40 پیک آنا باقی');
    expect(labelText('menu.newItem', 'pharmacy', {}, 'ur')).toBe('نئی دوا');
  });

  it('has no industry label for a key that does not exist, and leaves no blank to fill that nobody fills', () => {
    const known = new Set(Object.keys(EN));
    for (const list of Object.values(EN_BY_INDUSTRY)) expect(Object.keys(list).filter((k) => !known.has(k) && !/^(menu|group)\./.test(k))).toEqual([]);
    expect(findLabel('menu.paySupplier', 'pharmacy')).toBeUndefined();
  });
});
