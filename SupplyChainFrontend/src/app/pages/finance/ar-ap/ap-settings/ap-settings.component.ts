import { Component, OnInit, inject, computed } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterModule } from '@angular/router';
import { AutoCompleteCompleteEvent, AutoCompleteModule } from 'primeng/autocomplete';
import { ButtonModule } from 'primeng/button';
import { CheckboxModule } from 'primeng/checkbox';
import { DialogModule } from 'primeng/dialog';
import { InputNumberModule } from 'primeng/inputnumber';
import { InputTextModule } from 'primeng/inputtext';
import { SelectModule } from 'primeng/select';
import { ToastModule } from 'primeng/toast';
import { MessageService } from 'primeng/api';
import { catchError, of } from 'rxjs';

import {
  AR_AP_PERMS, ArApService, CREDIT_CONTROL_MODES, EarlyPaymentTerm, EarlyPaymentTermSave, MATCHING_ROUTE, TERMS_READ, TOLERANCE_READ, ToleranceRule,
  ToleranceRuleSave
} from '../../../../services/ar-ap.service';
import { BusinessPartnerModel, BusinessPartnerService } from '../../../../services/business-partner.service';
import { AuthService } from '../../../service/auth.service';
import { FLOW } from '../../../../shared/flow';
import { Say, arApError, creditModeHelp, money, termProblem, termShort, toleranceProblem } from '../ar-ap.shared';
import { LabelPipe, Labels } from '../../../../layout/labels/labels';

export function blankTolerance(): ToleranceRuleSave {
  return { name: '', vendorUuid: null, priceTolerancePercent: 2, priceToleranceAmount: 0, quantityTolerancePercent: 0, totalTolerancePercent: 0,
    totalToleranceAmount: 0, autoApproveWithin: false, isDefault: false, isActive: true };
}

export function blankTerm(): EarlyPaymentTermSave {
  return { code: '', name: '', discountPercent: 2, discountDays: 10, netDays: 30, isActive: true };
}

/**
 * A48 C9 / C15 — `/finance/ap/settings`: the 3-way match tolerance rules (org default + optional per vendor, D-7;
 * auto-approve within tolerance, BR-MT-005) and the early-payment terms ("2/10 Net 30", discount days < net days,
 * BR-EP-004). Read for AP viewers; create / edit need FINANCE_AR_AP_ADMIN.
 */
