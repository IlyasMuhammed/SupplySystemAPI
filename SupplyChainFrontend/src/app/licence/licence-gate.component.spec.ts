import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { LicenceGateComponent, LicenceStatus } from './licence-gate.component';

@Component({ standalone: true, template: '' })
class Blank {}

describe('LicenceGateComponent', () => {
    let f: ComponentFixture<LicenceGateComponent>;
    let http: HttpTestingController;
    const q = (id: string) => (f.nativeElement as HTMLElement).querySelector<HTMLElement>(`[data-testid="${id}"]`);
    const base: LicenceStatus = { state: 'NotActivated', message: 'SMS needs a licence.', computerCode: 'ABCDEFG-HIJKLMN', warn: false };
    const settle = async () => {
        await new Promise((r) => setTimeout(r, 50)); // reading a file takes real time
        f.detectChanges();
    };
    const answer = async (s: Partial<LicenceStatus>) => {
        http.expectOne((r) => r.url.endsWith('/licence/status')).flush({ result: { ...base, ...s } });
        await settle();
    };

    beforeEach(() => {
        TestBed.configureTestingModule({
            imports: [LicenceGateComponent],
            providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([{ path: '**', component: Blank }])]
        });
        f = TestBed.createComponent(LicenceGateComponent);
        http = TestBed.inject(HttpTestingController);
        f.detectChanges();
    });

    const choose = (text: string) => {
        const files = new DataTransfer();
        files.items.add(new File([text], 'shop.lic'));
        const input = q('licence-file') as HTMLInputElement;
        input.files = files.files;
        return f.componentInstance.load(input);
    };

    it('covers SMS and shows the computer code until there is a licence', async () => {
        await answer({});
        expect(q('licence-screen')).not.toBeNull();
        expect(q('licence-code')!.textContent).toContain('ABCDEFG-HIJKLMN');
        expect(q('licence-screen')!.textContent).not.toContain('Back to SMS');
    });

    it('opens SMS when the file is accepted', async () => {
        await answer({});
        const loading = choose('payload.signature');
        await settle();
        const req = http.expectOne((r) => r.url.endsWith('/licence/activate'));
        expect(req.request.body).toEqual({ licence: 'payload.signature' });
        req.flush({ result: { ...base, state: 'Active', daysLeft: 365 } });
        await loading;
        f.detectChanges();
        expect(q('licence-screen')).toBeNull();
        expect(q('licence-bar')).toBeNull();
    });

    it('says why a file is refused and stays closed', async () => {
        await answer({});
        const loading = choose('x');
        await settle();
        http.expectOne((r) => r.url.endsWith('/licence/activate')).flush({ message: 'This licence is for another computer.' }, { status: 400, statusText: 'Bad Request' });
        await loading;
        f.detectChanges();
        expect(q('licence-problem')!.textContent).toContain('another computer');
        expect(q('licence-screen')).not.toBeNull();
    });

    it('shows a bar near the end date', async () => {
        await answer({ state: 'Active', warn: true, daysLeft: 12, message: 'Your SMS licence ends on 04 Jan 2028.' });
        expect(q('licence-screen')).toBeNull();
        expect(q('licence-bar')!.textContent).toContain('04 Jan 2028');
    });

    it('after the end lets records be seen but closes the till', async () => {
        await answer({ state: 'Expired', message: 'Ended.' });
        expect(q('licence-screen')).toBeNull();
        expect(q('licence-bar')).not.toBeNull();
        await TestBed.inject(Router).navigateByUrl('/pos/sell');
        f.detectChanges();
        expect(q('licence-screen')).not.toBeNull();
    });
});
