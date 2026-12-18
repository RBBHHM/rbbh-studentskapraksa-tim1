import { expect, test } from "@playwright/test";
import AxeBuilder from "@axe-core/playwright";
import { interactive } from "./readiness";
const headers = { "X-Fixture-Control": "true" };
const admin = (process.env.BROWSER_FIXTURE_ROLE ?? "FL") === "admin";
const routes = ["/app", "/app/profile", "/app/guide", "/app/notifications", ...(admin ? ["/app/admin/users", "/app/admin/period", "/app/admin/code-lists", "/app/admin/audit", "/app/capital", "/app/limits", "/app/legal-persons", "/app/physical-persons", "/app/reports"] : [])];
test.beforeEach(async ({ request }) => { expect((await request.post("/__fixtures/reset", { headers })).status()).toBe(204); });
for (const scheme of ["light", "dark"] as const) for (const route of routes) {
  test(`Axe finds no WCAG A/AA violations on ${route} in ${scheme} mode`, async ({ page }) => {
    await page.emulateMedia({ colorScheme: scheme });
    await page.goto(route); await interactive(page);
    await expect(page.locator("html")).toHaveAttribute("data-theme", scheme);
    const result = await new AxeBuilder({ page }).withTags(["wcag2a", "wcag2aa", "wcag21aa"]).analyze();
    expect(result.violations.map(item => `${item.id}: ${item.nodes.length}`)).toEqual([]);
  });
}
for (const scheme of ["light", "dark"] as const) for (const route of routes) {
  test(`keyboard Tab order has no trap and every stop shows a focus indicator on ${route} in ${scheme} mode`, async ({ page }) => {
    await page.emulateMedia({ colorScheme: scheme });
    await page.goto(route); await interactive(page);
    const seen = new Set<string>(); const hidden: string[] = [];
    for (let step = 0; step < 90; step++) {
      await page.keyboard.press("Tab");
      const stop = await page.evaluate(() => {
        const element = document.activeElement as HTMLElement | null;
        if (!element || element === document.body) return null;
        const style = getComputedStyle(element);
        const ring = (style.outlineStyle !== "none" && parseFloat(style.outlineWidth) > 0) || (style.boxShadow !== "none" && style.boxShadow !== "");
        const parentRing = element.closest("label, summary, [role=option], .registry-search, .role-catalog-search") ? (() => { const parent = getComputedStyle(element.closest("label, summary, [role=option], .registry-search, .role-catalog-search") as HTMLElement); return (parent.outlineStyle !== "none" && parseFloat(parent.outlineWidth) > 0) || parent.boxShadow !== "none"; })() : false;
        const box = element.getBoundingClientRect();
        return { id: `${element.tagName}|${element.id}|${element.getAttribute("href") ?? ""}|${(element.getAttribute("aria-label") ?? element.textContent ?? "").trim().slice(0, 30)}|${Math.round(box.x)}|${Math.round(box.y)}`, visible: ring || parentRing };
      });
      if (stop === null) continue; // end of document: the browser wraps to the top
      if (!stop.visible) hidden.push(stop.id);
      seen.add(stop.id);
    }
    expect(seen.size).toBeGreaterThan(3);
    expect(hidden).toEqual([]);
  });
}


// A text input receives focus-visible even when clicked. Only the composite
// wrapper should paint a focus indicator, including keyboard/high-contrast use.
for (const colorScheme of ["light", "dark"] as const) for (const forcedColors of ["none", "active"] as const) {
  test(`composite search has exactly one focus ring (${colorScheme}, ${forcedColors})`, async ({ page }) => {
    await page.emulateMedia({ colorScheme, forcedColors });
    await page.goto("/app/physical-persons"); await interactive(page);
    const search = page.locator("#physical-search");
    await search.click();
    await search.pressSequentially("test");
    await expect(search).toBeFocused();
    await expect(search).toHaveCSS("outline-style", "none");
    await expect(search).toHaveCSS("box-shadow", "none");
    await expect(search.locator("..")).toHaveCSS("outline-style", "solid");
    await search.blur();
    if (admin) {
      await page.goto("/app/admin/role-catalog"); await interactive(page);
      const roleSearch = page.locator("#rolecatalog-search");
      await roleSearch.click();
      await roleSearch.pressSequentially("test");
      await expect(roleSearch).toHaveCSS("outline-style", "none");
      await expect(roleSearch.locator("..")).toHaveCSS("outline-style", "solid");
    }
  });
}

test("compact published desktop density scales the entire portal without changing mobile scale", async ({ page }) => {
  await page.goto("/app"); await interactive(page);
  const html = page.locator("html");
  await expect(html).toHaveAttribute("data-display-density", "standard");
  const header = page.locator(".app-header__bar");
  const standardHeight = (await header.boundingBox())!.height;
  // Exercise the exact server-emitted UAT attribute without live UAT credentials.
  await html.evaluate(node => node.setAttribute("data-display-density", "compact"));
  await expect.poll(async () => (await header.boundingBox())!.height / standardHeight).toBeCloseTo(.8, 1);
  await expect.poll(() => page.evaluate(() => document.documentElement.getBoundingClientRect().width <= window.innerWidth + 1)).toBe(true);
  // CSS zoom must not shorten the sidebar's physical viewport height.
  await expect.poll(async () => Math.abs((await page.locator(".app-aside").boundingBox())!.y +
    (await page.locator(".app-aside").boundingBox())!.height - await page.evaluate(() => window.innerHeight))).toBeLessThan(2);
  await page.setViewportSize({ width: 390, height: 844 });
  await expect(html).toHaveCSS("zoom", "1");
});