@Component({
  selector: 'app-ap-settings',
  standalone: true,
  imports: [LabelPipe, CommonModule, FormsModule, RouterModule, AutoCompleteModule, ButtonModule, CheckboxModule, DialogModule, InputNumberModule, InputTextModule,
    SelectModule, ToastModule, ...FLOW],
  providers: [MessageService],
  styleUrls: ['../../gl/gl.scss', '../ar-ap.scss'],
  template: `
<p-toast></p-toast>
<sf-page [crumbs]="[('group.money' | label), ('moneySet.title' | label)]">
  <div class="sf-body sx sx2">
    <div class="sf-lr-head"><div><h1>{{ 'moneySet.title' | label }}</h1>
      <div class="sf-sub">{{ 'moneySet.subtitle' | label }}</div></div><div class="sx-act">
      <p-button *ngIf="canEdit && canRules" [label]="'moneySet.newRule' | label" icon="pi pi-plus" (onClick)="openRule(null)" data-testid="new-rule"></p-button>
      <p-button *ngIf="canEdit && canTerms" [label]="'moneySet.newTerm' | label" icon="pi pi-plus" [text]="true" (onClick)="openTerm(null)" data-testid="new-term"></p-button>
      <a *ngIf="canRules" class="p-button p-button-text" [routerLink]="matchingRoute"><i class="pi pi-check-square"></i>&nbsp;{{ 'moneySet.match' | label }}</a>
    </div></div>
    <div class="gl-note er" *ngIf="loadError" data-testid="load-error"><i class="pi pi-exclamation-triangle"></i><div>{{ loadError }}</div></div>

    <!-- §1.4 — the organization's credit control mode (D-5: Off by default) -->
    <section class="sf-card" data-testid="credit-mode">
      <div class="sf-ch"><h2>{{ 'moneySet.over' | label }}</h2></div>
      <div class="sf-fields">
        <div class="sf-fld"><label for="as-mode">{{ 'moneySet.do' | label }}</label>
          <p-select inputId="as-mode" [options]="modeOptions" optionLabel="label" optionValue="value" [(ngModel)]="mode" (ngModelChange)="saveMode()" [disabled]="!canEdit || modeSaving" appendTo="body" data-testid="mode-select"></p-select></div>
        <div class="sf-fld" style="grid-column: span 2"><label>&nbsp;</label><span class="sf-mu sf-sm" data-testid="mode-help">{{ modeHelp }}</span></div>
      </div>
    </section>

    <section class="sf-card p0" data-testid="rules" *ngIf="canRules">
      <div class="sf-ch sf-pad"><h2>{{ 'moneySet.rules' | label }} <span class="sf-count">{{ rules.length }}</span></h2></div>
      <div class="gl-scroll">
        <table class="aa-table" style="min-width:52rem">
          <thead><tr><th>{{ 'list.name' | label }}</th><th>{{ 'list.supplier' | label }}</th><th class="gl-num">{{ 'moneySet.price' | label }}</th><th class="gl-num">{{ 'moneySet.quantity' | label }}</th><th class="gl-num">{{ 'list.total' | label }}</th><th>{{ 'moneySet.auto' | label }}</th><th>{{ 'list.status' | label }}</th><th></th></tr></thead>
          <tbody>
            <tr *ngFor="let r of rules" [attr.data-testid]="'rule-' + r.uuid">
              <td>{{ r.name }}<span class="sf-pill in" *ngIf="r.isDefault" style="margin-left:.35rem">{{ 'moneySet.first' | label }}</span></td>
              <td>{{ r.vendorName || ((r.vendorUuid ? 'moneySet.oneSupplier' : 'moneySet.everySupplier') | label) }}</td>
              <td class="gl-num">{{ 'moneySet.or' | label: { percent: r.priceTolerancePercent, amount: amount(r.priceToleranceAmount) } }}</td>
              <td class="gl-num">{{ r.quantityTolerancePercent }}%</td>
              <td class="gl-num">{{ 'moneySet.or' | label: { percent: r.totalTolerancePercent, amount: amount(r.totalToleranceAmount) } }}</td>
              <td>{{ (r.autoApproveWithin ? 'moneySet.yes' : 'moneySet.no') | label }}</td>
              <td><span class="sf-pill" [ngClass]="r.isActive ? 'ok' : ''">{{ (r.isActive ? 'list.active' : 'status.INACTIVE') | label }}</span></td>
              <td><p-button *ngIf="canEdit" [label]="'list.edit' | label" icon="pi pi-pencil" [text]="true" size="small" (onClick)="openRule(r)" [attr.data-testid]="'edit-rule-' + r.uuid"></p-button></td>
            </tr>
            <tr *ngIf="!rules.length"><td colspan="8" class="sf-empty">{{ 'moneySet.noRules' | label }}</td></tr>
          </tbody>
        </table>
      </div>
    </section>

    <section class="sf-card p0" data-testid="terms" *ngIf="canTerms">
      <div class="sf-ch sf-pad"><h2>{{ 'moneySet.terms' | label }} <span class="sf-count">{{ terms.length }}</span></h2></div>
      <div class="gl-scroll">
        <table class="aa-table" style="min-width:40rem">
          <thead><tr><th>{{ 'list.code' | label }}</th><th>{{ 'list.name' | label }}</th><th>{{ 'moneySet.short' | label }}</th><th class="gl-num">{{ 'moneySet.discount' | label }}</th><th class="gl-num">{{ 'moneySet.within' | label }}</th><th class="gl-num">{{ 'moneySet.otherwise' | label }}</th><th>{{ 'list.status' | label }}</th><th></th></tr></thead>
          <tbody>
            <tr *ngFor="let t of terms" [attr.data-testid]="'term-' + t.code">
              <td class="sf-mono">{{ t.code }}</td><td>{{ t.name }}</td><td>{{ short(t) }}</td>
              <td class="gl-num">{{ t.discountPercent }}%</td><td class="gl-num">{{ 'money.nDays' | label: { n: t.discountDays } }}</td><td class="gl-num">{{ 'money.nDays' | label: { n: t.netDays } }}</td>
              <td><span class="sf-pill" [ngClass]="t.isActive ? 'ok' : ''">{{ (t.isActive ? 'list.active' : 'status.INACTIVE') | label }}</span></td>
              <td><p-button *ngIf="canEdit" [label]="'list.edit' | label" icon="pi pi-pencil" [text]="true" size="small" (onClick)="openTerm(t)" [attr.data-testid]="'edit-term-' + t.code"></p-button></td>
            </tr>
            <tr *ngIf="!terms.length"><td colspan="8" class="sf-empty">{{ 'moneySet.noTerms' | label }}</td></tr>
          </tbody>
        </table>
      </div>
    </section>
  </div>
</sf-page>

<p-dialog [(visible)]="ruleOpen" [modal]="true" [header]="(ruleUuid ? 'moneySet.editRule' : 'moneySet.newRule') | label" [style]="{ width: '36rem', maxWidth: '96vw' }" styleClass="sdlg">
  <div class="aa-dlg-body" *ngIf="rule as r">
    <div class="sf-fields">
      <div class="sf-fld"><label for="tr-name" class="sf-req">{{ 'list.name' | label }}</label><input pInputText id="tr-name" [(ngModel)]="r.name" maxlength="100" data-testid="r-name" /></div>
      <div class="sf-fld"><label for="tr-vendor">{{ 'list.supplier' | label }}</label>
        <p-autoComplete inputId="tr-vendor" [(ngModel)]="vendor" [suggestions]="vendorSuggestions" optionLabel="companyName" (completeMethod)="searchVendors($event)"
                        [minLength]="1" appendTo="body" [placeholder]="'moneySet.everySupplier' | label" data-testid="r-vendor"></p-autoComplete></div>
      <div class="sf-fld"><label for="tr-pp">{{ 'moneySet.pricePercent' | label }}</label><p-inputNumber inputId="tr-pp" [(ngModel)]="r.priceTolerancePercent" [min]="0" [max]="100" [maxFractionDigits]="2" data-testid="r-pp"></p-inputNumber></div>
      <div class="sf-fld"><label for="tr-pa">{{ 'moneySet.orAmount' | label }}</label><p-inputNumber inputId="tr-pa" [(ngModel)]="r.priceToleranceAmount" [min]="0" [maxFractionDigits]="2"></p-inputNumber></div>
      <div class="sf-fld"><label for="tr-qp">{{ 'moneySet.quantityPercent' | label }}</label><p-inputNumber inputId="tr-qp" [(ngModel)]="r.quantityTolerancePercent" [min]="0" [max]="100" [maxFractionDigits]="2"></p-inputNumber></div>
      <div class="sf-fld"><label for="tr-tp">{{ 'moneySet.totalPercent' | label }}</label><p-inputNumber inputId="tr-tp" [(ngModel)]="r.totalTolerancePercent" [min]="0" [max]="100" [maxFractionDigits]="2"></p-inputNumber></div>
      <div class="sf-fld"><label for="tr-ta">{{ 'moneySet.orAmount' | label }}</label><p-inputNumber inputId="tr-ta" [(ngModel)]="r.totalToleranceAmount" [min]="0" [maxFractionDigits]="2"></p-inputNumber></div>
    </div>
    <div class="aa-actions">
      <label class="gl-check"><p-checkbox [binary]="true" [(ngModel)]="r.autoApproveWithin" data-testid="r-auto"></p-checkbox> {{ 'moneySet.autoWithin' | label }}</label>
      <label class="gl-check"><p-checkbox [binary]="true" [(ngModel)]="r.isDefault"></p-checkbox> {{ 'moneySet.first' | label }}</label>
      <label class="gl-check"><p-checkbox [binary]="true" [(ngModel)]="r.isActive"></p-checkbox> {{ 'list.active' | label }}</label>
    </div>
    <div class="gl-note er" *ngIf="formError" data-testid="rule-error"><i class="pi pi-exclamation-triangle"></i><div>{{ formError }}</div></div>
  </div>
  <ng-template pTemplate="footer">
    <p-button [label]="'common.cancel' | label" [text]="true" severity="secondary" (onClick)="ruleOpen = false"></p-button>
    <p-button [label]="'money.save' | label" icon="pi pi-check" [disabled]="saving" [loading]="saving" (onClick)="saveRule()" data-testid="save-rule"></p-button>
  </ng-template>
</p-dialog>

<p-dialog [(visible)]="termOpen" [modal]="true" [header]="(termUuid ? 'moneySet.editTerm' : 'moneySet.newTerm') | label" [style]="{ width: '32rem', maxWidth: '96vw' }" styleClass="sdlg">
  <div class="aa-dlg-body" *ngIf="term as t">
    <div class="sf-fields">
      <div class="sf-fld"><label for="ept-code" class="sf-req">{{ 'list.code' | label }}</label><input pInputText id="ept-code" [(ngModel)]="t.code" maxlength="20" data-testid="t-code" /></div>
      <div class="sf-fld"><label for="ept-name" class="sf-req">{{ 'list.name' | label }}</label><input pInputText id="ept-name" [(ngModel)]="t.name" maxlength="100" data-testid="t-name" /></div>
      <div class="sf-fld"><label for="ept-pct">{{ 'moneySet.discountPercent' | label }}</label><p-inputNumber inputId="ept-pct" [(ngModel)]="t.discountPercent" [min]="0" [max]="99.99" [maxFractionDigits]="2" data-testid="t-pct"></p-inputNumber></div>
      <div class="sf-fld"><label for="ept-dd">{{ 'moneySet.withinDays' | label }}</label><p-inputNumber inputId="ept-dd" [(ngModel)]="t.discountDays" [min]="0" [useGrouping]="false" data-testid="t-dd"></p-inputNumber></div>
      <div class="sf-fld"><label for="ept-nd">{{ 'moneySet.otherwiseDays' | label }}</label><p-inputNumber inputId="ept-nd" [(ngModel)]="t.netDays" [min]="1" [useGrouping]="false" data-testid="t-nd"></p-inputNumber></div>
    </div>
    <label class="gl-check"><p-checkbox [binary]="true" [(ngModel)]="t.isActive"></p-checkbox> {{ 'list.active' | label }}</label>
    <div class="sf-mu sf-sm">{{ short(t) }}</div>
    <div class="gl-note er" *ngIf="formError" data-testid="term-error"><i class="pi pi-exclamation-triangle"></i><div>{{ formError }}</div></div>
  </div>
  <ng-template pTemplate="footer">
    <p-button [label]="'common.cancel' | label" [text]="true" severity="secondary" (onClick)="termOpen = false"></p-button>
    <p-button [label]="'money.save' | label" icon="pi pi-check" [disabled]="saving" [loading]="saving" (onClick)="saveTerm()" data-testid="save-term"></p-button>
  </ng-template>
</p-dialog>`
})
export class ApSettingsComponent implements OnInit {
  private readonly labels = inject(Labels);
  /** Messages in the reader's language. */
  private readonly say: Say = (key, values) => this.labels.get(key, values);
  private readonly api = inject(ArApService);
  private readonly partners = inject(BusinessPartnerService);
  private readonly auth = inject(AuthService);
  private readonly messages = inject(MessageService);

