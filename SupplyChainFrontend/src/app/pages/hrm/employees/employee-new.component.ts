import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { Router, RouterModule } from '@angular/router';
import { ButtonModule } from 'primeng/button';

import { LabelPipe, Labels } from '../../../layout/labels/labels';
import type { LabelKey } from '../../../layout/labels/labels.en';
import { FLOW } from '../../../shared/flow';
import { HrmApi } from '../core/hrm.api';
import { Field, HrmFormComponent, cleanBody, formDefaults, formProblem, lookupsOf } from '../core/hrm-form.component';
import { HrmLookups } from '../core/hrm-lookups.service';
import { HRM_ROUTE } from '../core/hrm.nav';
import { hrmError } from '../core/hrm.shared';
import { HIRE_FIELDS, IDENTITY_FIELDS, PERSONAL_FIELDS, formToEmployee } from './employee.fields';

/** Task 080 (create half) — the personal data and the hire record in one go; bank and documents follow on the record once it exists. */
@Component({
  selector: 'app-hrm-employee-new',
  standalone: true,
  imports: [CommonModule, RouterModule, ButtonModule, HrmFormComponent, LabelPipe, ...FLOW],
  providers: [HrmLookups],
  styleUrls: ['../../finance/gl/gl.scss', '../core/hrm.scss'],
  template: `
<sf-page [crumbs]="[('group.staff' | label), ('menu.employees' | label), ('emp.new' | label)]">
  <div class="sf-body sx sx2 st">
    <div class="sf-lr-head"><div><h1>{{ 'emp.new' | label }}</h1><div class="sf-sub">{{ 'hire.sub' | label }}</div></div>
      <div class="sx-act"><a class="p-button p-button-text" [routerLink]="back">{{ 'hr.cancel' | label }}</a><p-button [label]="'hire.save' | label" icon="pi pi-check" [loading]="busy" [disabled]="busy" (onClick)="save()" data-testid="save"></p-button></div></div>
    <div class="gl-note er" *ngIf="error" role="alert" data-testid="error"><i class="pi pi-exclamation-triangle"></i><div>{{ error }}</div></div>
    <ng-container *ngIf="ready">
      <section class="sf-card"><div class="sf-ch"><h2>{{ 'hire.main' | label }}</h2></div><hrm-form [fields]="main" [values]="values" [lookups]="lookups" idPrefix="m"></hrm-form></section>
      <section class="sf-card st-more" *ngFor="let b of boxes"><button type="button" (click)="b.open = !b.open" [attr.aria-expanded]="b.open"><i class="pi" [ngClass]="b.open ? 'pi-chevron-down' : 'pi-chevron-right'"></i><strong>{{ b.title | label }}</strong><span class="sf-mu">{{ b.about | label }}</span></button>
        <hrm-form *ngIf="b.open" [fields]="b.fields" [values]="values" [lookups]="lookups" [idPrefix]="b.id"></hrm-form></section>
    </ng-container>
  </div>
</sf-page>`
})
export class EmployeeNewComponent implements OnInit {
  private readonly api = inject(HrmApi);
  private readonly router = inject(Router);
  private readonly labels = inject(Labels);
  readonly lookups = inject(HrmLookups);

  private static readonly ALL = [...PERSONAL_FIELDS, ...IDENTITY_FIELDS, ...HIRE_FIELDS];
  private static pick(keys: string): Field[] { return keys.split(' ').map(k => EmployeeNewComponent.ALL.find(f => f.key === k)!); }
  readonly main = EmployeeNewComponent.pick('firstName lastName mobile designationUuid departmentUuid branchUuid status effectiveFrom employmentType');
  readonly boxes: { id: string; title: LabelKey; about: LabelKey; fields: Field[]; open: boolean }[] = [
    { id: 'j', title: 'hire.job', about: 'hire.jobText', fields: EmployeeNewComponent.pick('joinDate managerUuid gradeUuid shiftUuid costCenterUuid probationEndDate contractEndDate noticePeriodDays payrollGroup userId'), open: false },
    { id: 'p', title: 'hire.person', about: 'hire.personText', fields: EmployeeNewComponent.pick('fatherOrHusbandName dateOfBirth gender maritalStatus nationality workEmail personalEmail phone notes'), open: false },
    { id: 'i', title: 'hire.id', about: 'hire.idText', fields: IDENTITY_FIELDS, open: false },
    { id: 'a', title: 'hire.addr', about: 'hire.addrText', fields: PERSONAL_FIELDS.filter(f => /^(current|permanent)/.test(f.key) || f.key === 'emergencyContacts'), open: false }
  ];
  readonly back = `${HRM_ROUTE}/employees`;
  values: Record<string, any> = formDefaults([...PERSONAL_FIELDS, ...IDENTITY_FIELDS, ...HIRE_FIELDS]);
  ready = false;
  busy = false;
  error = '';

  ngOnInit(): void { this.lookups.need(lookupsOf([...PERSONAL_FIELDS, ...HIRE_FIELDS])).subscribe(() => { this.ready = true; }); }

  save(): void {
    const all = [...PERSONAL_FIELDS, ...IDENTITY_FIELDS, ...HIRE_FIELDS];
    this.error = formProblem(all, this.values, (t, v) => this.labels.text(t, v)) ?? '';
    if (this.error) {
      // What is missing may be in a closed box: open the box that holds it.
      for (const b of this.boxes) if (formProblem(b.fields, this.values)) b.open = true;
      return;
    }
    const v = cleanBody(all, this.values);
    const { status: _s, ...employment } = Object.fromEntries(HIRE_FIELDS.map(f => [f.key, v[f.key]]));
    const body = { ...formToEmployee(v), status: v['status'], employment: { ...employment, changeReason: 'Hire' } };
    this.busy = true;
    this.api.post<any>('hrm/employees', body).subscribe({
      next: e => { this.busy = false; this.router.navigate([this.back, e.uuid]); },
      error: err => { this.busy = false; this.error = hrmError(err, this.labels.get('hire.failed')); }
    });
  }
}
