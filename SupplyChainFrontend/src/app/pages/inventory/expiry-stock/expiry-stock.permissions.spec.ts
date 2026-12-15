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

    it('links the goods receipt only to holders of a goods receipt permission', () => {
        expect(view('GOODS_RECEIVE').canOpenGrn).toBeTrue();
        expect(view('GRN_QC_CONFIRM').canOpenGrn).toBeTrue();
        expect(view('INVENTORY_VIEW').canOpenGrn).toBeFalse();
    });
});
