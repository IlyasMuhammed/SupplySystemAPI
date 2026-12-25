import { Component, OnInit, inject, computed } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterModule, Router, ActivatedRoute } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { DropdownModule } from 'primeng/dropdown';
import { InputNumberModule } from 'primeng/inputnumber';
import { CalendarModule } from 'primeng/calendar';
import { ToastModule } from 'primeng/toast';
import { MessageService } from 'primeng/api';
import {
  FinanceService, CreateSupplierPaymentRequest, OutstandingInvoiceModel
} from '../../../../services/finance.service';
import { SupplierService, SupplierListItemModel } from '../../../../services/supplier.service';
import { AttachmentListComponent } from '../../../../shared/attachment-list/attachment-list.component';
import { daysUntil, toDateOnly } from '../../../../shared/date-only';
import { FLOW } from '../../../../shared/flow';
import { LabelPipe, Labels } from '../../../../layout/labels/labels';

export interface PaymentLineInput {
  invoiceUuid: string;
  invoiceNumber: string;
  outstandingAmount: number;
  allocatedAmount: number;
  notes?: string;
}

@Component({
  selector: 'app-supplier-payment-create',
  standalone: true,
  imports: [
    CommonModule, RouterModule, FormsModule,
    ButtonModule, InputTextModule, DropdownModule,
    InputNumberModule, CalendarModule, ToastModule,
    AttachmentListComponent,
    LabelPipe, ...FLOW
  ],
  templateUrl: './supplier-payment-create.component.html',
  styleUrls: ['./supplier-payment-create.component.scss'],
  providers: [MessageService]
})
export class SupplierPaymentCreateComponent implements OnInit {
  private readonly labels = inject(Labels);
  // Supplier selection
  supplierLocked = false;
  selectedSupplierId = '';
  selectedSupplierName = '';
  supplierOptions: { label: string; value: string }[] = [];
  loadingSuppliers = false;
  supplierTouched = false;

  // Outstanding invoices for the chosen supplier: the server lists approved invoices with something still owed.
  outstandingInvoices: OutstandingInvoiceModel[] = [];
  isLoadingInvoices = false;

  // Allocation lines
  lineInputs: PaymentLineInput[] = [];

  // Header fields
  paymentDateVal: Date | null = new Date();
  paymentMethod = 'BANK_TRANSFER';
  bankAccount = '';
  chequeNo = '';
  chequeDateVal: Date | null = null;
  notes = '';
  paymentType: 'STANDARD' | 'ADVANCE_PAYMENT' = 'STANDARD';
  manualTotalAmount: number | null = null;

  isSaving = false;

  // Client-generated id so payment-evidence attachments uploaded before save can be linked
  // to this payment via the same DocumentId — becomes the payment's own UUID on save.
  readonly paymentUuid = crypto.randomUUID();

  private readonly ways = computed(() => this.labels.options('payWay', ['BANK_TRANSFER', 'ONLINE_WIRE', 'CHEQUE', 'CASH']));
  get paymentMethodOptions() { return this.ways(); }

  private readonly reasons = computed(() => this.labels.options('payFor', ['STANDARD', 'ADVANCE_PAYMENT']));
  get paymentTypeOptions() { return this.reasons(); }

  get showBankField():   boolean { return this.paymentMethod === 'BANK_TRANSFER' || this.paymentMethod === 'ONLINE_WIRE'; }
  get showChequeFields(): boolean { return this.paymentMethod === 'CHEQUE'; }

  get totalAmount(): number {
    if (this.lineInputs.length > 0) {
      const sum = this.lineInputs.reduce((s, l) => s + (l.allocatedAmount || 0), 0);
      return Math.round(sum * 100) / 100;
    }
    return this.manualTotalAmount ?? 0;
  }

  constructor(
    private financeService: FinanceService,
    private supplierService: SupplierService,
    private messageService: MessageService,
    private router: Router,
    private route: ActivatedRoute
  ) {}

  ngOnInit() {
    const supplierId  = this.route.snapshot.queryParamMap.get('supplierId');
    const invoiceUuid = this.route.snapshot.queryParamMap.get('invoiceUuid');

    if (supplierId) {
      this.supplierLocked = true;
      this.selectedSupplierId = supplierId;
      this.supplierService.getSupplierById(supplierId).subscribe({
        next: (res) => { this.selectedSupplierName = res.success ? res.result.supplierName : ''; },
        error: () => { this.selectedSupplierName = ''; }
      });
      this.loadOutstandingInvoices(supplierId, invoiceUuid ?? undefined);
    } else {
      this.loadSuppliers();
    }
  }

  // ── Supplier picker (only used when not locked via query params) ──────────

  private loadSuppliers() {
    this.loadingSuppliers = true;
    this.supplierService.getSuppliers({ status: 'ACTIVE', pageSize: 500 }).subscribe({
      next: (res) => {
        this.loadingSuppliers = false;
        const data = res.success ? res.result.data : [];
        this.supplierOptions = data.map((s: SupplierListItemModel) => ({ label: s.supplierName, value: s.uuid }));
      },
      error: () => { this.loadingSuppliers = false; this.supplierOptions = []; }
    });
  }

  onSupplierChange(event: any) {
    const uuid = event.value as string;
    const s = this.supplierOptions.find(o => o.value === uuid);
    if (!s) { this.onSupplierClear(); return; }
    this.selectedSupplierId = uuid;
    this.selectedSupplierName = s.label;
    this.lineInputs = [];
    this.loadOutstandingInvoices(uuid);
  }

