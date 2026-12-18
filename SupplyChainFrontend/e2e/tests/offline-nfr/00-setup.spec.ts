import { test } from '@playwright/test';
import { buildOfSeed } from './data';

test('OF setup: products, services, credit customer', async () => {
    test.setTimeout(900_000);
    const s = await buildOfSeed();
    console.log('OF seed', Object.entries(s.products).map(([k, p]: any) => `${k}=${p.sku}`).join(' '), 'services', s.services.length);
});
