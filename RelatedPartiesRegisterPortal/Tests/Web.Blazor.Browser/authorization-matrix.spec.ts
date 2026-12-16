import { expect, test } from "@playwright/test";
import { interactive } from "./readiness";
const headers = { "X-Fixture-Control": "true" };
const role = process.env.BROWSER_FIXTURE_ROLE ?? "FL";
test("actual protected controller matrix rejects cross-module and forged-provider writes before business validation", async ({ request }) => {
  expect((await request.post("/__fixtures/reset", { headers })).status()).toBe(204);
  expect((await request.post("/__fixtures/forge-provider-admin", { headers })).status()).toBe(204);
  const beforeCounts = await (await request.get("/__fixtures/counts", { headers })).json();
  const beforeUsers = await (await request.get("/__fixtures/users-state", { headers })).json();
  const beforeCodes = await (await request.get("/__fixtures/codes-state", { headers })).json();
  const response = await request.post("/__fixtures/authorization-matrix", { headers }); expect(response.status()).toBe(200);
  const result = await response.json();
  for (const [area, owner] of Object.entries({ physical: "FL", legal: "PL", limits: "limiti", capital: "kapital", period: "kapital", generate: "kapital", users: "admin", codes: "admin" })) {
    if (role === "admin" || role === owner) expect([400, 404], `${role}/${area} reaches real validation`).toContain(result[area]);
    else expect(result[area], `${role}/${area} is forbidden`).toBe(403);
  }
  expect(result.reportRead).toBe(200); expect(result.periodRead).toBe(200); expect(result.codesRead).toBe(role === "admin" ? 200 : 403);
  expect(result.usersRead).toBe(role === "admin" ? 200 : 403); expect(result.auditRead).toBe(role === "admin" ? 200 : 403);
  const afterCounts = await (await request.get("/__fixtures/counts", { headers })).json(); expect(afterCounts.persons).toBe(beforeCounts.persons); expect(afterCounts.audit).toBe(beforeCounts.audit);
  expect(await (await request.get("/__fixtures/users-state", { headers })).json()).toEqual(beforeUsers);
  expect(await (await request.get("/__fixtures/codes-state", { headers })).json()).toEqual(beforeCodes);
  expect(await (await request.get("/__fixtures/capital", { headers })).json()).toEqual([]);
  expect((await (await request.get("/__fixtures/reports", { headers })).json()).records).toEqual([]);
});

test("custom administration grants refresh the menu and separate viewing from managing users", async ({ page, request }) => {
  expect((await request.post("/__fixtures/reset", { headers })).status()).toBe(204);
  expect((await request.post("/__fixtures/custom-admin-view", { headers })).status()).toBe(204);
  await page.goto("/app/profile");
  await interactive(page);
  const administration = page.getByRole("navigation", { name: "Administracija", exact: true });
  await expect(administration.getByRole("link", { name: "Korisnici", exact: true })).toBeVisible();
  await expect(administration.getByRole("link", { name: "Audit evidencija", exact: true })).toBeVisible();

  await administration.getByRole("link", { name: "Korisnici", exact: true }).click();
  await expect(page.getByRole("region", { name: "Korisnici", exact: true }).getByRole("table")).toBeVisible();
  await expect(page.getByRole("button", { name: "Dodaj korisnika", exact: true })).toHaveCount(0);

  expect((await request.post("/__fixtures/custom-admin-manage", { headers })).status()).toBe(204);
  await administration.getByRole("link", { name: "Audit evidencija", exact: true }).click();
  await expect(page).toHaveURL(/\/app\/admin\/audit$/);
  await administration.getByRole("link", { name: "Korisnici", exact: true }).click();
  await expect(page.getByRole("button", { name: "Dodaj korisnika", exact: true })).toBeVisible();
  await expect(administration.getByRole("link", { name: "Upravljanje periodom", exact: true })).toHaveCount(0);

  await administration.getByRole("link", { name: "Katalog rola", exact: true }).click();
  const ownRole = page.getByRole("row", { name: /fixture-administration/ });
  await expect(ownRole.getByText("Ne možete mijenjati definiciju role koja vam je dodijeljena.")).toBeVisible();
  await expect(ownRole.getByRole("button", { name: "Uredi", exact: true })).toHaveCount(0);
});

test("a custom period viewer can read requests and needs a separate grant to lock the period", async ({ page, request }) => {
  expect((await request.post("/__fixtures/reset", { headers })).status()).toBe(204);
  expect((await request.post("/__fixtures/custom-period-view", { headers })).status()).toBe(204);
  await page.goto("/app/profile");
  await interactive(page);
  const periodLink = page.getByRole("link", { name: "Upravljanje periodom", exact: true });
  await periodLink.click();

  await expect(page.getByRole("heading", { name: "Zahtjevi za otključavanje", exact: true })).toBeVisible();
  const lock = page.getByRole("button", { name: "Zaključaj period", exact: true });
  await expect(lock).toHaveCount(0);
  await expect(page.getByRole("link", { name: "Korisnici", exact: true })).toHaveCount(0);

  expect((await request.post("/__fixtures/custom-period-manage", { headers })).status()).toBe(204);
  await page.reload();
  await interactive(page);
  await lock.click();
  await expect(page.getByRole("button", { name: "Otključaj period", exact: true })).toBeVisible();
});
