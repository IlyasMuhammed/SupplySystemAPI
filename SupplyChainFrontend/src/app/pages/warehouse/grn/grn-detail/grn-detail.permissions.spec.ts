import { GrnDetailComponent } from './grn-detail.component';

// The buttons follow the server's gates on api/grns/{id}/approve|reject|qc-confirm|qc-reject.
describe('GrnDetailComponent decision buttons', () => {
    const view = (status: string, ...held: string[]) => {
        const component = Object.create(GrnDetailComponent.prototype) as GrnDetailComponent;
        Object.assign(component, { grn: { status }, authService: { hasPermission: (p: string) => held.includes(p) } });
        return component;
    };

    it('offers approve and reject only to holders of GRN_APPROVE', () => {
        expect(view('PENDING_APPROVAL', 'GRN_APPROVE').canApprove).toBeTrue();
        expect(view('PENDING_APPROVAL', 'GRN_APPROVE').canReject).toBeTrue();
        expect(view('PENDING_APPROVAL', 'GOODS_RECEIVE', 'GRN_QC_CONFIRM').canApprove).toBeFalse();
        expect(view('PENDING_APPROVAL', 'GOODS_RECEIVE').canReject).toBeFalse();
    });

    it('offers QC confirm and reject only to holders of GRN_QC_CONFIRM', () => {
        expect(view('PENDING_QC', 'GRN_QC_CONFIRM').canQcConfirm).toBeTrue();
        expect(view('PENDING_QC', 'GRN_QC_CONFIRM').canQcReject).toBeTrue();
        expect(view('PENDING_QC', 'GRN_APPROVE').canQcConfirm).toBeFalse();
        expect(view('PENDING_QC', 'GRN_APPROVE').canQcReject).toBeFalse();
    });
});