  readonly matchingRoute = MATCHING_ROUTE;

  rules: ToleranceRule[] = [];
  terms: EarlyPaymentTerm[] = [];
  loadError = '';

  ruleOpen = false;
  rule: ToleranceRuleSave | null = null;
  ruleUuid: string | null = null;
  vendor: BusinessPartnerModel | { uuid: string; companyName: string } | string | null = null;
  vendorSuggestions: BusinessPartnerModel[] = [];

  termOpen = false;
  term: EarlyPaymentTermSave | null = null;
  termUuid: string | null = null;

  formError = '';
  saving = false;

  private readonly modes = computed(() => this.labels.options('overLimit', CREDIT_CONTROL_MODES));
  get modeOptions() { return this.modes(); }
  mode = 'Off';
  modeSaving = false;

  get canEdit(): boolean { return this.auth.hasPermission(AR_AP_PERMS.ADMIN); }
  get canRules(): boolean { return this.auth.hasAnyPermission(...TOLERANCE_READ); }
  get canTerms(): boolean { return this.auth.hasAnyPermission(...TERMS_READ); }
  get modeHelp(): string { return creditModeHelp(this.mode, this.say); }

  ngOnInit(): void { this.load(); }

  load(): void {
    this.loadError = '';
    this.api.getSettings().subscribe({
      next: s => this.mode = s?.creditControlMode ?? 'Off',
      error: err => this.loadError = arApError(err, this.labels.get('list.failed'))
    });
    if (this.canRules) this.api.getToleranceRules().subscribe({
      next: r => this.rules = [...r].sort((a, b) => Number(b.isDefault) - Number(a.isDefault) || a.name.localeCompare(b.name)),
      error: err => this.loadError = arApError(err, this.labels.get('list.failed'))
    });
    if (this.canTerms) this.api.getEarlyPaymentTerms().subscribe({
      next: t => this.terms = [...t].sort((a, b) => a.code.localeCompare(b.code)),
      error: err => this.loadError = arApError(err, this.labels.get('list.failed'))
    });
  }

