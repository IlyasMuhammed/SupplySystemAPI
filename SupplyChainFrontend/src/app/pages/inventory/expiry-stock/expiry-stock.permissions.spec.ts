import { ExpiryStockComponent } from './expiry-stock.component';

// The page's buttons follow the permissions of the pages they open (stock adjustments, goods receipts).
describe('ExpiryStockComponent buttons', () => {
    const view = (...held: string[]) => {
        const component = Object.create(ExpiryStockComponent.prototype) as ExpiryStockComponent;
        Object.assign(component, {
            authService: {
                hasPermission: (p: string) => held.includes(p),
                hasAnyPermission: (...ps: string[]) => ps.some(p => held.includes(p))
            }
        });
        return component;
    };

    it('offers the write-off only to holders of STOCK_ADJUST', () => {
        expect(view('STOCK_ADJUST').canWriteOff).toBeTrue();
        expect(view('INVENTORY_VIEW').canWriteOff).toBeFalse();
    });

    it('says how long is left in words, to the day', () => {
        const page = view();
        Object.assign(page, { labels: { get: (key: string, values?: { n: number }) => values ? `${key} ${values.n}` : key } });
        expect([-5, -1, 0, 1, 40].map(d => page.left(d))).toEqual(['expiry.ago 5', 'expiry.agoOne', 'expiry.today', 'expiry.oneDay', 'expiry.days 40']);
    });

    it('finds a batch by medicine, salt or batch number', () => {
        const page = view();
        const row = (productName: string, genericName: string, batchNumber: string) => ({ productName, genericName, batchNumber });
        Object.assign(page, { report: { rows: [row('Flagyl', 'Metronidazole', 'FL1'), row('Risek', 'Omeprazole', 'RS2')] } });
        const found = (text: string) => { page.text = text; return page.shown.map(r => r.productName); };
        expect(found('')).toEqual(['Flagyl', 'Risek']);
        expect(found('omep')).toEqual(['Risek']);
        expect(found('fl1')).toEqual(['Flagyl']);
    });

    it('links the goods receipt only to holders of a goods receipt permission', () => {
        expect(view('GOODS_RECEIVE').canOpenGrn).toBeTrue();
        expect(view('GRN_QC_CONFIRM').canOpenGrn).toBeTrue();
        expect(view('INVENTORY_VIEW').canOpenGrn).toBeFalse();
    });
});
