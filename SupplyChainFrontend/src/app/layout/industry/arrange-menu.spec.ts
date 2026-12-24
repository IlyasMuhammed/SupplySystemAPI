import { signal } from '@angular/core';
import { AppMenu, NavItem } from '../component/app.menu';
import { arrangeMenu, displayName } from './arrange-menu';
import { INDUSTRY_LAYOUTS, IndustryLayout, PHARMACY_LAYOUT, SHOP_GROUPS, TOP_LINKS, industryLayout } from './industry-layouts';
import { MENU_FEATURES, MenuFeatureDef, linkKey } from './menu-features';

const linkOf = (i: NavItem): string => (Array.isArray(i.routerLink) ? i.routerLink[0] : (i.routerLink ?? i.url)) as string;
const leaves = (items: NavItem[]): NavItem[] => items.flatMap((i) => (i.items ? leaves(i.items) : [i]));
const keys = (items: NavItem[]) => leaves(items).map((l) => linkKey(linkOf(l), l.queryParams)).sort();
const orgMenu = AppMenu.FULL_MENU.filter((i) => !i.superAdminOnly);
const RETURNS = linkKey('/portal/pages/pos/orders', { type: 'RETURN' });

const group = (menu: NavItem[], label: string) => menu.find((g) => g.label === label)!;
const daily = (g: NavItem) => g.items!.filter((i) => !i['moreToggle']).map((i) => i.label);
const more = (g: NavItem) => g.items!.find((i) => i['moreToggle'])?.items ?? [];

describe('Industry menu', () => {
    it('keeps every link of the full menu, exactly once', () => {
        const arranged = keys(arrangeMenu(orgMenu, PHARMACY_LAYOUT)).filter((k) => k !== RETURNS);
        expect(arranged).toEqual(keys(orgMenu));
    });

    it('names only links the full menu has', () => {
        const known = new Set(keys(orgMenu));
        const missing = Object.entries(MENU_FEATURES as Record<string, MenuFeatureDef>).filter(([, d]) => !d.shortcutOf && !known.has(linkKey(d.link, d.query))).map(([id]) => id);
        expect(missing).toEqual([]);
    });

    it('places every named feature exactly once', () => {
        const placed = [...TOP_LINKS, ...SHOP_GROUPS.flatMap((g) => [...g.daily, ...g.more])];
        expect([...placed].sort()).toEqual((Object.keys(MENU_FEATURES) as typeof placed).sort());
    });

    it('shows a pharmacy its own names, the everyday links first', () => {
        const menu = arrangeMenu(orgMenu, PHARMACY_LAYOUT);
        expect(menu.slice(0, 2).map((i) => i.label)).toEqual(['Open POS', 'Dashboard']);
        expect(menu[0]).toEqual(jasmine.objectContaining({ url: '/pos', target: '_blank', topLink: true }));
        expect(menu.filter((i) => i.items).map((i) => i.label)).toEqual(['Sales', 'Medicines', 'Buying', 'Money', 'Reports', 'Staff', 'Settings']);
        expect(daily(group(menu, 'Sales'))).toEqual(['Bills', 'Returns', 'Shifts', 'Customers']);
        expect(daily(group(menu, 'Medicines'))).toEqual(['All Medicines', 'New Medicine', 'Stock & Price Entry', 'Expiry', 'Low Stock']);
        expect(daily(group(menu, 'Buying'))).toContain('Receive Stock');
    });

    it('lets another industry use the same menu with other names', () => {
        const retail: IndustryLayout = { id: 'retail', module: 'MODULE_X', groupNames: { items: 'Items' }, names: { counterBills: 'Bills' }, words: { item: 'item', items: 'items' } };
        const menu = arrangeMenu(orgMenu, retail);
        expect(daily(group(menu, 'Items'))).toEqual(['All Items', 'New Item', 'Stock & Price Entry', 'Expiry', 'Low Stock']);
        expect(displayName(retail, 'newGoodsReceipt')).toBe('New Goods Receipt');
        expect(industryLayout(['MODULE_X'], [retail])).toBe(retail);
        expect(keys(menu)).toEqual(keys(arrangeMenu(orgMenu, PHARMACY_LAYOUT)));
    });

    it('keeps an unnamed group together under the More of the group that owns it', () => {
        const menu = arrangeMenu(orgMenu, PHARMACY_LAYOUT);
        expect(more(group(menu, 'Money')).map((i) => i.label)).toContain('General Ledger');
        expect(more(group(menu, 'Staff')).map((i) => i.label)).toContain('Attendance');
    });

    it('puts a new link nobody named, and a Coming Soon entry without one, somewhere', () => {
        const extra: NavItem[] = [
            { label: 'Sales', items: [{ label: 'Soon', disabled: true, comingSoon: true }] },
            { label: 'Elsewhere', items: [{ label: 'Brand new', routerLink: ['/portal/pages/brand-new'] }] }
        ];
        const menu = arrangeMenu([...orgMenu, ...extra], PHARMACY_LAYOUT);
        expect(leaves(more(group(menu, 'Sales'))).map((i) => i.label)).toContain('Soon');
        expect(leaves(more(group(menu, 'Settings'))).map((i) => i.label)).toContain('Brand new');
    });

    it('lists links directly when nothing everyday is visible, and drops empty groups', () => {
        const only: NavItem[] = [{ label: 'x', items: [{ label: 'Categories', routerLink: ['/portal/pages/inventory/categories'] }] }];
        expect(arrangeMenu(only, PHARMACY_LAYOUT)).toEqual([jasmine.objectContaining({ label: 'Medicines', items: [jasmine.objectContaining({ label: 'Categories' })] })]);
    });

    it('counts what More holds', () => {
        const toggle = group(arrangeMenu(orgMenu, PHARMACY_LAYOUT), 'Money').items!.find((i) => i['moreToggle'])!;
        expect(toggle.label).toBe(`More (${leaves(toggle.items!).length})`);
    });
});

describe('AppMenu for an industry', () => {
    const build = (features: string[], permissions: string[], isSuperAdmin = false) => {
        const tenant = { orgCode: 'O', orgName: 'Org', enabledFeatureCodes: features, isSuperAdmin, roleName: '', permissions };
        const tenants = { tenant: signal(tenant), hasFeature: (c: string) => features.includes(c), isSuperAdmin: () => isSuperAdmin };
        return new AppMenu({ hasAnyPermission: (...c: string[]) => c.some((x) => permissions.includes(x)) } as any, tenants as any).model();
    };
    const FEATURES = ['MODULE_POS', 'MODULE_INVENTORY', 'MODULE_CUSTOMERS'];

    it('is used only where the industry module is on', () => {
        expect(INDUSTRY_LAYOUTS.map((l) => l.module)).toEqual(['MODULE_PHARMACY']);
        const perms = ['POS_ORDER_VIEW', 'POS_ORDER_CREATE'];
        expect(build(FEATURES, perms).map((i) => i.label)).toContain('Point of Sale');
        expect(build([...FEATURES, 'MODULE_PHARMACY'], perms).map((i) => i.label)).toEqual(['Open POS', 'Dashboard', 'Sales']);
    });

    it('still hides what the user may not open', () => {
        const labels = leaves(build([...FEATURES, 'MODULE_PHARMACY'], ['POS_SHIFT_VIEW'])).map((i) => i.label);
        expect(labels).toEqual(['Dashboard', 'Shifts']);
    });

    it('leaves the platform administrator’s menu alone', () => {
        expect(build(['MODULE_PHARMACY'], [], true).map((i) => i.label)).toEqual(['Organization', 'Master data', 'Features']);
    });
});