  onSupplierClear() {
    this.selectedSupplierId = '';
    this.selectedSupplierName = '';
    this.outstandingInvoices = [];
    this.lineInputs = [];
  }

  // ── Outstanding invoices ────────────────────────────────────────────────

  loadOutstandingInvoices(supplierId: string, preselectInvoiceUuid?: string) {
    this.isLoadingInvoices = true;
    this.financeService.getOutstandingInvoices(supplierId).subscribe({
      next: (res) => {
        this.isLoadingInvoices = false;
        this.outstandingInvoices = res.success ? (res.result ?? []) : [];
        if (preselectInvoiceUuid) {
          const match = this.outstandingInvoices.find(i => i.invoiceUuid === preselectInvoiceUuid);
          if (match) this.addLine(match.invoiceUuid);
          else this.messageService.add({
            severity: 'warn', summary: this.labels.get('payOut.notPayable'),
            detail: this.labels.get('payOut.notPayableText')
          });
        }
      },
      error: () => {
        this.isLoadingInvoices = false;
        this.outstandingInvoices = [];
        this.messageService.add({ severity: 'error', summary: this.labels.get('list.error'), detail: this.labels.get('payOut.billsFailed') });
      }
    });
  }

  // ── Lines ────────────────────────────────────────────────────────────────

  addLine(invoiceUuid: string) {
    const inv = this.outstandingInvoices.find(i => i.invoiceUuid === invoiceUuid);
    if (!inv) return;
    this.setAmount(inv, inv.outstandingAmount);
  }

  /** What is being paid on a bill now; null when it is left out. */
  amountOf(inv: OutstandingInvoiceModel): number | null {
    return this.lineInputs.find(l => l.invoiceUuid === inv.invoiceUuid)?.allocatedAmount ?? null;
  }

  /** Typing an amount puts the bill on the payment; emptying it takes the bill off. */
  setAmount(inv: OutstandingInvoiceModel, amount: number | null) {
    const i = this.lineInputs.findIndex(l => l.invoiceUuid === inv.invoiceUuid);
    if (!amount) { if (i >= 0) this.removeLine(i); return; }
    if (i >= 0) this.lineInputs[i].allocatedAmount = amount;
    else this.lineInputs.push({ invoiceUuid: inv.invoiceUuid, invoiceNumber: inv.invoiceNumber, outstandingAmount: inv.outstandingAmount, allocatedAmount: amount });
  }

  lateDays(inv: OutstandingInvoiceModel): number { return inv.dueDate ? Math.max(0, -daysUntil(inv.dueDate)) : 0; }

  removeLine(index: number) {
    this.lineInputs.splice(index, 1);
  }

  // ── Submit ───────────────────────────────────────────────────────────────

  save() {
    if (!this.selectedSupplierId) {
      this.messageService.add({ severity: 'warn', summary: this.labels.get('list.checkIt'), detail: this.labels.get('payOut.needSupplier') }); return;
    }
    if (!this.paymentDateVal) {
      this.messageService.add({ severity: 'warn', summary: this.labels.get('list.checkIt'), detail: this.labels.get('payOut.needDate') }); return;
    }
    if (this.showBankField && !this.bankAccount.trim()) {
      this.messageService.add({ severity: 'warn', summary: this.labels.get('list.checkIt'), detail: this.labels.get('payOut.needAccount') }); return;
    }
    if (this.showChequeFields && (!this.chequeNo.trim() || !this.chequeDateVal)) {
      this.messageService.add({ severity: 'warn', summary: this.labels.get('list.checkIt'), detail: this.labels.get('payOut.needCheque') }); return;
    }
    if (this.totalAmount <= 0) {
      this.messageService.add({ severity: 'warn', summary: this.labels.get('list.checkIt'), detail: this.labels.get('payOut.needAmount') }); return;
    }
    for (const l of this.lineInputs) {
      if (l.allocatedAmount > l.outstandingAmount) {
        this.messageService.add({ severity: 'warn', summary: this.labels.get('list.checkIt'), detail: this.labels.get('payOut.tooMuch', { name: l.invoiceNumber }) });
        return;
      }
    }

    const req: CreateSupplierPaymentRequest = {
      supplierId: this.selectedSupplierId,
      supplierName: this.selectedSupplierName,
      // The days picked, not their UTC instants: east of UTC, toISOString() is the day before.
      paymentDate: toDateOnly(this.paymentDateVal),
      paymentMethod: this.paymentMethod,
      totalAmount: this.totalAmount,
      bankAccount: this.showBankField ? this.bankAccount.trim() : undefined,
      chequeNo: this.showChequeFields ? this.chequeNo.trim() : undefined,
      chequeDate: this.showChequeFields && this.chequeDateVal ? toDateOnly(this.chequeDateVal) : undefined,
      notes: this.notes.trim() || undefined,
      paymentType: this.paymentType,
      paymentUuid: this.paymentUuid,
      lines: this.lineInputs.map(l => ({
        invoiceUuid: l.invoiceUuid,
        allocatedAmount: l.allocatedAmount,
        notes: l.notes
      }))
    };

    this.isSaving = true;
    this.financeService.createSupplierPayment(req).subscribe({
      next: (res) => {
        this.isSaving = false;
        this.router.navigate(['/portal/pages/finance/payments', res.result]);
      },
      error: (err) => {
        this.isSaving = false;
        this.messageService.add({ severity: 'error', summary: this.labels.get('list.error'), detail: err?.error?.message || this.labels.get('list.notSaved') });
      }
    });
  }
}
