import { Component, EventEmitter, Input, Output } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { CalendarModule } from 'primeng/calendar';
import { LabelPipe } from '../../layout/labels/labels';
import type { LabelKey } from '../../layout/labels/labels.en';

type Span = 'all' | 'month' | 'last' | 'year';

/** The days a report covers: one press for the usual ones, or two dates. */
@Component({
  selector: 'sms-report-dates',
  standalone: true,
  imports: [CommonModule, FormsModule, CalendarModule, LabelPipe],
  template: `
    <button *ngFor="let s of spans" type="button" class="sf-chip" [class.on]="span === s.id" (click)="pick(s.id)">{{ s.label | label }}</button>
    <p-calendar [ngModel]="from" (ngModelChange)="set($event, to)" dateFormat="dd/mm/yy" [showIcon]="true" [showClear]="true" [placeholder]="'rep.fromDate' | label" styleClass="sx-date" appendTo="body"></p-calendar>
    <p-calendar [ngModel]="to" (ngModelChange)="set(from, $event)" dateFormat="dd/mm/yy" [showIcon]="true" [showClear]="true" [placeholder]="'rep.toDate' | label" styleClass="sx-date" appendTo="body"></p-calendar>`,
  styles: [':host { display: contents; }']
})
export class ReportDatesComponent {
  @Input() from: Date | null = null;
  @Input() to: Date | null = null;
  @Output() fromChange = new EventEmitter<Date | null>();
  @Output() toChange = new EventEmitter<Date | null>();
  @Output() changed = new EventEmitter<void>();

  readonly spans: { id: Span; label: LabelKey }[] = [
    { id: 'all', label: 'rep.allDays' }, { id: 'month', label: 'rep.thisMonth' }, { id: 'last', label: 'rep.lastMonth' }, { id: 'year', label: 'rep.thisYear' }
  ];

  /** The usual span the two dates come to, if they come to one. */
  get span(): Span | null {
    return this.spans.find(s => {
      const [a, b] = this.days(s.id);
      return a?.getTime() === this.from?.getTime() && b?.getTime() === this.to?.getTime();
    })?.id ?? null;
  }

  pick(span: Span) { this.set(...this.days(span)); }

  set(from: Date | null, to: Date | null) {
    this.from = from; this.to = to;
    this.fromChange.emit(from); this.toChange.emit(to); this.changed.emit();
  }

  private days(span: Span): [Date | null, Date | null] {
    const now = new Date(), y = now.getFullYear(), m = now.getMonth();
    switch (span) {
      case 'month': return [new Date(y, m, 1), new Date(y, m + 1, 0)];
      case 'last':  return [new Date(y, m - 1, 1), new Date(y, m, 0)];
      case 'year':  return [new Date(y, 0, 1), new Date(y, 11, 31)];
      default:      return [null, null];
    }
  }
}
