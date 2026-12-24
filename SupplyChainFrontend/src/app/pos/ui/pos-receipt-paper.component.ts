import { DatePipe } from '@angular/common';
import { Component, input } from '@angular/core';
import { LocalOrder } from '../core/pos.models';
import { PosLabelPipe, PosMoneyPipe, PosQtyPipe } from './pos-money.pipe';

/** The receipt as printed: shown on the receipt page, and kept ready to print (off screen) on the counter screen. */
@Component({
    selector: 'pos-receipt-paper',
    standalone: true,
    imports: [DatePipe, PosMoneyPipe, PosQtyPipe, PosLabelPipe],
    styles: [
        `
            .paper { width: min(380px, 100%); margin: 0 auto; background: var(--sms-surface); border: 1px solid var(--sms-border); border-radius: var(--sms-radius); padding: 1.1rem; font-family: ui-monospace, SFMono-Regular, Consolas, monospace; font-size: 13px; }
            .c { text-align: center; }
            .ln { display: flex; justify-content: space-between; gap: .5rem; }
            hr { border: 0; border-top: 1px dashed var(--sms-border); margin: .5rem 0; }
            .b { font-weight: 700; font-size: 15px; }
            .pre { white-space: pre-line; }
        `
    ],
    template: `
        @if (order(); as o) {
            <div class="paper pos-receipt-paper" data-testid="receipt-paper">
                <div class="c b">{{ o.receipt.storeName }}</div>
                @if (o.receipt.header) { <div class="c pre">{{ o.receipt.header }}</div> }
                <hr />
                <div class="ln"><span>No.</span><span data-testid="receipt-number">{{ o.orderNumber || o.payload.offlineNumber }}</span></div>
                <div class="ln"><span>Date</span><span>{{ o.createdAtLocal | date: 'dd MMM yyyy HH:mm' }}</span></div>
                <div class="ln"><span>Till</span><span>{{ o.receipt.terminalName }}</span></div>
                <div class="ln"><span>Cashier</span><span>{{ o.receipt.cashierName }}</span></div>
                <div class="ln"><span>Customer</span><span>{{ o.receipt.customerName }}</span></div>
                <hr />
                @for (l of o.receipt.lines; track $index) {
                    <div>{{ l.name }}</div>
                    <div class="ln"><span>&nbsp;&nbsp;{{ l.quantity | posQty }}@if (l.unit) { {{ l.unit }}{{ l.quantity === 1 ? '' : 's' }} } × {{ l.unitPrice | posMoney }}@if (l.discountAmount > 0) { (−{{ l.discountAmount | posMoney }}) }</span><span>{{ l.lineTotal | posMoney }}</span></div>
                }
                <hr />
                <div class="ln"><span>Subtotal</span><span>{{ o.receipt.subtotal | posMoney }}</span></div>
                @if (o.receipt.discountAmount > 0) { <div class="ln"><span>Discount</span><span>−{{ o.receipt.discountAmount | posMoney }}</span></div> }
                <div class="ln"><span>Tax {{ o.receipt.taxPercent }}%{{ o.receipt.taxInclusive ? ' incl.' : '' }}</span><span>{{ o.receipt.taxTotal | posMoney }}</span></div>
                <div class="ln b"><span>TOTAL</span><span data-testid="receipt-total">{{ o.receipt.grandTotal | posMoney: o.receipt.currencyCode }}</span></div>
                <hr />
                @for (p of o.receipt.payments; track $index) {
                    <div class="ln"><span>{{ p.method | posLabel }}@if (p.reference) { ({{ p.reference }}) }</span><span>{{ p.amount | posMoney }}</span></div>
                }
                @if (o.receipt.changeTotal > 0) { <div class="ln b"><span>Change</span><span>{{ o.receipt.changeTotal | posMoney }}</span></div> }
                @if (o.receipt.creditAmount > 0) { <div class="ln"><span>On account</span><span>{{ o.receipt.creditAmount | posMoney }}</span></div> }
                @if (o.receipt.footer) { <hr /><div class="c pre">{{ o.receipt.footer }}</div> }
                @if (!o.orderNumber) { <hr /><div class="c">Offline receipt — final number assigned on sync</div> }
            </div>
        }
    `
})
export class PosReceiptPaperComponent {
    readonly order = input.required<LocalOrder>();
}
