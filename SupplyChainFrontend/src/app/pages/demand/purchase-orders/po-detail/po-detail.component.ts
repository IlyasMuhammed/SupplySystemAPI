import { Component, OnInit, OnDestroy, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ActivatedRoute, Router, RouterModule } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { DomSanitizer, SafeResourceUrl } from '@angular/platform-browser';
import { ButtonModule } from 'primeng/button';
import { TagModule } from 'primeng/tag';
import { ToastModule } from 'primeng/toast';
import { TableModule } from 'primeng/table';
import { DividerModule } from 'primeng/divider';
import { TooltipModule } from 'primeng/tooltip';
import { ConfirmDialogModule } from 'primeng/confirmdialog';
import { DialogModule } from 'primeng/dialog';
import { TextareaModule } from 'primeng/textarea';
import { DropdownModule } from 'primeng/dropdown';
import { MessageService, ConfirmationService } from 'primeng/api';
import { DemandService, PoDetailModel, PoLineModel } from '../../../../services/demand.service';
import { WorkflowService, ApprovalDetailDto } from '../../../../services/workflow.service';
import { SupplierService, EligibleContactModel } from '../../../../services/supplier.service';
import { TimelinePanelComponent } from '../../../../shared/timeline-panel/timeline-panel.component';
import { AttachmentListComponent } from '../../../../shared/attachment-list/attachment-list.component';
import { AttachmentService } from '../../../../services/attachment.service';
import { DocCurrencyPanelComponent } from '../../../../shared/doc-currency/doc-currency-panel.component';
import { DualAmounts, missingRateOf } from '../../../../shared/doc-currency/doc-currency';
import { PRICE_SOURCE_LABELS, PriceSource, PricingSummary, PriceConversionInfo, conversionTooltip } from '../../../../services/purchase-pricing.service';
import { fromDateOnly } from '../../../../shared/date-only';
import { MoneyService } from '../../../../services/money.service';
import { MoneyPipe } from '../../../../shared/money/money.pipe';
import { FLOW, FlowSection, FlowStage, flowStagesFrom } from '../../../../shared/flow';
import { AuthService } from '../../../service/auth.service';
import { DocumentEmailDialogComponent, emailSentToast } from '../../../../shared/components/document-email-dialog/document-email-dialog.component';
import { DocumentEmailResult } from '../../../../services/onboarding-templates.service';

@Component({
  selector: 'app-po-detail',
  standalone: true,
  imports: [
    CommonModule, RouterModule, FormsModule,
    ButtonModule, TagModule, ToastModule,
    TableModule, DividerModule, TooltipModule,
    ConfirmDialogModule, DialogModule, TextareaModule, DropdownModule, TimelinePanelComponent,
    AttachmentListComponent, DocCurrencyPanelComponent, MoneyPipe, DocumentEmailDialogComponent,
    ...FLOW
  ],
  templateUrl: './po-detail.component.html',
  styleUrls: ['./po-detail.component.scss'],
  providers: [MessageService, ConfirmationService]
})
export class PoDetailComponent implements OnInit, OnDestroy {
  uuid  = '';
  showTimeline = false;
  po: PoDetailModel | null = null;
  /** A35 P3-14 — PO currency vs purchase base (rate locked at approval); amounts written with the code, as §11.5. */
  readonly dual = new DualAmounts(() => this.po);
  readonly moneyCode = { display: 'code' } as const;
  /** A45 — price provenance badge text (0 Manual, 1 Pricelist, 2 Override, 3 RFQ). */
  priceSourceLabel(src: number | null | undefined): string { return PRICE_SOURCE_LABELS[src ?? 0] ?? 'Manual'; }
  /** A46 C3 — unit prices read at 2dp; the tooltip carries the stored 4dp. */
  readonly unitCode2 = { display: 'code', decimals: 2 } as const;
  readonly unitCode4 = { display: 'code', decimals: 4 } as const;
  readonly conversionTooltip = conversionTooltip;
  /** A46 C5 / BR-30 — set when the user lands here from a PR conversion (router state); lines without a price are highlighted on request. */
  pricingSummary: PricingSummary | null = null;
  highlightUnpriced = false;
  get orderDateValue(): Date | null { return this.po?.orderDate ? fromDateOnly(this.po.orderDate) : null; }
  /** A line the conversion could not price (Manual source, or no price at all). */
  isUnpriced(l: PoLineModel): boolean { return (l.priceSource ?? PriceSource.Manual) === PriceSource.Manual; }
  convertedInfo(l: PoLineModel): PriceConversionInfo | null {
    if (l.originalCurrencyPrice == null) return null;
    return { code: l.originalCurrencyCode ?? (l.originalCurrencyId ? this.moneySvc.find(l.originalCurrencyId)?.code ?? null : null), price: l.originalCurrencyPrice, rate: l.exchangeRateUsed ?? null, date: l.exchangeRateDate ?? null };
  }
  viewUnpricedLines() {
    this.highlightUnpriced = true;
    setTimeout(() => document.querySelector('[data-unpriced="1"]')?.scrollIntoView?.({ block: 'center', behavior: 'smooth' }));
  }
  isLoading    = true;
  isSubmitting = false;
  isApproving  = false;
  isRejecting  = false;
  isSending    = false;
  isDownloadingPdf = false;

