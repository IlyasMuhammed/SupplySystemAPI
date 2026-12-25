import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';

import { LabelPipe, Labels, TextPipe } from '../../../layout/labels/labels';
import { FLOW } from '../../../shared/flow';
import { STAFF_WORDS } from '../configs/self.config';
import { HrmApi } from '../core/hrm.api';
import { hrmError, hrmErrorCode, hrmLabel, hrmTone } from '../core/hrm.shared';

/** Self-service — your own HR record, read-only. Identity numbers stay masked here too; changing anything goes through HR. */
@Component({
  selector: 'app-hrm-my-profile',
  standalone: true,
  imports: [CommonModule, LabelPipe, TextPipe, ...FLOW],
  styleUrls: ['../../finance/gl/gl.scss', '../core/hrm.scss'],
  template: `
<sf-page [crumbs]="[('group.staff' | label), ('menu.myProfile' | label)]">
  <div class="sf-body" *ngIf="noEmployee || error">
    <div class="sf-card sf-empty" *ngIf="noEmployee" data-testid="no-employee">{{ 'me.none' | label }}</div>
    <div class="gl-note er" *ngIf="error" role="alert" data-testid="error"><i class="pi pi-exclamation-triangle"></i><div>{{ error }}</div></div>
  </div>
  <div class="sf-body sx sx2 st" *ngIf="e">
    <div class="sf-lr-head"><div><h1>{{ e.fullName }} <span class="sf-pill" [ngClass]="hrmTone(e.status)">{{ (words[e.status] || hrmLabel(e.status)) | say }}</span></h1>
      <div class="sf-sub">{{ 'me.sub' | label }}</div></div></div>
    <div class="sx-two st-two" data-testid="profile">
      <section class="sf-card"><div class="sf-ch"><h2>{{ 'me.job' | label }}</h2></div><div class="sf-kv"><span>{{ 'me.number' | label }}</span><span><span class="sf-mono">{{ e.employeeNumber }}</span></span><span>{{ 'emp.job' | label }}</span><span>{{ e.currentEmployment?.designationName || '—' }}</span><span>{{ 'emp.dept' | label }}</span><span>{{ e.currentEmployment?.departmentName || '—' }}</span><span>{{ 'emp.branch' | label }}</span><span>{{ e.currentEmployment?.branchName || '—' }}</span><span>{{ 'me.boss' | label }}</span><span>{{ e.currentEmployment?.managerName || '—' }}</span><span>{{ 'ef.joinedOn' | label }}</span><span>{{ e.joinDate ? (e.joinDate | date:'dd MMM yyyy') : '—' }}</span></div></section>
      <section class="sf-card"><div class="sf-ch"><h2>{{ 'me.reach' | label }}</h2></div><div class="sf-kv"><span>{{ 'ef.mobile' | label }}</span><span>{{ e.mobile || '—' }}</span><span>{{ 'ef.workEmail' | label }}</span><span>{{ e.workEmail || '—' }}</span><span>{{ 'me.email' | label }}</span><span>{{ e.personalEmail || '—' }}</span><span>{{ 'ef.addrNow' | label }}</span><span>{{ e.currentAddress?.line1 || '—' }} {{ e.currentAddress?.city || '' }}</span></div></section>
      <section class="sf-card"><div class="sf-ch"><h2>{{ 'me.id' | label }}</h2></div><div class="sf-kv"><span>{{ 'ef.cnicNo' | label }}</span><span class="hrm-masked">{{ e.cnicMasked || '—' }}</span><span>{{ 'ef.ntn' | label }}</span><span class="hrm-masked">{{ e.ntnMasked || '—' }}</span></div><p class="sf-mu sf-sm">{{ 'me.safe' | label }}</p></section>
    </div>
  </div>
</sf-page>`
})
export class MyProfileComponent implements OnInit {
  private readonly api = inject(HrmApi);
  readonly hrmLabel = hrmLabel;
  readonly hrmTone = hrmTone;
  readonly words = STAFF_WORDS;
  private readonly labels = inject(Labels);
  e: any = null;
  error = '';
  noEmployee = false;

  ngOnInit(): void {
    this.api.get<any>('hrm/employees/me').subscribe({
      next: e => { this.e = e; },
      error: err => { if (hrmErrorCode(err) === 'HRM_NO_EMPLOYEE') this.noEmployee = true; else this.error = hrmError(err, this.labels.get('me.noLoad')); }
    });
  }
}
