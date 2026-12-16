import { expect, test, type Page, type Locator } from "@playwright/test";
import AxeBuilder from "@axe-core/playwright";
import { interactive, chooseLanguage } from "./readiness";
import { readFile } from "node:fs/promises";

const headers = { "X-Fixture-Control": "true" };
test.beforeEach(async ({ request }) => { expect((await request.post("/__fixtures/reset", { headers })).status()).toBe(204); });
async function open(page: Page) { await page.goto("/app/capital"); await interactive(page); }
async function fill(dialog: Locator, regulatory = "123.45", core = "0", supplementary = "67.89", date = "2099-12-31") {
  await dialog.getByLabel("Regulatorni kapital", { exact: false }).fill(regulatory);
  await dialog.getByLabel("Osnovni kapital", { exact: false }).fill(core);
  await dialog.getByLabel("Dopunski kapital", { exact: false }).fill(supplementary);
  await dialog.getByLabel("Vrijedi do", { exact: false }).fill(date);
}

test("locked period disables capital editing without a mutation and export stays available", async ({ page, request }) => {
  expect((await request.post("/__fixtures/lock", { headers })).status()).toBe(204); await open(page);
  await expect(page.getByRole("button", { name: "Novi kapital", exact: true })).toBeDisabled();
  await expect(page.getByText("Period je zaključan. Izmjene nisu dozvoljene.", { exact: true })).toBeVisible();
  await expect(page.getByRole("button", { name: "Izvezi Excel", exact: true })).toBeEnabled();
  expect(await (await request.get("/__fixtures/capital", { headers })).json()).toEqual([]);
  expect((await (await request.get("/__fixtures/counts", { headers })).json()).audit).toBe(0);
});
test("unknown period status fails closed for capital editing and refresh recovers", async ({ page, request }) => {
  await request.post("/__fixtures/period-unavailable", { headers }); await open(page);
  await expect(page.getByRole("button", { name: "Novi kapital", exact: true })).toBeDisabled();
  await expect(page.getByText(/Stanje perioda trenutno nije dostupno/)).toBeVisible();
  await request.post("/__fixtures/period-available", { headers }); await page.reload(); await interactive(page);
  await expect(page.getByRole("button", { name: "Novi kapital", exact: true })).toBeEnabled();
});
test("a period locked after opening the capital editor is still rejected by backend", async ({ page, request }) => {
  await open(page); await page.getByRole("button", { name: "Novi kapital", exact: true }).click();
  const dialog = page.getByRole("dialog"); await fill(dialog);
  await request.post("/__fixtures/lock", { headers }); await dialog.getByRole("button", { name: "Sačuvaj", exact: true }).click();
  await expect(dialog.getByText("Period je zaključan. Izmjene nisu dozvoljene.", { exact: true }).first()).toBeVisible();
  expect(await (await request.get("/__fixtures/capital", { headers })).json()).toEqual([]);
  expect((await (await request.get("/__fixtures/counts", { headers })).json()).audit).toBe(0);
});
test("create and edit the active capital, then keep the previous capital in read-only history", async ({ page, request }) => {
  await open(page);
  await expect(page.getByText("Kapital nije postavljen.", { exact: true })).toBeVisible();
  await expect(page.getByText("Još nema prethodnih perioda kapitala.", { exact: true })).toBeVisible();
  const create = page.getByRole("button", { name: "Novi kapital", exact: true });
  const edit = page.getByRole("button", { name: "Uredi kapital", exact: true });
  await expect(edit).toHaveCount(0);
  expect((await new AxeBuilder({ page }).withTags(["wcag2a", "wcag2aa", "wcag21aa"]).analyze()).violations).toEqual([]);

  await create.click();
  const dialog = page.getByRole("dialog");
  const save = dialog.getByRole("button", { name: "Sačuvaj", exact: true });
  await expect(dialog.getByLabel("Osnovni kapital", { exact: false })).toHaveValue("");
  await fill(dialog);
  expect((await new AxeBuilder({ page }).withTags(["wcag2a", "wcag2aa", "wcag21aa"]).analyze()).violations).toEqual([]);
  await save.click();
  await expect(dialog).not.toBeVisible();
  await expect(page.getByRole("cell", { name: "BAM 0.00", exact: true }).first()).toBeVisible();

  const readCapital = async () => (await request.get("/__fixtures/capital", { headers })).json();
  const original = await readCapital();
  expect(original).toHaveLength(1);
  expect(original[0]).toMatchObject({ coreCapital: 0, regulatoryCapital: 123.45, isActive: true });

  await edit.click();
  expect(Number(await dialog.getByLabel("Regulatorni kapital", { exact: false }).inputValue())).toBe(123.45);
  await fill(dialog, "10", "20", "30");
  await save.click();
  await expect(dialog).not.toBeVisible();
  const edited = await readCapital();
  expect(edited).toHaveLength(1);
  expect(edited[0]).toMatchObject({ id: original[0].id, coreCapital: 20, isActive: true });

  await create.click();
  await fill(dialog, "100", "200", "300");
  await save.click();
  await expect(dialog).not.toBeVisible();
  await page.reload();
  await interactive(page);
  const records = await readCapital();
  expect(records).toHaveLength(2);
  expect(records[0]).toMatchObject({ id: original[0].id, coreCapital: 20, isActive: false });
  expect(records[1]).toMatchObject({ coreCapital: 200, isActive: true });
  await expect(page.getByRole("cell", { name: "BAM 200.00", exact: true }).first()).toBeVisible();
  const history = page.locator("table.registry-capital-history tbody tr");
  await expect(history).toHaveCount(1);
  await expect(history.first()).toContainText("BAM 20.00");
  await expect(history.first()).toContainText("Raniji");
  expect((await new AxeBuilder({ page }).withTags(["wcag2a", "wcag2aa", "wcag21aa"]).analyze()).violations).toEqual([]);

  const activeFrom = records[1].capitalDate.slice(0, 10);
  const lookup = page.locator("#capital-asof-date");
  await lookup.fill(activeFrom);
  await expect(page.getByRole("status").filter({ hasText: `Na dan ${activeFrom}` })).toContainText("BAM 200.00");
  await lookup.fill("2100-01-01");
  await expect(page.getByText("Za datum 2100-01-01 nema evidentiranog kapitala.", { exact: true })).toBeVisible();
});
test("an expired end date is explained on the form without touching active capital", async ({ page, request }) => {
  expect((await request.post("/__fixtures/limit-reference", { headers })).status()).toBe(204);
  await open(page);
  await page.getByRole("button", { name: "Novi kapital", exact: true }).click();
  const dialog = page.getByRole("dialog");
  await fill(dialog, "60", "50", "40", "2025-12-31");
  await page.keyboard.press("Tab");
  await expect(dialog.getByRole("button", { name: "Sačuvaj", exact: true })).toBeDisabled();
  await expect(dialog.getByText("Datum „Vrijedi do” mora biti danas ili kasnije.", { exact: true }).first()).toBeVisible();
  const records = await (await request.get("/__fixtures/capital", { headers })).json();
  expect(records).toHaveLength(1);
  expect(records[0].isActive).toBe(true);
});
test("required amounts/date and negative values cannot persist", async ({ page, request }) => {
  await open(page); await page.getByRole("button", { name: "Novi kapital", exact: true }).click(); const dialog = page.getByRole("dialog");
  await dialog.getByRole("button", { name: "Sačuvaj", exact: true }).click();
  await expect(dialog.getByText("Polje je obavezno.", { exact: true }).first()).toBeVisible();
  await fill(dialog, "-1"); await page.keyboard.press("Tab"); await expect(dialog.getByRole("button", { name: "Sačuvaj", exact: true })).toBeDisabled();
  await expect(dialog.getByText("Iznos ne može biti negativan.", { exact: true }).first()).toBeVisible();
  expect(await (await request.get("/__fixtures/capital", { headers })).json()).toEqual([]);
});
test("empty and populated capital export use real backend XLSX", async ({ page, request }, info) => {
  await open(page);
  let pending = page.waitForEvent("download"); await page.getByRole("button", { name: "Izvezi Excel", exact: true }).click();
  let download = await pending; expect(download.suggestedFilename()).toMatch(/^kapital-.*\.xlsx$/);
  await request.post("/__fixtures/limit-reference", { headers }); await page.reload(); await interactive(page);
  await expect(page.getByRole("region", { name: "Kapital", exact: true }).getByRole("cell", { name: "BAM 1,234,567.89", exact: true })).toBeVisible();
  pending = page.waitForEvent("download"); await page.getByRole("button", { name: "Izvezi Excel", exact: true }).click(); download = await pending;
  const target = info.outputPath("capital.xlsx"); await download.saveAs(target); expect((await readFile(target)).subarray(0, 2)).toEqual(Buffer.from([0x50, 0x4b]));
});
test("outage stays distinct from empty and retry recovers", async ({ page, request }) => {
  await request.post("/__fixtures/business-unavailable", { headers }); await open(page);
  await expect(page.getByText("Servis trenutno nije dostupan. Pokušajte ponovo.", { exact: true }).first()).toBeVisible();
  await expect(page.getByText("Kapital nije postavljen.", { exact: true })).toHaveCount(0);
  await expect(page.getByText("private-fixture-detail-not-for-ui", { exact: false })).toHaveCount(0);
  await request.post("/__fixtures/available", { headers }); await page.getByRole("button", { name: "Pokušaj ponovo", exact: true }).click();
  await expect(page.getByText("Kapital nije postavljen.", { exact: true })).toBeVisible();
});
test("375px capital view/editor retain keyboard focus and no page overflow", async ({ page, request }, info) => {
  await page.setViewportSize({ width: 375, height: 812 }); await request.post("/__fixtures/limit-reference", { headers }); await open(page);
  const launcher = page.getByRole("button", { name: "Uredi kapital", exact: true }); await launcher.click();
  await expect(page.getByRole("dialog").getByLabel("Vrijedi do", { exact: false })).toHaveValue("9999-12-31");
  const number = page.locator("#capital-regulatory");
  await number.press("Tab");
  const next = page.locator("#capital-core");
  await expect(next).toBeFocused();
  await expect(next).toHaveCSS("outline-offset", /^-/);
  await expect(next).toHaveCSS("outline-style", "solid");
  await page.keyboard.press("Escape"); await expect(page.getByRole("dialog")).not.toBeVisible(); await expect(launcher).toBeFocused();
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
  expect(await page.locator(".rbi-table-scroll").evaluateAll(nodes =>
    nodes.every(node => node.scrollWidth <= node.clientWidth))).toBe(true);
  const lookup = page.locator("#capital-asof-date");
  expect(await lookup.evaluate(node => parseFloat(getComputedStyle(node).paddingInlineStart))).toBeGreaterThanOrEqual(12);
  await expect(page.locator(".rbi-card.capital-current")).toBeVisible();
  await page.screenshot({ path: info.outputPath("capital-mobile.png"), fullPage: true });
});
test("BS/EN capital wording and API culture persist", async ({ page, request }) => {
  await open(page); await chooseLanguage(page, "en");


  await expect(page.getByRole("heading", { name: "Capital", exact: true })).toBeVisible();
  await page.getByRole("button", { name: "New capital", exact: true }).click();
  await expect(page.getByRole("dialog").getByLabel("Supplementary capital", { exact: false })).toBeVisible();
  await page.keyboard.press("Escape"); await page.reload(); await interactive(page);
  await expect(page.getByRole("heading", { name: "Capital", exact: true })).toBeVisible();
  expect((await (await request.get("/__fixtures/culture", { headers })).json()).language).toBe("en");
});
test("authorized capital upsert is rejected by real locked middleware without writes or audit", async ({ page, request }) => {
  await request.post("/__fixtures/lock", { headers }); await open(page);
  await expect(page.getByRole("button", { name: "Novi kapital", exact: true })).toBeDisabled();
  const response = await request.post("/__fixtures/authorization-matrix", { headers }); expect(response.status()).toBe(200);
  expect((await response.json()).capital).toBe(423);
  expect(await (await request.get("/__fixtures/capital", { headers })).json()).toEqual([]);
  expect((await (await request.get("/__fixtures/counts", { headers })).json()).audit).toBe(0);
});