  // ── A50 D-26 — Email to supplier (any of PO_CREATE / PO_EDIT / PO_APPROVE; an approved or later PO) ──
  private readonly auth = inject(AuthService);
  emailVisible = false;
  get canEmail(): boolean {
    const po = this.po;
    if (!po || ['DRAFT', 'PENDING_APPROVAL', 'REJECTED', 'CANCELLED'].includes(po.status)) return false;
    return ['PO_CREATE', 'PO_EDIT', 'PO_APPROVE'].some(c => this.auth.hasPermission(c));
  }
  onEmailSent(r: DocumentEmailResult | null): void { this.messageService.add({ ...emailSentToast(r), life: 6000 }); }
  onEmailFailed(message: string): void { this.messageService.add({ severity: 'error', summary: 'Not sent', detail: message, life: 8000 }); }

  showRejectDialog = false;
  rejectReason     = '';

  showSendDialog      = false;
  isLoadingSendContacts = false;
  sendContacts: EligibleContactModel[] = [];
  selectedSendContact: EligibleContactModel | null = null;
  hasSendableContact  = false;

  approvalDetail: ApprovalDetailDto | null = null;
  isLoadingApproval = false;

  showPreviewDialog = false;
  isLoadingPreview  = false;
  previewPdfUrl: SafeResourceUrl | null = null;
  private previewObjectUrl: string | null = null;

  constructor(
    private route: ActivatedRoute,
    private router: Router,
    private demandService: DemandService,
    private wfService: WorkflowService,
    private supplierService: SupplierService,
    private messageService: MessageService,
    private confirmationService: ConfirmationService,
    private sanitizer: DomSanitizer,
    private attachmentService: AttachmentService,
    private moneySvc: MoneyService
  ) {}

  resolveImageUrl(url: string): string {
    return this.attachmentService.resolveUrl(url);
  }

  ngOnInit() {
    const st = (typeof history !== 'undefined' ? history.state : null) as { pricingSummary?: PricingSummary } | null;
    if (st?.pricingSummary) this.pricingSummary = st.pricingSummary;
    if (this.route.snapshot?.queryParams?.['unpriced'] === '1') this.highlightUnpriced = true;
    this.route.params.subscribe(p => { this.uuid = p['uuid']; this.load(); });
  }

  ngOnDestroy() {
    this.revokePreviewUrl();
  }

  load() {
    this.isLoading = true;
    this.approvalDetail = null;
    this.demandService.getPoById(this.uuid).subscribe({
      next: (res) => {
        this.isLoading = false;
        this.po = res.success ? res.result : null;
        if (this.po?.status === 'PENDING_APPROVAL') {
          this.loadWorkflowStatus();
        }
      },
      error: (err: any) => {
        this.isLoading = false;
        const detail = err?.error?.message ?? `Failed to load purchase order. (HTTP ${err?.status ?? 0})`;
        this.messageService.add({ severity: 'error', summary: 'Error', detail });
      }
    });
  }

