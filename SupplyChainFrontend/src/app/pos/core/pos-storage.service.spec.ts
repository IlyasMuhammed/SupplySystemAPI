import { TestBed } from '@angular/core/testing';
import { PosStorage } from './pos-storage.service';

function fakeStorage(persisted: boolean, grant: boolean) {
    return { persisted: async () => persisted, persist: async () => grant, estimate: async () => ({ usage: 5 * 1048576, quota: 500 * 1048576 }) };
}
function withStorage(fake: unknown, run: () => Promise<void>): Promise<void> {
    const orig = Object.getOwnPropertyDescriptor(Navigator.prototype, 'storage');
    Object.defineProperty(navigator, 'storage', { value: fake, configurable: true });
    return run().finally(() => { delete (navigator as any).storage; if (orig) Object.defineProperty(Navigator.prototype, 'storage', orig); });
}

describe('PosStorage', () => {
    beforeEach(() => TestBed.resetTestingModule());

    it('reports persistent when already granted, with usage', async () => {
        await withStorage(fakeStorage(true, false), async () => {
            const s = TestBed.inject(PosStorage);
            expect(await s.protect()).toBe('persistent');
            expect(s.usedMb()).toBe(5);
            expect(s.quotaMb()).toBe(500);
        });
    });

    it('asks for persistence and reports persistent when the browser grants it', async () => {
        await withStorage(fakeStorage(false, true), async () => {
            expect(await TestBed.inject(PosStorage).protect()).toBe('persistent');
        });
    });

    it('reports best-effort when the browser refuses', async () => {
        await withStorage(fakeStorage(false, false), async () => {
            expect(await TestBed.inject(PosStorage).protect()).toBe('best-effort');
        });
    });

    it('reports unsupported when the browser has no storage manager', async () => {
        await withStorage({}, async () => {
            expect(await TestBed.inject(PosStorage).protect()).toBe('unsupported');
        });
    });
});
