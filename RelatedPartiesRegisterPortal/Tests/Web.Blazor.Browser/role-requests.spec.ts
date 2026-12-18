import { expect, test } from "@playwright/test";
import AxeBuilder from "@axe-core/playwright";
import { chooseLanguage, interactive } from "./readiness";
const headers = { "X-Fixture-Control": "true" };
const admin = (process.env.BROWSER_FIXTURE_ROLE ?? "FL") === "admin";
test.beforeEach(async ({ request }) => {
  expect((await request.post("/__fixtures/reset", { headers })).status()).toBe(204);
  expect((await request.post("/__fixtures/role-requests-seed", { headers })).status()).toBe(204);
});

test("a signed-in user requests a role from the header, sees it pending on the profile and cannot send a second one", async ({ page, request }) => {
  await page.goto("/app/guide"); await interactive(page);
  await page.getByRole("button", { name: "Zatraži rolu", exact: true }).click();
  const dialog = page.getByRole("dialog");
  await expect(dialog.getByRole("heading", { name: "Zatraži rolu", exact: true })).toBeVisible();
  const send = dialog.getByRole("button", { name: "Pošalji zahtjev", exact: true });
  await expect(dialog.getByRole("checkbox", { name: "Gost" })).toHaveCount(0); // Guest is the baseline, never requestable
  await expect(send).toBeDisabled();
  expect((await new AxeBuilder({ page }).withTags(["wcag2a", "wcag2aa", "wcag21aa"]).analyze()).violations).toEqual([]);
  await dialog.getByRole("checkbox").first().check(); await expect(send).toBeEnabled();
  await dialog.getByLabel("Napomena (opcionalno)").fill("Treba mi pristup za rad na projektu");
  await send.click();
  await expect(page.getByText("Zahtjev je poslan administratorima.", { exact: true })).toBeVisible();
  await expect(dialog).toHaveCount(0);
  const state = await (await request.get("/__fixtures/role-requests-state", { headers })).json();
  expect(state.requests.filter((item: { status: string }) => item.status === "pending")).toHaveLength(admin ? 2 : 2);
  await page.goto("/app/profile"); await interactive(page);
  await expect(page.getByRole("heading", { name: "Moji zahtjevi za role", exact: true })).toBeVisible();
  const pending = page.locator(".profile-requests__list li").first();
  await expect(pending.locator(".rbi-badge--warning")).toHaveText("Na čekanju");
  await expect(pending.locator(".profile-request__notes")).toContainText("Treba mi pristup za rad na projektu");
  await expect(pending.locator("time")).toBeVisible();
  await page.getByRole("button", { name: "Promijeni rolu", exact: true }).click();
  await expect(dialog.getByText(/Trenutne role ostaju aktivne dok administrator ne odobri zahtjev/)).toBeVisible();
  const note = dialog.getByLabel("Napomena (opcionalno)");
  await note.focus();
  await expect(note).toHaveCSS("border-top-width", "0px");
  const focusedBackground = await note.evaluate(element => getComputedStyle(element).backgroundColor);
  await note.blur();
  await expect(note).toHaveCSS("background-color", focusedBackground);
  await expect(dialog.locator(".role-request-choices")).toHaveCSS("display", "grid");
  await dialog.getByRole("checkbox").first().check();
  await page.getByRole("dialog").getByRole("button", { name: "Pošalji zahtjev", exact: true }).click();
  await expect(dialog.getByRole("alert")).toContainText("Već imate zahtjev koji čeka odluku.");
});

