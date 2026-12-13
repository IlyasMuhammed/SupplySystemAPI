import { Component, EventEmitter, Input, OnInit, Output } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ButtonModule } from 'primeng/button';
import { DialogModule } from 'primeng/dialog';
import { DropdownModule } from 'primeng/dropdown';
import { IndustriesService } from '../../../services/industries.service';
import { IndustryChangeResult, OrganizationsService } from '../../../services/organizations.service';
import type { PlanApplyFeatureItem } from '../../../services/features-admin.service';

/** Super admin: change an organization's industry. The preview shows what would be added; nothing is ever removed. */
@Component({
  selector: 'app-industry-change',
  standalone: true,
  imports: [CommonModule, FormsModule, ButtonModule, DialogModule, DropdownModule],
  template: `
    <p-dialog header="Change industry" [visible]="true" (visibleChange)="closed.emit()" [modal]="true" [style]="{width:'460px'}">
      <p>Current industry: <b>{{ currentIndustry || '—' }}</b></p>
      <p-dropdown [options]="options" [ngModel]="industry" (ngModelChange)="choose($event)" optionLabel="label" optionValue="value"
                  placeholder="Select an industry" appendTo="body" [style]="{width:'100%'}" data-testid="industry-select"></p-dropdown>

      <p *ngIf="error" class="p-error" data-testid="industry-error">{{ error }}</p>

      <div *ngIf="preview" data-testid="industry-preview">
        <p *ngIf="preview.added.length">Will be licensed and switched on: <b>{{ names(preview.added) }}</b>.</p>
        <p *ngIf="!preview.added.length">No modules will be added.</p>
        <p *ngIf="preview.skipped.length">Not added:
          <ng-container *ngFor="let s of preview.skipped; let last = last">{{ s.featureName }} ({{ s.detail || s.reason }})<ng-container *ngIf="!last">, </ng-container></ng-container>
        </p>
        <small>No module is removed, and the default data is not run again.</small>
      </div>

      <ng-template pTemplate="footer">
        <p-button label="Cancel" severity="secondary" [text]="true" (onClick)="closed.emit()"></p-button>
        <p-button label="Change industry" icon="pi pi-check" [disabled]="!preview" [loading]="busy"
                  (onClick)="apply()" data-testid="industry-apply"></p-button>
      </ng-template>
    </p-dialog>
  `
})
export class IndustryChangeComponent implements OnInit {
  @Input() orgId = '';
  @Input() countryCode: string | null = null;
  @Input() currentIndustry: string | null = null;
  @Output() changed = new EventEmitter<void>();
  @Output() closed = new EventEmitter<void>();

  options: { label: string; value: string }[] = [];
  industry: string | null = null;
  preview: IndustryChangeResult | null = null;
  error = '';
  busy = false;

  constructor(private industries: IndustriesService, private organizations: OrganizationsService) {}

  ngOnInit() {
    // The country's industries; an organization without a country may take any active one.
    (this.countryCode ? this.industries.byCountry(this.countryCode) : this.industries.list()).subscribe({
      next: (res) => this.options = (res.result ?? []).filter(i => i.isActive).map(i => ({ label: i.name, value: i.code })),
      error: () => this.error = 'Failed to load the industries.'
    });
  }

  choose(code: string | null) {
    this.industry = code;
    this.preview = null;
    this.error = '';
    if (!code) return;
    this.organizations.previewIndustryChange(this.orgId, code).subscribe({
      next: (res) => { if (this.industry === code) this.preview = res.result ?? null; },
      error: (err) => { if (this.industry === code) this.error = err.error?.message || 'Failed to preview the change.'; }
    });
  }

  apply() {
    if (!this.industry || !this.preview) return;
    this.busy = true;
    this.organizations.changeIndustry(this.orgId, this.industry).subscribe({
      next: () => { this.busy = false; this.changed.emit(); },
      error: (err) => { this.busy = false; this.error = err.error?.message || 'Failed to change the industry.'; }
    });
  }

  names(items: PlanApplyFeatureItem[]): string {
    return items.map(i => i.featureName).join(', ');
  }
}
