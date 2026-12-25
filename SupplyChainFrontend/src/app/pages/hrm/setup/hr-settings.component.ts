import { Component, DestroyRef, OnInit, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { ToastModule } from 'primeng/toast';
import { MessageService } from 'primeng/api';
import { Subject, debounceTime } from 'rxjs';

import { LabelPipe, Labels, TextPipe } from '../../../layout/labels/labels';
import { FLOW } from '../../../shared/flow';
import { AuthService } from '../../service/auth.service';
import { HrmApi } from '../core/hrm.api';
import { HrmDialogComponent } from '../core/hrm-dialog.component';
import { Field, HrmFormComponent, cleanBody, formDefaults, formProblem, lookupsOf } from '../core/hrm-form.component';
import { HrmLookups } from '../core/hrm-lookups.service';
import { Opt, hrmError } from '../core/hrm.shared';

const SETTINGS_FIELDS: Field[] = [
  { key: 'payrollCostCenterUuid', label: 'set.cost', type: 'lookup', lookup: 'costCenters', required: true },
  { key: 'payrollCostCenterMode', label: 'set.mode', type: 'select', options: [{ label: 'set.central', value: 'CENTRAL' }, { label: 'set.byDept', value: 'BY_DEPARTMENT' }], required: true, hint: 'set.modeHint' },
  { key: 'postDatePolicy', label: 'set.date', type: 'select', options: [{ label: 'set.payDay', value: 'PayDate' }, { label: 'set.monthEnd', value: 'PeriodEnd' }, { label: 'set.payDayOr', value: 'PayDateWithFallback' }], required: true },
  { key: 'employeeNumberPrefix', label: 'set.prefix', maxLength: 10, required: true },
  { key: 'workingDaysDivisor', label: 'set.days', type: 'number', min: 1, max: 31, step: 1, hint: 'set.daysHint' },
  { key: 'defaultExpenseSettlement', label: 'set.back', type: 'select', options: [{ label: 'set.withPay', value: 'WithPayroll' }, { label: 'set.alone', value: 'SeparatePayment' }], required: true },
  { key: 'defaultReceiptThreshold', label: 'set.receipt', type: 'number', min: 0 }
];

/** Contract §2.1, §2.7 — organization-wide HR settings and the extra HR scopes per user. Read for the three codes, edit for HRM_SETTINGS_MANAGE. */
@Component({
  selector: 'app-hr-settings',
  standalone: true,
  imports: [CommonModule, FormsModule, ButtonModule, InputTextModule, ToastModule, HrmFormComponent, HrmDialogComponent, LabelPipe, TextPipe, ...FLOW],
  providers: [MessageService, HrmLookups],
  styleUrls: ['../../finance/gl/gl.scss', '../core/hrm.scss'],
  template: `
<p-toast></p-toast>
<sf-page [crumbs]="[('group.staff' | label), ('menu.hrSettings' | label)]">
  <div class="sf-body sx sx2 st">
    <div class="sf-lr-head"><div><h1>{{ 'menu.hrSettings' | label }}</h1><div class="sf-sub">{{ 'set.sub' | label }}</div></div>
      <div class="sx-act"><p-button *ngIf="canEdit" [label]="'hr.save' | label" icon="pi pi-check" [loading]="busy" [disabled]="busy || !values" (onClick)="save()" data-testid="save"></p-button></div></div>
    <div class="gl-note er" *ngIf="error" role="alert" data-testid="error"><i class="pi pi-exclamation-triangle"></i><div>{{ error }}</div></div>

    <section class="sf-card" *ngIf="values && canEdit">
      <!-- REV49B-2: HrmSettingsUpdate has no CountryCode (set at enablement), so it is shown, not edited. -->
      <div class="sf-kv" style="margin-bottom:0.75rem" data-testid="country"><span>{{ 'ef.country' | label }}</span><span>{{ values['countryCode'] || '—' }}</span></div>
      <div class="sf-ch"><h2>{{ 'set.salaries' | label }}</h2></div>
      <hrm-form [fields]="salaryFields" [values]="values" [lookups]="lookups" idPrefix="set"></hrm-form>
      <div class="sf-ch" style="margin-top:.75rem"><h2>{{ 'set.other' | label }}</h2></div>
      <hrm-form [fields]="otherFields" [values]="values" [lookups]="lookups" idPrefix="set"></hrm-form>
    </section>
    <section class="sf-card" *ngIf="values && !canEdit" data-testid="readonly">
      <div class="sf-kv">
        <span>{{ 'set.cost' | label }}</span><span>{{ values['payrollCostCenterName'] || '—' }} {{ values['payrollCostCenterCode'] ? '(' + values['payrollCostCenterCode'] + ')' : '' }}</span>
        <span>{{ 'set.mode' | label }}</span><span>{{ choice('payrollCostCenterMode') | say }}</span>
        <span>{{ 'set.date' | label }}</span><span>{{ choice('postDatePolicy') | say }}</span>
        <span>{{ 'set.prefix' | label }}</span><span>{{ values['employeeNumberPrefix'] }}</span>
        <span>{{ 'ef.country' | label }}</span><span>{{ values['countryCode'] || '—' }}</span>
      </div>
    </section>

    <section class="sf-card p0" *ngIf="canEdit" data-testid="scopes">
      <div class="sf-ch sf-pad"><div><h2>{{ 'set.more' | label }}</h2><span class="sf-mu sf-sm">{{ 'set.moreText' | label }}</span></div><span class="sf-ch-actions"><p-button [label]="'set.add' | label" icon="pi pi-plus" [text]="true" size="small" (onClick)="openScope()" data-testid="add-scope"></p-button></span></div>
      <div class="sf-pad sf-filters">
        <input pInputText class="sf-search" [placeholder]="'set.find' | label" [attr.aria-label]="'set.find' | label" [(ngModel)]="userSearch" (ngModelChange)="search$.next()" data-testid="scope-search" />
        <select class="sf-search" [(ngModel)]="scopeUser" (ngModelChange)="loadScopes()" [attr.aria-label]="'set.user' | label" data-testid="scope-user" style="max-width:24rem">
          <option [ngValue]="null">{{ 'set.user' | label }}</option>
          <option *ngFor="let u of users" [ngValue]="u.value">{{ u.label }}</option>
        </select>
      </div>
      <div class="gl-scroll"><table class="hrm-table hrm-stack">
        <thead><tr><th>{{ 'set.what' | label }}</th><th>{{ 'set.which' | label }}</th><th></th></tr></thead>
        <tbody>
          <tr *ngFor="let s of scopes" [attr.data-testid]="'scope-' + s.uuid"><td [attr.data-label]="'set.what' | label">{{ (s.departmentName ? 'emp.dept' : 'emp.branch') | label }}</td><td [attr.data-label]="'set.which' | label">{{ s.branchName || s.departmentName }}</td>
            <td class="hrm-acts"><div class="hrm-actions"><p-button [label]="'one.remove' | label" [text]="true" size="small" severity="danger" (onClick)="removeScope(s)"></p-button></div></td></tr>
          <tr *ngIf="!scopes.length"><td class="hrm-empty sf-empty" colspan="3">{{ (scopeUser ? 'set.noMore' : 'set.first') | label }}</td></tr>
        </tbody>
      </table></div>
    </section>
  </div>
</sf-page>

<hrm-dialog [(visible)]="scopeOpen" [title]="'set.dlg' | label" [subtitle]="'set.dlgText' | label" icon="pi-eye" [busy]="busy" [error]="scopeError" (save)="saveScope()">
  <hrm-form *ngIf="scopeOpen" [fields]="scopeFields" [values]="scopeValues" [lookups]="lookups" idPrefix="sc"></hrm-form>
</hrm-dialog>`
})
export class HrSettingsComponent implements OnInit {
  private readonly api = inject(HrmApi);
  private readonly auth = inject(AuthService);
  private readonly messages = inject(MessageService);
  private readonly destroyRef = inject(DestroyRef);
  readonly lookups = inject(HrmLookups);

  readonly salaryFields = SETTINGS_FIELDS.filter(f => ['payrollCostCenterUuid', 'payrollCostCenterMode', 'postDatePolicy', 'workingDaysDivisor'].includes(f.key));
  readonly otherFields = SETTINGS_FIELDS.filter(f => !this.salaryFields.includes(f));
  private readonly labels = inject(Labels);
  private readonly say = (t: string, v?: Record<string, string | number>) => this.labels.text(t, v);
  /** What a chosen setting is called. */
  choice(key: string): string { const v = this.values?.[key]; return SETTINGS_FIELDS.find(f => f.key === key)?.options?.find(o => o.value === v)?.label ?? v ?? ''; }
  readonly scopeFields: Field[] = [
    { key: 'kind', label: 'set.what', type: 'select', required: true, def: 'branch', options: [{ label: 'emp.branch', value: 'branch' }, { label: 'emp.dept', value: 'department' }] },
    { key: 'branchUuid', label: 'emp.branch', type: 'lookup', lookup: 'branches', required: true, visible: v => v['kind'] === 'branch' },
    { key: 'departmentUuid', label: 'emp.dept', type: 'lookup', lookup: 'departments', required: true, visible: v => v['kind'] === 'department' }
  ];

  values: Record<string, any> | null = null;
  error = '';
  busy = false;
  users: Opt[] = [];
  userSearch = '';
  readonly search$ = new Subject<void>();
  scopeUser: number | null = null;
  scopes: any[] = [];
  scopeOpen = false;
  scopeValues: Record<string, any> = {};
  scopeError = '';

  get canEdit(): boolean { return this.auth.hasPermission('HRM_SETTINGS_MANAGE'); }

  ngOnInit(): void {
    this.lookups.need(lookupsOf(SETTINGS_FIELDS)).subscribe();
    this.api.get<any>('hrm/settings').subscribe({
      next: s => { this.values = s ?? {}; },
      error: err => { this.error = hrmError(err, this.labels.get('set.noLoad')); }
    });
    if (this.canEdit) this.loadUsers();
    this.search$.pipe(debounceTime(300), takeUntilDestroyed(this.destroyRef)).subscribe(() => this.loadUsers());
  }

  /** Contract Changes (FE-4): active users of this organization, at most 50 per search. */
  loadUsers(): void {
    this.api.get<any[]>('hrm/user-scopes/users', { search: this.userSearch.trim() }).subscribe({
      next: r => { this.users = (r ?? []).map(u => ({ label: `${u.name} (${u.email})`, value: u.userId })); },
      error: err => { this.users = []; this.error = hrmError(err, this.labels.get('set.noUsers')); }
    });
  }

  save(): void {
    if (!this.values) return;
    this.error = formProblem(SETTINGS_FIELDS, this.values, this.say) ?? '';
    if (this.error) return;
    const v = cleanBody(SETTINGS_FIELDS, this.values);
    this.busy = true;
    this.api.put<any>('hrm/settings', Object.fromEntries(SETTINGS_FIELDS.map(f => [f.key, v[f.key]]))).subscribe({
      next: s => { this.busy = false; if (s) this.values = s; this.messages.add({ severity: 'success', summary: this.labels.get('hr.done'), detail: this.labels.get('set.saved'), life: 3000 }); },
      error: err => { this.busy = false; this.error = hrmError(err, this.labels.get('set.noSave')); }
    });
  }

  loadScopes(): void {
    if (!this.scopeUser) { this.scopes = []; return; }
    this.api.get<any[]>('hrm/user-scopes', { userId: this.scopeUser }).subscribe({
      next: r => { this.scopes = r ?? []; },
      error: err => { this.scopes = []; this.error = hrmError(err, this.labels.get('one.noTab')); }
    });
  }

  openScope(): void {
    if (!this.scopeUser) { this.error = this.labels.get('set.first'); return; }
    this.error = '';
    this.scopeError = '';
    this.scopeValues = formDefaults(this.scopeFields);
    this.lookups.need(lookupsOf(this.scopeFields)).subscribe(() => { this.scopeOpen = true; });
  }

  saveScope(): void {
    this.scopeError = formProblem(this.scopeFields, this.scopeValues, this.say) ?? '';
    if (this.scopeError) return;
    const v = this.scopeValues;
    const body = v['kind'] === 'branch' ? { userId: this.scopeUser, branchUuid: v['branchUuid'] } : { userId: this.scopeUser, departmentUuid: v['departmentUuid'] };
    this.busy = true;
    this.api.post('hrm/user-scopes', body).subscribe({
      next: () => { this.busy = false; this.scopeOpen = false; this.loadScopes(); },
      error: err => { this.busy = false; this.scopeError = hrmError(err, this.labels.get('one.noSave')); }
    });
  }

  removeScope(s: any): void {
    this.api.delete(`hrm/user-scopes/${s.uuid}`).subscribe({
      next: () => this.loadScopes(),
      error: err => this.messages.add({ severity: 'error', summary: this.labels.get('hr.notDone'), detail: hrmError(err, this.labels.get('hr.noChange')), life: 8000 })
    });
  }
}
