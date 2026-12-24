import { Directive, ElementRef, HostListener, inject } from '@angular/core';

/** <input smsSearchKey>: F2 anywhere on the page goes to this box, with its text selected. */
@Directive({ selector: 'input[smsSearchKey]', standalone: true })
export class SearchKeyDirective {
    private readonly box: ElementRef<HTMLInputElement> = inject(ElementRef);

    @HostListener('document:keydown.f2', ['$event'])
    go(event: Event): void {
        event.preventDefault();
        this.box.nativeElement.focus();
        this.box.nativeElement.select();
    }
}
