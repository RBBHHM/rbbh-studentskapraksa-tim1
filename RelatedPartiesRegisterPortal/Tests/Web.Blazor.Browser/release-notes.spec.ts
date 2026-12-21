import { expect, test } from "@playwright/test";
import AxeBuilder from "@axe-core/playwright";
import { interactive } from "./readiness";

const headers = { "X-Fixture-Control": "true" };
test.beforeEach(async ({ request }) => {
  expect((await request.post("/__fixtures/reset", { headers })).status()).toBe(204);
});
test("release notes are available to every authenticated role with UAT and PROD switching", async ({ page, request }) => {
  expect((await request.post("/__fixtures/tracked-release", { headers })).status()).toBe(204);
  await page.goto("/app"); await interactive(page);
  await expect(page.locator("aside a[href='/app/release-notes']")).toBeVisible();
  await page.goto("/app/release-notes"); await interactive(page);
  await expect(page.getByRole("heading", { name: "Novosti u verziji" })).toBeVisible();
  await expect(page.getByRole("link", { name: "Repozitorij", exact: true })).toHaveAttribute("href", "https://code.rbi.tech/raiffeisen/rbbh-code-related-parties-register");
  await expect(page.getByRole("link", { name: "Dokumentacija", exact: true })).toHaveAttribute("href", /\/docs\/RELATED-PARTIES-REGISTER-CONFLUENCE\.md$/);
  await expect(page.getByRole("heading", { name: "UAT v1.2.3", exact: true })).toBeVisible();
  await expect(page.getByRole("heading", { name: "PROD " + "b".repeat(12), exact: true })).toHaveCount(0);
  await page.getByRole("button", { name: "PROD", exact: true }).click();
  await expect(page.getByRole("heading", { name: "PROD " + "b".repeat(12), exact: true })).toBeVisible();
  await expect(page.getByRole("heading", { name: "UAT v1.2.3", exact: true })).toHaveCount(0);
  expect((await new AxeBuilder({ page }).withTags(["wcag2a", "wcag2aa", "wcag21aa"]).analyze()).violations).toEqual([]);
});

test("a release link opens the selected version and allows administrators to save a comment", async ({ page, request }) => {
  test.skip(process.env.BROWSER_FIXTURE_ROLE !== "admin" && process.env.BROWSER_FIXTURE_ROLE !== "IT_ADMIN", "Requires a release notes editor");
  expect((await request.post("/__fixtures/tracked-release", { headers })).status()).toBe(204);
  await page.goto("/app/release-notes?environment=uat&version=v1.2.3");
  await interactive(page);
  const dialog = page.getByRole("dialog");
  await expect(dialog.locator("details, summary")).toHaveCount(0);
  await expect(dialog.getByText(/Full explanation/)).toBeVisible();
  await dialog.getByLabel("Uredi komentar").fill("Provjerena promjena pretrage.");
  await dialog.getByRole("button", { name: "Sačuvaj" }).click();
  await expect(dialog.getByText("Komentar sačuvan.")).toBeVisible();
  await page.reload();
  await expect(page.getByLabel("Uredi komentar")).toHaveValue("Provjerena promjena pretrage.");
  await page.getByRole("button", { name: "Zatvori", exact: true }).last().click();
  await expect(page.getByText("Provjerena promjena pretrage.", { exact: true })).toBeVisible();
});

test("a tracked PROD link previews the commit and its full message", async ({ page, request }) => {
  expect((await request.post("/__fixtures/tracked-release", { headers })).status()).toBe(204);
  await page.goto("/app/release-notes?environment=prod&version=" + "b".repeat(40));
  await interactive(page);
  const dialog = page.getByRole("dialog");
  await expect(dialog.locator("details, summary")).toHaveCount(0);
  await expect(dialog.getByText(/Full production explanation/)).toBeVisible();
});