  saveMode(): void {
    if (!this.canEdit) return;
    this.modeSaving = true;
    this.api.updateSettings({ creditControlMode: this.mode }).subscribe({
      next: s => { this.modeSaving = false; this.mode = s?.creditControlMode ?? this.mode; this.toast(this.labels.get('overLimit.saved', { name: this.labels.word('overLimit', this.mode) })); },
      error: err => {
        this.modeSaving = false;
        this.messages.add({ severity: 'error', summary: this.labels.get('list.error'), detail: arApError(err, this.labels.get('list.notSaved')), life: 8000 });
        this.api.getSettings().pipe(catchError(() => of(null))).subscribe(s => { if (s) this.mode = s.creditControlMode; });
      }
    });
  }

  searchVendors(e: AutoCompleteCompleteEvent): void {
    this.partners.getPartners({ isVendor: true, active: true, search: e.query, pageSize: 20 }).pipe(catchError(() => of(null)))
      .subscribe(r => this.vendorSuggestions = r?.result?.data ?? []);
  }

  openRule(r: ToleranceRule | null): void {
    this.ruleUuid = r?.uuid ?? null;
    this.rule = r ? {
      name: r.name, vendorUuid: r.vendorUuid ?? null, priceTolerancePercent: r.priceTolerancePercent, priceToleranceAmount: r.priceToleranceAmount,
      quantityTolerancePercent: r.quantityTolerancePercent, totalTolerancePercent: r.totalTolerancePercent, totalToleranceAmount: r.totalToleranceAmount,
      autoApproveWithin: r.autoApproveWithin, isDefault: r.isDefault, isActive: r.isActive
    } : blankTolerance();
    this.vendor = r?.vendorUuid ? { uuid: r.vendorUuid, companyName: r.vendorName ?? '' } : null;
    this.formError = '';
    this.ruleOpen = true;
  }

