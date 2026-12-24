import { Injectable, inject } from '@angular/core';
import { PosApi } from './pos-api.service';
import { PosConnectivity } from './pos-connectivity.service';
import { errorMessage, isNetworkError } from './pos-http.service';
import { CreditDecision, basicCreditCheck, offlineCreditCheck, onlineCreditCheck } from './pos-payment-rules';
import { PosState } from './pos-state.service';
import { SyncCustomer } from './pos.models';

/** ON_ACCOUNT: basic rules, then the live credit check online, else the synced balance with the store's tolerance. */
@Injectable({ providedIn: 'root' })
export class PosCredit {
    private readonly api = inject(PosApi);
    private readonly conn = inject(PosConnectivity);
    private readonly state = inject(PosState);

    /** `offline` is true when the answer rests on the balance kept on this till. */
    async check(customer: SyncCustomer | null, amount: number): Promise<CreditDecision & { offline?: boolean }> {
        const basic = basicCreditCheck(customer, this.state.features().creditSales);
        if (!basic.ok || !customer) return basic;
        if (this.conn.online()) {
            try {
                return { ...onlineCreditCheck(await this.api.customerCredit(customer.uuid), amount), offline: false };
            } catch (e) {
                if (!isNetworkError(e)) return { ok: false, message: errorMessage(e, 'The credit check failed.') };
            }
        }
        return { ...offlineCreditCheck(customer, amount, this.state.store()?.offlineCreditTolerancePct ?? 0), offline: true };
    }
}
