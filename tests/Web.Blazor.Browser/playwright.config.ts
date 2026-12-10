import { defineConfig } from "@playwright/test";

const url = process.env.BROWSER_FIXTURE_URL ?? "http://127.0.0.1:5273";
const role = process.env.BROWSER_FIXTURE_ROLE ?? "FL";
const chrome = process.env.PLAYWRIGHT_CHROMIUM_EXECUTABLE;
const artifacts = process.env.BROWSER_ARTIFACTS_PATH ?? (process.env.BROWSER_SAFETY_BUILD === "true" ? "../../artifacts/users-safety" : "");
const roleTests = role === "gost" ? ["read-only.spec.ts", "legal-read-only.spec.ts", "limits-read-only.spec.ts", "capital-read-only.spec.ts", "reports-read-only.spec.ts"]
  : role === "PL" ? ["legal-entities.spec.ts"] : role === "limiti" ? ["limits.spec.ts"]
  : role === "kapital" || role === "admin" ? ["capital.spec.ts", "reports.spec.ts"] : ["physical-persons.spec.ts"];
export default defineConfig({
  testDir: ".", testMatch: ["authorization-matrix.spec.ts", "shell-profile-guide.spec.ts", "theme-accessibility.spec.ts", "notifications.spec.ts", "role-requests.spec.ts", "role-catalog.spec.ts", "release-notes.spec.ts", ...(role !== "gost" ? ["period-ux.spec.ts"] : []), ...(role === "admin" ? ["route-coverage.spec.ts", "audit.spec.ts", "users-safety.spec.ts", "users.spec.ts", "period.spec.ts", "code-lists.spec.ts"] : ["audit-denied.spec.ts", "users-denied.spec.ts", "period-denied.spec.ts", "code-lists-denied.spec.ts"]), ...roleTests], workers: 1, retries: 0,
  use: { baseURL: url, browserName: "chromium", locale: "bs-BA", viewport: { width: 1440, height: 1000 }, launchOptions: chrome ? { executablePath: chrome } : {}, trace: "retain-on-failure" },
  outputDir: `../../artifacts/migration-browser/${role}/results`,
  reporter: [["list"], ["json", { outputFile: `../../artifacts/migration-browser/${role}/results.json` }]],
  webServer: {
    command: `dotnet run --project ../Web.Blazor.BrowserHost/Web.Blazor.BrowserHost.csproj -c Release -p:UseDistinctBrowserHostAssemblyName=true ${artifacts ? `--artifacts-path ${artifacts}` : ""} --no-build --no-restore --no-launch-profile`,
    url: `${url}/app`, reuseExistingServer: process.env.BROWSER_FIXTURE_USE_EXISTING === "true",
  },
});