if (admin) {
  test("administrator reviews the queue, approves with a note and the requester gets the role and a notice", async ({ page, request }) => {
    const before = await (await request.get("/__fixtures/role-requests-state", { headers })).json();
    const id = before.requests.find((item: { username: string }) => item.username === "requester").id;
    await page.goto(`/app/admin/role-requests?requestId=${id}`); await interactive(page);
    const row = page.getByRole("row", { name: /requester/ });
    await expect(row).toBeVisible(); await expect(row).toContainText("Need FL for onboarding");
    expect((await new AxeBuilder({ page }).withTags(["wcag2a", "wcag2aa", "wcag21aa"]).analyze()).violations).toEqual([]);
    await row.getByRole("button", { name: "Odobri", exact: true }).click();
    const dialog = page.getByRole("dialog");
    await dialog.getByLabel("Napomena uz odluku (opcionalno)").fill("Odobreno");
    await dialog.getByRole("button", { name: "Odobri", exact: true }).click();
    await expect(page.getByText("Zahtjev je odobren.", { exact: true })).toBeVisible();
    const state = await (await request.get("/__fixtures/role-requests-state", { headers })).json();
    expect(state.requests.find((item: { username: string }) => item.username === "requester").status).toBe("approved");
    expect(state.granted).toEqual(["FL"]); expect(state.notices.length).toBeGreaterThan(0);
    await expect(row).toContainText("Odobreno");
    await expect(page.getByRole("link", { name: "Svi zahtjevi" })).toBeVisible();
  });
  test("administrator rejects a request and nothing is granted", async ({ page, request }) => {
    await page.goto("/app/admin/role-requests"); await interactive(page);
    const row = page.getByRole("row", { name: /requester/ });
    await row.getByRole("button", { name: "Odbij", exact: true }).click();
    await page.getByRole("dialog").getByRole("button", { name: "Odbij", exact: true }).click();
    await expect(page.getByText("Zahtjev je odbijen.", { exact: true })).toBeVisible();
    const state = await (await request.get("/__fixtures/role-requests-state", { headers })).json();
    expect(state.requests.find((item: { username: string }) => item.username === "requester").status).toBe("rejected"); expect(state.granted).toEqual([]);
  });
} else {
  test("non-administrators cannot open the review queue", async ({ page }) => {
    await page.goto("/app/admin/role-requests"); await interactive(page);
    await expect(page.getByText("Nemate dozvolu za ovu radnju.", { exact: false }).or(page.getByRole("alert")).first()).toBeVisible();
    await expect(page.getByRole("button", { name: "Odobri", exact: true })).toHaveCount(0);
  });
}

test("requestable role labels change with the language", async ({ page }) => {
  await page.goto("/app");
  await interactive(page);
  await page.getByRole("button", { name: "Zatraži rolu", exact: true }).click();
  await expect(page.getByRole("dialog").getByRole("checkbox", { name: "Fizička lica", exact: true })).toBeVisible();
  await page.keyboard.press("Escape");
  await chooseLanguage(page, "en");
  await page.getByRole("button", { name: "Request role", exact: true }).click();
  await expect(page.getByRole("dialog").getByRole("checkbox", { name: "Individuals", exact: true })).toBeVisible();
  await expect(page.getByRole("dialog").getByRole("checkbox", { name: "Legal entities", exact: true })).toBeVisible();
});

for (const theme of ["light", "dark"] as const) {
  test(`profile request history is readable without bullets or overflow in ${theme} mode`, async ({ page, request }) => {
    expect((await request.post("/__fixtures/profile-request-history", { headers })).status()).toBe(204);
    await page.emulateMedia({ colorScheme: theme });
    await page.goto("/app/profile"); await interactive(page);
    const history = page.getByRole("region", { name: "Moji zahtjevi za role" });
    await expect(history.locator(".profile-request")).toHaveCount(3);
    await expect(history.locator(".rbi-badge--success")).toHaveText("Odobreno");
    await expect(history.locator(".rbi-badge--danger")).toHaveText("Odbijeno");
    await expect(history.locator(".rbi-badge--warning")).toHaveText("Na čekanju");
    await expect(history.locator(".profile-requests__list")).toHaveCSS("list-style-type", "none");
    await expect(history.getByText("Decision approved", { exact: true })).toBeVisible();
    await expect(history.getByText("Decision rejected", { exact: true })).toBeVisible();
    await page.setViewportSize({ width: 390, height: 844 });
    await expect(history.locator(".profile-request").first()).toBeVisible();
    expect(await history.evaluate(element => element.scrollWidth <= element.clientWidth + 1)).toBe(true);
    expect((await new AxeBuilder({ page }).include(".profile-requests").withTags(["wcag2a", "wcag2aa", "wcag21aa"]).analyze()).violations).toEqual([]);
  });
}
