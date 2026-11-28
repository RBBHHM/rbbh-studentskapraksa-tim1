import { expect, test } from "@playwright/test";
import catalog from "../../scripts/performance/routes.json";
import { interactive } from "./readiness";

const headers = { "X-Fixture-Control": "true" };
const routes: Record<string, { path: string; fixtures?: string[] }> = catalog;

for (const [device, viewport] of [
  ["desktop", { width: 1440, height: 900 }],
  ["mobile", { width: 375, height: 812 }],
] as const) {
  test.describe(device, () => {
    test.use({ viewport });

    for (const [name, { path, fixtures = [] }] of Object.entries(routes)) {
      test(`${name} loads and fits the viewport`, async ({ page, request }) => {
        expect((await request.post("/__fixtures/reset", { headers })).status()).toBe(204);
        for (const action of fixtures) {
          expect((await request.post(`/__fixtures/${action}`, { headers })).status()).toBe(204);
        }
        const errors: string[] = [];
        page.on("pageerror", error => errors.push(error.message));

        const response = await page.goto(path);
        expect(response?.status()).toBe(200);
        await interactive(page);
        await expect(page).toHaveURL(new RegExp(`/${path.slice(1)}$`));
        const main = page.getByRole("main");
        await expect(main.getByRole("heading", { level: 1 })).toBeVisible();
        await expect(page).toHaveTitle(/\S/);
        expect(await page.evaluate(() =>
          document.documentElement.scrollWidth - document.documentElement.clientWidth)).toBeLessThanOrEqual(1);
        expect(errors).toEqual([]);
      });
    }
  });
}
