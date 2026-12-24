import type { NavItem } from '../component/app.menu';
import { MENU_FEATURES, MenuFeature, MenuFeatureDef, linkKey } from './menu-features';
import { findLabel, labelText } from '../labels/labels';
import { IndustryLayout, SHOP_GROUPS, ShopGroupId, TOP_LINKS } from './industry-layouts';

const PAGES = '/portal/pages/';

function linkOf(item: NavItem): string | null {
    const link = Array.isArray(item.routerLink) ? item.routerLink[0] : (item.routerLink ?? item.url);
    return typeof link === 'string' && link ? link : null;
}

function leavesOf(item: NavItem): NavItem[] {
    return item.items ? item.items.flatMap(leavesOf) : [item];
}

/** The full menu is shared by every render: what this file marks, it marks on its own copy. */
function copy(item: NavItem): NavItem {
    return { ...item, ...(item.items ? { items: item.items.map(copy) } : {}) };
}

/** What a feature is called in this business. */
export function displayName(industry: string | null, feature: MenuFeature, language = 'en'): string {
    return findLabel(`menu.${feature}`, industry, language) ?? MENU_FEATURES[feature].name;
}

/**
 * Lays an already filtered menu (only what this user may open) out the industry's way: the links above the groups, then per
 * group the everyday links and the rest under "More (n)". Every link given comes back exactly once: one no layout names stays
 * with the entries it was grouped with, under the More of the group that owns its path.
 */
export function arrangeMenu(menu: NavItem[], layout: IndustryLayout, language = 'en'): NavItem[] {
    const defs = MENU_FEATURES as Record<string, MenuFeatureDef>;
    const byKey = new Map<string, MenuFeature>();
    for (const [id, def] of Object.entries(defs)) if (!def.shortcutOf) byKey.set(linkKey(def.link, def.query), id as MenuFeature);
    const featureOf = (item: NavItem): MenuFeature | undefined => {
        const link = linkOf(item);
        return link ? byKey.get(linkKey(link, item.queryParams)) : undefined;
    };

    const placed = new Map<MenuFeature, NavItem>();
    const others = new Map<ShopGroupId, NavItem[]>(SHOP_GROUPS.map((g) => [g.id, []]));
    const ownerOf = (item: NavItem, top: string | undefined): ShopGroupId => {
        const link = leavesOf(item).map(linkOf).find((l) => !!l);
        const area = link?.startsWith(PAGES) ? link.slice(PAGES.length).split('/')[0] : null;
        // A "Coming Soon" entry has no link: it goes where its old group's name says.
        return (area ? SHOP_GROUPS.find((g) => g.owns.includes(area)) : SHOP_GROUPS.find((g) => g.name === top))?.id ?? 'settings';
    };
    const place = (item: NavItem, top: string | undefined): void => {
        const feature = item.items ? undefined : featureOf(item);
        if (feature && !placed.has(feature)) placed.set(feature, item);
        else if (item.items && leavesOf(item).some((l) => featureOf(l))) item.items.forEach((child) => place(child, top));
        else others.get(ownerOf(item, top))!.push({ ...copy(item), icon: item.icon ?? 'pi pi-fw pi-folder' });
    };
    for (const group of menu) if (!group.separator) place(group, group.label);

    const link = (feature: MenuFeature): NavItem[] => {
        const def = defs[feature];
        const item = placed.get((def.shortcutOf as MenuFeature) ?? feature);
        if (!item) return [];
        return [{ ...item, id: feature, label: displayName(layout.id, feature, language), ...(def.shortcutOf ? { queryParams: def.query, icon: def.icon ?? item.icon } : {}) }];
    };

    const result: NavItem[] = TOP_LINKS.flatMap(link).map((item) => ({ ...item, topLink: true, styleClass: item.id === 'openPos' ? 'menu-open-pos' : 'menu-top-link' }));
    for (const group of SHOP_GROUPS) {
        const daily = group.daily.flatMap(link);
        const more = [...group.more.flatMap(link), ...others.get(group.id)!];
        if (!daily.length && !more.length) continue;
        // Someone whose job is only the "More" part sees it straight away.
        const items: NavItem[] = !daily.length ? more
            : !more.length ? daily
            : [...daily, { label: labelText('common.more', layout.id, { n: more.flatMap(leavesOf).length }, language), icon: 'pi pi-fw pi-ellipsis-h', moreToggle: true, badgeClass: 'menu-more', items: more }];
        result.push({ id: group.id, label: findLabel(`group.${group.id}`, layout.id, language) ?? group.name, items });
    }

    // "New Purchase Order" and "Purchase Orders" may sit in different lists: every link knows the others, so only the closest one lights up.
    const peers = result.flatMap(leavesOf);
    for (const leaf of peers) Object.defineProperty(leaf, 'peers', { value: peers, enumerable: false });
    return result;
}
