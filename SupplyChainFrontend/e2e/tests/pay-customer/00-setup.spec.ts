import { test, expect } from '@playwright/test';
import { setupData } from './helpers';
test('setup PY data', async () => {
    const st = await setupData();
    expect(Object.keys(st.products).length).toBe(4);
    expect(Object.keys(st.customers).length).toBe(3);
});