  saveRule(): void {
    if (!this.rule) return;
    const vendorUuid = this.vendor && typeof this.vendor === 'object' ? this.vendor.uuid ?? null : null;
    const body: ToleranceRuleSave = { ...this.rule, name: this.rule.name.trim(), vendorUuid };
    this.formError = toleranceProblem(body, this.say) ?? '';
    if (this.formError) return;
    this.saving = true;
    const call = this.ruleUuid ? this.api.updateToleranceRule(this.ruleUuid, body) : this.api.createToleranceRule(body);
    call.subscribe({
      next: () => { this.saving = false; this.ruleOpen = false; this.toast(this.labels.get('list.savedText', { name: body.name })); this.load(); },
      error: err => { this.saving = false; this.formError = arApError(err, this.labels.get('list.notSaved')); }
    });
  }

  openTerm(t: EarlyPaymentTerm | null): void {
    this.termUuid = t?.uuid ?? null;
    this.term = t ? { code: t.code, name: t.name, discountPercent: t.discountPercent, discountDays: t.discountDays, netDays: t.netDays, isActive: t.isActive } : blankTerm();
    this.formError = '';
    this.termOpen = true;
  }

  saveTerm(): void {
    if (!this.term) return;
    const body: EarlyPaymentTermSave = { ...this.term, code: this.term.code.trim().toUpperCase(), name: this.term.name.trim() };
    this.formError = termProblem(body, this.say) ?? '';
    if (this.formError) return;
    this.saving = true;
    const call = this.termUuid ? this.api.updateEarlyPaymentTerm(this.termUuid, body) : this.api.createEarlyPaymentTerm(body);
    call.subscribe({
      next: () => { this.saving = false; this.termOpen = false; this.toast(this.labels.get('list.savedText', { name: body.name })); this.load(); },
      error: err => { this.saving = false; this.formError = arApError(err, this.labels.get('list.notSaved')); }
    });
  }

  short(t: { discountPercent: number; discountDays: number; netDays: number }): string { return termShort(t, this.say); }
  amount(n: number | null | undefined): string { return money(n); }

  private toast(detail: string): void { this.messages.add({ severity: 'success', summary: this.labels.get('list.done'), detail, life: 3000 }); }
}
