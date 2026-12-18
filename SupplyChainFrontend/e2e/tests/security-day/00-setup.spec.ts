import { test, expect } from '@playwright/test';
import { batchesOf, ensureSetup, hasState, state } from './se';

test('SE setup: products, stock and batches exist', async () => {
    test.setTimeout(900_000);
    if (!hasState()) await ensureSetup();
    const s = state();
    expect(Object.keys(s.products).length).toBe(10);
    const b = await batchesOf(s.products.SE5.productUuid);
    console.log('SE5 batches', JSON.stringify(b));
    expect(b.length).toBeGreaterThanOrEqual(2);
});
