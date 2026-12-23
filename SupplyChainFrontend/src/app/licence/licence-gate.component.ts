import { HttpBackend, HttpClient, HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, HostListener, OnDestroy, OnInit, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router } from '@angular/router';
import { filter, firstValueFrom, map } from 'rxjs';
import { environment } from '../../environments/environment';

export interface LicenceStatus {
    state: 'Active' | 'Grace' | 'Expired' | 'NotActivated' | 'WrongComputer' | 'ClockTurnedBack';
    message: string;
    computerCode: string;
    pharmacy?: string | null;
    expires?: string | null;
    daysLeft?: number | null;
    warn: boolean;
}

const CHECK_EVERY_MS = 5 * 60_000;

/**
 * The licence screen of the pharmacy's own-computer package. It covers the app until this computer has a licence, and shows a
 * bar when the end date is near or past. The server enforces the licence by itself (LicenceCheck.cs); this only explains it.
 */
@Component({
    selector: 'app-licence-gate',
    standalone: true,
    changeDetection: ChangeDetectionStrategy.OnPush,
    template: `
        @if (status(); as s) {
            @if (covered()) {
                <div class="cover" role="dialog" aria-modal="true" aria-labelledby="licence-title" data-testid="licence-screen">
                    <div class="card">
                        <h1 id="licence-title">{{ title() }}</h1>
                        <p>{{ s.message }}</p>
                        @if (s.state !== 'ClockTurnedBack') {
                            <h2>1. Send us this computer code</h2>
                            <code data-testid="licence-code">{{ s.computerCode }}</code>
                            <button type="button" (click)="copy(s.computerCode)">{{ copied() ? 'Copied' : 'Copy code' }}</button>
                            <h2>2. Load the licence file we send back</h2>
                        } @else {
                            <h2>If the date is already right, load a new licence file from us</h2>
                        }
                        <input #file type="file" accept=".lic" hidden (change)="load(file)" data-testid="licence-file" />
                        <button type="button" class="main" [disabled]="busy()" (click)="file.click()">{{ busy() ? 'Checking...' : 'Load licence' }}</button>
                        @if (problem()) {
                            <p class="problem" role="alert" data-testid="licence-problem">{{ problem() }}</p>
                        }
                        @if (canClose()) {
                            <button type="button" class="link" (click)="opened.set(false)">Back to SMS</button>
                        }
                    </div>
                </div>
            } @else if (s.warn || s.state === 'Expired') {
                <div class="bar" [class.ended]="s.state !== 'Active'" role="status" data-testid="licence-bar">
                    <span>{{ s.message }}</span>
                    <button type="button" (click)="opened.set(true)">Renew</button>
                </div>
            }
        }
    `,
    styles: `
        .cover { position: fixed; inset: 0; z-index: 100000; overflow: auto; display: grid; place-items: center; padding: 1rem; background: #0f172a; }
        .card { width: min(34rem, 100%); padding: 2rem; border-radius: 12px; background: #fff; color: #1e293b; font-size: 1rem; line-height: 1.5; }
        h1 { margin: 0 0 0.5rem; font-size: 1.5rem; color: inherit; }
        h2 { margin: 1.5rem 0 0.5rem; font-size: 1rem; color: inherit; }
        p { margin: 0; }
        code { display: block; padding: 0.75rem; margin-bottom: 0.5rem; border-radius: 8px; background: #f1f5f9; color: #0f172a; font-size: 1rem; overflow-wrap: anywhere; user-select: all; }
        button { padding: 0.6rem 1.1rem; border: 1px solid #94a3b8; border-radius: 8px; background: #fff; color: #1e293b; font: inherit; cursor: pointer; }
        button:focus-visible { outline: 3px solid #60a5fa; outline-offset: 2px; }
        button.main { border-color: #1d4ed8; background: #1d4ed8; color: #fff; }
        button.link { display: block; margin-top: 1.25rem; padding: 0; border: 0; color: #1d4ed8; text-decoration: underline; }
        .problem { margin-top: 1rem; color: #b91c1c; font-weight: 600; }
        .bar { position: fixed; left: 50%; bottom: 1rem; transform: translateX(-50%); z-index: 99999; display: flex; align-items: center; gap: 1rem; max-width: calc(100vw - 2rem); padding: 0.6rem 1rem; border-radius: 10px; background: #fef3c7; color: #78350f; box-shadow: 0 4px 16px rgb(0 0 0 / 0.25); }
        .bar.ended { background: #fee2e2; color: #7f1d1d; }
        .bar button { padding: 0.3rem 0.8rem; }
    `
})
export class LicenceGateComponent implements OnInit, OnDestroy {
    // Without the portal's interceptors: this runs before anyone has signed in.
    private readonly http = new HttpClient(inject(HttpBackend));
    private readonly router = inject(Router);
    private readonly url = toSignal(this.router.events.pipe(filter((e): e is NavigationEnd => e instanceof NavigationEnd), map((e) => e.urlAfterRedirects)), { initialValue: this.router.url });
    private timer?: ReturnType<typeof setInterval>;

    readonly status = signal<LicenceStatus | null>(null);
    readonly opened = signal(false);
    readonly busy = signal(false);
    readonly copied = signal(false);
    readonly problem = signal('');

    /** After the end date records can still be seen, but the till must not take sales that the server would refuse. */
    private readonly blocked = computed(() => {
        const s = this.status()?.state;
        return s === 'NotActivated' || s === 'WrongComputer' || s === 'ClockTurnedBack' || (s === 'Expired' && /^\/pos(\/|\?|$)/.test(this.url()));
    });
    readonly covered = computed(() => this.blocked() || this.opened());
    readonly canClose = computed(() => !this.blocked());
    readonly title = computed(() => {
        switch (this.status()?.state) {
            case 'NotActivated': return 'Activate SMS on this computer';
            case 'WrongComputer': return 'This licence is for another computer';
            case 'ClockTurnedBack': return 'Check the date of this computer';
            case 'Active': return 'Renew your licence';
            default: return 'Your licence has ended';
        }
    });

    ngOnInit(): void {
        void this.check();
        this.timer = setInterval(() => void this.check(), CHECK_EVERY_MS);
    }

    ngOnDestroy(): void {
        clearInterval(this.timer);
    }

    @HostListener('window:focus')
    async check(): Promise<void> {
        try {
            const r = await firstValueFrom(this.http.get<{ result: LicenceStatus }>(`${environment.apiUrl}/licence/status`));
            this.status.set(r.result);
        } catch {
            /* SMS is starting or stopped: keep the last answer; the server decides anyway */
        }
    }

    async copy(code: string): Promise<void> {
        try {
            await navigator.clipboard.writeText(code);
            this.copied.set(true);
        } catch {
            this.problem.set('The code could not be copied. Select it with the mouse and press Ctrl+C.');
        }
    }

    async load(input: HTMLInputElement): Promise<void> {
        const file = input.files?.[0];
        input.value = '';
        if (!file) return;
        this.busy.set(true);
        this.problem.set('');
        try {
            const licence = file.size > 20_000 ? '' : await file.text();
            const r = await firstValueFrom(this.http.post<{ result: LicenceStatus }>(`${environment.apiUrl}/licence/activate`, { licence }));
            this.status.set(r.result);
            this.opened.set(false);
        } catch (e) {
            this.problem.set((e instanceof HttpErrorResponse && e.error?.message) || 'SMS did not answer. Wait a minute and try again.');
        } finally {
            this.busy.set(false);
        }
    }
}