  private loadWorkflowStatus() {
    this.isLoadingApproval = true;
    this.wfService.getHistory({ documentId: this.uuid }).subscribe({
      next: res => {
        if (res.success && res.result?.length) {
          const done = ['APPROVED', 'REJECTED', 'RECALLED', 'CANCELLED'];
          const active = [...res.result]
            .sort((a, b) => b.revisionNo - a.revisionNo)
            .find(h => !done.includes(h.status));
          if (active) {
            this.wfService.getApprovalDetail(active.uuid).subscribe({
              next: dr => {
                this.isLoadingApproval = false;
                if (dr.success) this.approvalDetail = dr.result;
              },
              error: () => { this.isLoadingApproval = false; }
            });
          } else {
            this.isLoadingApproval = false;
          }
        } else {
          this.isLoadingApproval = false;
        }
      },
      error: () => { this.isLoadingApproval = false; }
    });
  }

  confirmSubmit() {
    this.confirmationService.confirm({
      message: `Submit PO <strong>${this.po?.poNumber}</strong> for approval?`,
      header: 'Submit for Approval',
      icon: 'pi pi-send',
      acceptLabel: 'Submit',
      rejectLabel: 'Cancel',
      acceptButtonStyleClass: 'p-button-primary',
      rejectButtonStyleClass: 'p-button-text',
      accept: () => this.submitPo()
    });
  }

  submitPo() {
    this.isSubmitting = true;
    this.demandService.submitPo(this.uuid).subscribe({
      next: (res: any) => {
        this.isSubmitting = false;
        if (res?.success === false) {
          this.messageService.add({ severity: 'error', summary: 'Error', detail: res.message || 'Failed to submit PO.' });
          return;
        }
        this.showPreviewDialog = false;
        this.messageService.add({ severity: 'success', summary: 'Submitted', detail: 'Purchase order submitted for approval.' });
        setTimeout(() => this.load(), 800);
      },
      error: (err: any) => {
        this.isSubmitting = false;
        this.messageService.add({ severity: 'error', summary: 'Error', detail: err?.error?.message || 'Failed to submit PO.' });
      }
    });
  }

  confirmApprove() {
    this.confirmationService.confirm({
      message: `Approve PO <strong>${this.po?.poNumber}</strong>? This will allow it to be sent to the supplier.`,
      header: 'Approve Purchase Order',
      icon: 'pi pi-check-circle',
      acceptLabel: 'Approve',
      rejectLabel: 'Cancel',
      acceptButtonStyleClass: 'p-button-success',
      rejectButtonStyleClass: 'p-button-text',
      accept: () => this.approvePo()
    });
  }

  openRejectDialog() {
    this.rejectReason = '';
    this.showRejectDialog = true;
  }

  submitReject() {
    if (!this.rejectReason.trim()) return;
    this.showRejectDialog = false;
    this.isRejecting = true;
    this.demandService.rejectPo(this.uuid, this.rejectReason.trim()).subscribe({
      next: (res: any) => {
        this.isRejecting = false;
        if (res?.success === false) {
          this.messageService.add({ severity: 'error', summary: 'Error', detail: res.message || 'Failed to reject PO.' });
          return;
        }
        this.messageService.add({ severity: 'info', summary: 'Rejected', detail: 'Purchase order rejected.' });
        setTimeout(() => this.load(), 800);
      },
      error: (err: any) => {
        this.isRejecting = false;
        this.messageService.add({ severity: 'error', summary: 'Error', detail: err?.error?.message || 'Failed to reject PO.' });
      }
    });
  }

