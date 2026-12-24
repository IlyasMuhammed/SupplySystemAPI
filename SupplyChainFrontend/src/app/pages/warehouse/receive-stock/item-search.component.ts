import { Component, ElementRef, EventEmitter, Input, OnDestroy, Output, inject, signal, viewChild } from '@angular/core';
import { InputTextModule } from 'primeng/inputtext';
import { Observable, Subject, catchError, debounceTime, of, switchMap } from 'rxjs';
import { LabelPipe } from '../../../layout/labels/labels';
import type { LabelKey } from '../../../layout/labels/labels.en';
import { ReceiveItem, ReceiveStockService } from '../../../services/receive-stock.service';

export type FoundItem = Pick<ReceiveItem, 'variantUuid' | 'name' | 'packSize' | 'unit'>;

/** One box for a scanner and for typing: Enter takes the highlighted match (the first, until another is chosen), or is a scan when no list is open. */
@Component({
  selector: 'app-item-search',
  standalone: true,
  imports: [InputTextModule, LabelPipe],
  template: `
<span class="box">
  <input #box pInputText autocomplete="off" role="combobox" aria-autocomplete="list" [attr.aria-expanded]="open()" aria-controls="item-list"
         [attr.aria-activedescendant]="active() >= 0 ? 'item-' + active() : null" [attr.aria-label]="'receive.add' | label"
         [placeholder]="scan ? ('receive.addHint' | label) : ''" (input)="typed()" (keydown)="key($event)" (blur)="open.set(false)" data-testid="item-search" />
  @if (open()) {
    <ul id="item-list" role="listbox">
      @for (i of found(); track i.variantUuid; let n = $index) {
        <li role="option" [id]="'item-' + n" [attr.aria-selected]="n === active()" [class.on]="n === active()" (mousedown)="$event.preventDefault(); choose(i)">
          <strong>{{ i.name }}</strong><span>{{ i.packSize }} {{ i.unit }}</span>
        </li>
      } @empty {
        <li class="none">{{ 'receive.nothingFound' | label: { text: text() } }}
          @if (scan) { <button type="button" (mousedown)="$event.preventDefault(); create()" data-testid="add-new">{{ newLabel | label }}</button> }</li>
      }
    </ul>
  }
</span>`,
  styles: [`
.box { position: relative; display: block; font-weight: 400; }
input { width: 100%; min-height: 40px; }
ul { position: absolute; z-index: 30; left: 0; right: 0; top: calc(100% + 4px); margin: 0; padding: 4px; list-style: none; max-height: 320px; overflow: auto; background: var(--sms-surface); border: 1px solid var(--sms-border); border-radius: 8px; box-shadow: 0 8px 24px rgb(0 0 0 / .14); }
li { display: flex; justify-content: space-between; gap: 16px; padding: 10px 12px; border-radius: 6px; cursor: pointer; }
li.on, li:hover:not(.none) { background: var(--sms-primary-soft); }
li span, .none { color: var(--sms-text-muted); } .none { cursor: default; }
strong { font-weight: 600; }
button { border: 0; background: none; color: var(--sms-primary-text); font: inherit; font-weight: 600; cursor: pointer; }
`]
})
export class ItemSearchComponent implements OnDestroy {
  /** Off: only choosing from the list. */
  @Input() scan = true;
  /** Where the items come from: receiving's own search, unless the page brings another. */
  @Input() source?: (term: string) => Observable<FoundItem[]>;
  /** What the "nothing found" link offers. */
  @Input() newLabel: LabelKey = 'receive.addNew';
  @Output() readonly chosen = new EventEmitter<any>();
  /** Enter on a text the list has no choice for: a barcode, most likely. */
  @Output() readonly scanned = new EventEmitter<string>();
  @Output() readonly createNew = new EventEmitter<string>();

  private readonly api = inject(ReceiveStockService);
  private readonly box = viewChild.required<ElementRef<HTMLInputElement>>('box');
  private readonly terms = new Subject<string>();
  readonly open = signal(false);
  readonly found = signal<FoundItem[]>([]);
  readonly active = signal(-1);
  readonly text = signal('');

  // An empty term cancels a search still on its way, so a scan is never followed by a late list.
  private readonly searching = this.terms.pipe(debounceTime(200), switchMap((t) => (t.length < 2 ? of(null) : (this.source?.(t) ?? this.api.search(t)).pipe(catchError(() => of(null)))))).subscribe((r) => {
    if (!r || !this.box().nativeElement.value.trim()) return;
    this.found.set(r);
    this.active.set(r.length ? 0 : -1);
    this.open.set(true);
  });

  ngOnDestroy(): void { this.searching.unsubscribe(); }
  focus(): void { this.box().nativeElement.focus(); }

  typed(): void {
    this.text.set(this.box().nativeElement.value.trim());
    this.open.set(false);
    this.active.set(-1);
    this.terms.next(this.text());
  }

  key(e: KeyboardEvent): void {
    const list = this.found();
    if ((e.key === 'ArrowDown' || e.key === 'ArrowUp') && this.open() && list.length) {
      e.preventDefault();
      this.active.set((this.active() + (e.key === 'ArrowDown' ? 1 : -1) + list.length) % list.length);
    } else if (e.key === 'Escape' && this.open()) {
      e.stopPropagation();
      this.open.set(false);
    } else if (e.key === 'Enter') {
      e.preventDefault();
      const text = this.box().nativeElement.value.trim();
      if (this.open() && this.active() >= 0) this.choose(list[this.active()]);
      else if (text && this.scan) { this.clear(); this.scanned.emit(text); }
    }
  }

  choose(item: FoundItem): void { this.clear(); this.chosen.emit(item); }
  create(): void { const text = this.text(); this.clear(); this.createNew.emit(text); }

  private clear(): void {
    this.box().nativeElement.value = '';
    this.open.set(false);
    this.found.set([]);
    this.terms.next('');
  }
}
