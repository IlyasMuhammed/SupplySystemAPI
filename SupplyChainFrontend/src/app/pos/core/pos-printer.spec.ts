import { TestBed } from '@angular/core/testing';
import { PosPrinter } from './pos-printer.service';

describe('PosPrinter', () => {
    let printed = 0;
    beforeEach(() => {
        localStorage.removeItem('sms-pos.print');
        printed = 0;
        spyOn(window, 'print').and.callFake(() => { printed++; });
        history.replaceState(null, '');
        TestBed.resetTestingModule();
    });

    it('is off by default and prints nothing for a just-completed sale', () => {
        const p = TestBed.inject(PosPrinter);
        history.replaceState({ justCompleted: true }, '');
        expect(p.autoPrintIfJustCompleted()).toBeFalse();
        expect(printed).toBe(0);
    });

    it('prints once for a just-completed sale when on, and never again on reload', () => {
        const p = TestBed.inject(PosPrinter);
        p.setAuto(true);
        history.replaceState({ justCompleted: true }, '');
        expect(p.autoPrintIfJustCompleted()).toBeTrue();
        expect(printed).toBe(1);
        expect(p.autoPrintIfJustCompleted()).toBeFalse();
        expect(printed).toBe(1);
    });

    it('does not print a receipt opened from history (no justCompleted flag)', () => {
        const p = TestBed.inject(PosPrinter);
        p.setAuto(true);
        expect(p.autoPrintIfJustCompleted()).toBeFalse();
        expect(printed).toBe(0);
    });

    it('prints the chosen number of copies (1 to 3) and remembers the choice on this device', () => {
        const p = TestBed.inject(PosPrinter);
        p.setAuto(true);
        p.setCopies(2);
        history.replaceState({ justCompleted: true }, '');
        p.autoPrintIfJustCompleted();
        expect(printed).toBe(2);
        p.setCopies(9);
        expect(p.copies()).toBe(3);
        TestBed.resetTestingModule();
        const again = TestBed.inject(PosPrinter);
        expect(again.auto()).toBeTrue();
        expect(again.copies()).toBe(3);
    });
});
