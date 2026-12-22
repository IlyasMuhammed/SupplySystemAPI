import { PosSellComponent } from './pos-sell.component';

/** Swapping a loose cart line for another brand, on the component's own method with its collaborators stubbed. */
describe('PosSellComponent alternatives', () => {
    const line = { localLineId: 'l1', variantUuid: 'v-a', quantity: 5, unitsPerPack: 24 as number | null, unitLabel: 'tablet' as string | null };
    const make = (l: typeof line) => {
        const calls: unknown[][] = [], removed: string[] = [], toasts: string[] = [];
        const self = {
            alternativesFor: Object.assign(() => ({ lineId: 'l1' }), { set: () => undefined }),
            cart: { lines: () => [l], add: (...a: unknown[]) => { calls.push(a); return {}; }, remove: (id: string) => removed.push(id), refusal: () => null },
            toast: (_: string, __: string, detail: string) => toasts.push(detail)
        };
        const pick = (item: object) => (PosSellComponent.prototype.pickAlternative as (i: object) => void).call(self, item);
        return { calls, removed, toasts, pick };
    };
    const brand = { variantUuid: 'v-b', name: 'Calpol', looseUnitsPerPack: 20, looseUnitLabel: 'tablet', loosePrice: 4 };

    it('swaps five tablets for five tablets, not five packs', () => {
        const t = make(line);
        t.pick(brand);
        expect(t.calls).toEqual([[brand, 5, null, true]]);
        expect(t.removed).toEqual(['l1']);
    });

    it('keeps the line and says why when the other brand is not sold by the tablet', () => {
        for (const other of [{ ...brand, looseUnitsPerPack: null }, { ...brand, looseUnitLabel: 'strip' }]) {
            const t = make(line);
            t.pick(other);
            expect([t.calls.length, t.removed.length]).toEqual([0, 0]);
            expect(t.toasts[0]).toContain('by the tablet');
        }
    });

    it('swaps packs for packs as before', () => {
        const t = make({ ...line, unitsPerPack: null, unitLabel: null, quantity: 2 });
        t.pick(brand);
        expect(t.calls).toEqual([[brand, 2, null, false]]);
    });
});
