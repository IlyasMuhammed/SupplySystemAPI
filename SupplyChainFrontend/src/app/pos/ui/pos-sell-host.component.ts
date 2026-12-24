import { Component, OnDestroy, computed, inject, signal } from '@angular/core';
import { PosState } from '../core/pos-state.service';
import { PosCounterComponent } from './pos-counter.component';
import { PosSellComponent } from './pos-sell.component';

/** A pharmacy on a computer screen sells from the counter screen; every other business, and phones and tablets, from the tiles. */
@Component({
    selector: 'pos-sell-host',
    standalone: true,
    imports: [PosCounterComponent, PosSellComponent],
    styles: [':host { display: block; height: 100%; }'],
    template: `@if (counter()) { <pos-counter></pos-counter> } @else { <pos-sell></pos-sell> }`
})
export class PosSellHostComponent implements OnDestroy {
    private readonly state = inject(PosState);
    private readonly media = window.matchMedia('(min-width: 1024px)');
    private readonly wide = signal(this.media.matches);
    private readonly onChange = (e: MediaQueryListEvent) => this.wide.set(e.matches);

    readonly counter = computed(() => this.wide() && !!this.state.enabledModules()?.includes('MODULE_PHARMACY'));

    constructor() {
        this.media.addEventListener('change', this.onChange);
    }

    ngOnDestroy(): void {
        this.media.removeEventListener('change', this.onChange);
    }
}