  private approvePo() {
    this.isApproving = true;
    this.demandService.approvePo(this.uuid).subscribe({
      next: (res: any) => {
        this.isApproving = false;
        if (res?.success === false) {
          this.messageService.add({ severity: 'error', summary: 'Error', detail: res.message || 'Failed to approve PO.' });
          return;
        }
        this.messageService.add({ severity: 'success', summary: 'Approved', detail: 'Purchase order approved.' });
        setTimeout(() => this.load(), 800);
      },
      error: (err: any) => {
        this.isApproving = false;
        // A35 D-5 — the PO's currency has no rate on the approval date.
        const missing = missingRateOf(err?.error?.message);
        if (missing) {
          this.messageService.add({ severity: 'error', summary: 'No exchange rate', detail: missing.message, life: 10000 });
          return;
        }
        this.messageService.add({ severity: 'error', summary: 'Error', detail: err?.error?.message || 'Failed to approve PO.' });
      }
    });
  }

  confirmSend() {
    if (!this.po) return;
    this.showSendDialog      = true;
    this.isLoadingSendContacts = true;
    this.sendContacts        = [];
    this.selectedSendContact = null;
    this.hasSendableContact  = false;

    this.supplierService.getEligibleContacts(this.po.supplierId).subscribe({
      next: res => {
        this.isLoadingSendContacts = false;
        if (res.success && res.result) {
          this.hasSendableContact  = res.result.hasUsableContact;
          this.sendContacts        = res.result.contacts;
          const primary = res.result.contacts.find(c => c.isPrimary && c.isMobileValid)
                       ?? res.result.contacts.find(c => c.isMobileValid);
          this.selectedSendContact = primary ?? null;
        }
      },
      error: () => {
        this.isLoadingSendContacts = false;
        this.hasSendableContact    = false;
      }
    });
  }

  sendPo() {
    if (!this.selectedSendContact?.isMobileValid) return;
    this.showSendDialog = false;
    this.isSending = true;
    this.demandService.sendPo(this.uuid, this.selectedSendContact.normalisedMobile ?? undefined).subscribe({
      next: (res: any) => {
        this.isSending = false;
        if (res?.success === false) {
          this.messageService.add({ severity: 'error', summary: 'Error', detail: res.message || 'Failed to send PO.' });
          return;
        }
        this.messageService.add({ severity: 'success', summary: 'Sent', detail: 'Purchase order sent to supplier. WhatsApp notification queued.' });
        setTimeout(() => this.load(), 800);
      },
      error: (err: any) => {
        this.isSending = false;
        this.messageService.add({ severity: 'error', summary: 'Error', detail: err?.error?.message || 'Failed to send PO.' });
      }
    });
  }

  /** Moves an approved PO to SENT without any WhatsApp message (shared another way). */
  markSent() {
    this.showSendDialog = false;
    this.isSending = true;
    this.demandService.sendPo(this.uuid, undefined).subscribe({
      next: (res: any) => {
        this.isSending = false;
        if (res?.success === false) {
          this.messageService.add({ severity: 'error', summary: 'Error', detail: res.message || 'Failed to mark PO as sent.' });
          return;
        }
        this.messageService.add({ severity: 'success', summary: 'Marked as sent', detail: 'Purchase order is now Sent. No message was sent.' });
        setTimeout(() => this.load(), 500);
      },
      error: (err: any) => {
        this.isSending = false;
        this.messageService.add({ severity: 'error', summary: 'Error', detail: err?.error?.message || 'Failed to mark PO as sent.' });
      }
    });
  }

  getStepSeverity(s: string): 'success' | 'danger' | 'warn' | 'secondary' | 'info' {
    switch (s) {
      case 'APPROVED':  return 'success';
      case 'REJECTED':  return 'danger';
      case 'PENDING':   return 'warn';
      case 'SKIPPED':   return 'info';
      default:          return 'secondary';
    }
  }

  getStatusSeverity(s: string): 'success' | 'danger' | 'warn' | 'secondary' | 'info' | 'contrast' {
    switch (s) {
      case 'APPROVED':            return 'success';
      case 'SENT':                return 'warn';
      case 'PARTIALLY_RECEIVED':  return 'info';
      case 'RECEIVED':            return 'success';
      case 'PARTIALLY_INVOICED':  return 'warn';
      case 'CLOSED':              return 'info';
      case 'DRAFT':               return 'secondary';
      case 'PENDING_APPROVAL':    return 'warn';
      case 'REJECTED':            return 'danger';
      case 'CANCELLED':           return 'danger';
      default:                    return 'secondary';
    }
  }

