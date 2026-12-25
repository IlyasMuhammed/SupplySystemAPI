import { Component, ElementRef, OnDestroy, OnInit, ViewChild, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FLOW } from '../../../shared/flow';
import { ActivatedRoute, Router, RouterModule } from '@angular/router';
import { TooltipModule } from 'primeng/tooltip';
import { Subscription } from 'rxjs';

import { LabelPipe, Labels } from '../../../layout/labels/labels';
import { AuthService } from '../../service/auth.service';
import { REPORT_GROUPS, ReportDef, SALES_REPORTS, findReport } from './sales-report-definitions';
import { SalesReportPanelComponent } from './sales-report-panel/sales-report-panel.component';

const BASE = '/portal/pages/reports/sales-reports';

/** The sales reports (A29 §15) in one place: pick a report, filter it, read its tables and charts, download it. */
@Component({
  selector: 'app-sales-reports',
  standalone: true,
  imports: [CommonModule, RouterModule, TooltipModule, SalesReportPanelComponent, LabelPipe, ...FLOW],
  templateUrl: './sales-reports.component.html',
  styleUrls: ['./sales-reports.component.scss']
})
export class SalesReportsComponent implements OnInit, OnDestroy {
  @ViewChild('panelAnchor') panelAnchor?: ElementRef<HTMLElement>;

  private readonly labels = inject(Labels);

  reports = SALES_REPORTS;
  readonly groups = REPORT_GROUPS.map(g => ({ title: g.title, reports: g.keys.map(k => findReport(k)!) }));

  /** The report showing: the one in the address, if this user may see it, or the first they may see when the address names none. */
  selected: ReportDef | null = null;
  /** The report in the address, when this user may not see it. */
  denied: ReportDef | null = null;
  /** What the address named, when there is no such report. */
  unknownKey: string | null = null;

  private params?: Subscription;

  constructor(private route: ActivatedRoute, private router: Router, public authService: AuthService) {}

  ngOnInit() {
    // The route is reused when one report gives way to another, so follow the address, not a snapshot of it.
    this.params = this.route.paramMap.subscribe(params => this.show(params.get('report')));
  }

  ngOnDestroy() {
    this.params?.unsubscribe();
  }

  private show(key: string | null) {
    this.selected = null;
    this.denied = null;
    this.unknownKey = null;
    if (!key) {
      this.selected = this.groups.flatMap(g => g.reports).find(r => this.canView(r)) ?? null;
      return;
    }

    const report = findReport(key);
    if (!report) this.unknownKey = key;
    else if (this.canView(report)) this.selected = report;
    else this.denied = report;
  }

  /** The reports themselves, and the books this one is made of: a report must not hand out what the books withhold. */
  canView(report: ReportDef): boolean {
    return report.viewPermissions.every(p => this.authService.hasPermission(p));
  }

  /** What this user is missing to see the report. */
  missing(report: ReportDef): string[] {
    return report.viewPermissions.filter(p => !this.authService.hasPermission(p));
  }

  showing(report: ReportDef): boolean { return this.selected?.key === report.key || this.denied?.key === report.key; }

  get availableCount(): number {
    return this.reports.filter(r => this.canView(r)).length;
  }

  open(report: ReportDef) {
    if (!this.canView(report)) return;
    this.router.navigate([BASE, report.key]).then(() => {
      // On a phone the list is above the report, which can be off the bottom of the screen.
      this.panelAnchor?.nativeElement.scrollIntoView?.({ behavior: 'smooth', block: 'start' });
    });
  }

  lockedHint(report: ReportDef): string {
    return this.labels.get('report.needs', { codes: this.missing(report).join(', ') });
  }
}