  openPreview() {
    if (!this.po) return;
    this.showPreviewDialog = true;
    this.isLoadingPreview  = true;
    this.previewPdfUrl     = null;
    this.demandService.downloadPoPdf(this.uuid).subscribe({
      next: (blob) => {
        this.isLoadingPreview = false;
        this.revokePreviewUrl();
        this.previewObjectUrl = URL.createObjectURL(blob);
        this.previewPdfUrl = this.sanitizer.bypassSecurityTrustResourceUrl(this.previewObjectUrl);
      },
      error: () => {
        this.isLoadingPreview = false;
        this.messageService.add({ severity: 'error', summary: 'Error', detail: 'Failed to generate PO preview.' });
      }
    });
  }

  closePreview() {
    this.showPreviewDialog = false;
    this.revokePreviewUrl();
    this.previewPdfUrl = null;
  }

  private revokePreviewUrl() {
    if (this.previewObjectUrl) {
      URL.revokeObjectURL(this.previewObjectUrl);
      this.previewObjectUrl = null;
    }
  }

  downloadPdf() {
    if (!this.po) return;
    this.isDownloadingPdf = true;
    this.demandService.downloadPoPdf(this.uuid).subscribe({
      next: (blob) => {
        this.isDownloadingPdf = false;
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        a.download = `PO-${this.po?.poNumber || this.uuid}.pdf`;
        a.click();
        URL.revokeObjectURL(url);
      },
      error: () => {
        this.isDownloadingPdf = false;
        this.messageService.add({ severity: 'error', summary: 'Error', detail: 'Failed to generate PO PDF.' });
      }
    });
  }

  get totalAmount(): number {
    return (this.po?.lines ?? []).reduce((s, l) => s + l.lineTotal, 0);
  }

  // ── SMS Flow header ─────────────────────────────────────────────────────────

  /** Share of the ordered quantity received so far, 0–100. */
  get receivedPct(): number {
    const lines = this.po?.lines ?? [];
    const ordered = lines.reduce((s, l) => s + (l.quantity || 0), 0);
    const received = lines.reduce((s, l) => s + Math.min(l.qtyReceived || 0, l.quantity || 0), 0);
    return ordered > 0 ? Math.round((received / ordered) * 100) : 0;
  }

  get stages(): FlowStage[] {
    const s = this.po?.status;
    if (!s) return [];
    if (s === 'REJECTED' || s === 'CANCELLED') {
      return flowStagesFrom(['Draft', 'Approval', s === 'REJECTED' ? 'Rejected' : 'Cancelled'], 2, { failed: true });
    }
    const labels = ['Draft', 'Approval', 'Approved', 'Sent', 'Received', 'Closed'];
    const index: Record<string, number> = {
      DRAFT: 0, PENDING_APPROVAL: 1, APPROVED: 2, SENT: 3, PARTIALLY_RECEIVED: 4,
      RECEIVED: 5, PARTIALLY_INVOICED: 5, CLOSED: 6
    };
    const current = index[s] ?? 0;
    return flowStagesFrom(labels, current, { subs: [null, null, null, null, current === 4 ? `${this.receivedPct}% received` : null, null] });
  }

  get sections(): FlowSection[] {
    return this.po?.status === 'PENDING_APPROVAL' ? this.pendingSections : this.baseSections;
  }
  private readonly baseSections: FlowSection[] = [
    { id: 'sec-lines', label: 'Lines' },
    { id: 'sec-supplier', label: 'Supplier' },
    { id: 'sec-currency', label: 'Currency' },
    { id: 'sec-files', label: 'Files' }
  ];
  private readonly pendingSections: FlowSection[] = [
    { id: 'sec-lines', label: 'Lines' },
    { id: 'sec-supplier', label: 'Supplier' },
    { id: 'sec-currency', label: 'Currency' },
    { id: 'sec-approval', label: 'Approval' },
    { id: 'sec-files', label: 'Files' }
  ];
}
