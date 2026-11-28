import { expect, test } from "@playwright/test";

test.describe("Release 1 Tenant Switching & In-Flight Isolation", () => {
  test("AT-11: Slow Org A response completing AFTER switch to Org B must not corrupt Org B UI", async ({
    page,
  }) => {
    const orgAId = "11111111-1111-1111-1111-111111111111";
    const orgBId = "22222222-2222-2222-2222-222222222222";

    // Mock auth & orgs list
    await page.route("**/api/v1/auth/login", async (route) => {
      await route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          accessToken: "test-jwt-token",
          expiresIn: 600,
          mfaRequired: false,
          user: { id: "user-1", email: "alice@test.local" },
        }),
      });
    });

    await page.route("**/api/v1/organizations", async (route) => {
      if (route.request().method() === "GET") {
        await route.fulfill({
          status: 200,
          contentType: "application/json",
          body: JSON.stringify([
            { id: orgAId, name: "Org Alpha", slug: "org-alpha", status: "Active" },
            { id: orgBId, name: "Org Beta", slug: "org-beta", status: "Active" },
          ]),
        });
      }
    });

    await page.route(`**/api/v1/organizations/${orgAId}/scopes`, async (route) => {
      await route.fulfill({ status: 200, contentType: "application/json", body: "[]" });
    });
    await page.route(`**/api/v1/organizations/${orgBId}/scopes`, async (route) => {
      await route.fulfill({ status: 200, contentType: "application/json", body: "[]" });
    });

    let resolveOrgA!: () => void;
    const orgARequestStarted = new Promise<void>((resolve) => {
      // Delay Org A overview response until AFTER Org B completes
      page.route(`**/api/v1/organizations/${orgAId}`, async (route) => {
        resolve();
        await new Promise<void>((r) => {
          resolveOrgA = r;
        });
        await route.fulfill({
          status: 200,
          contentType: "application/json",
          body: JSON.stringify({
            id: orgAId,
            name: "Org Alpha STALE",
            slug: "org-alpha-stale",
            status: "Active",
            createdAt: new Date().toISOString(),
          }),
        });
      });
    });

    await page.route(`**/api/v1/organizations/${orgBId}`, async (route) => {
      await route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          id: orgBId,
          name: "Org Beta",
          slug: "org-beta",
          status: "Active",
          createdAt: new Date().toISOString(),
        }),
      });
    });

    await page.goto("/login");
    await page.fill("#email", "alice@test.local");
    await page.fill("#password", "P@ssword123!");
    await page.click('button[type="submit"]');

    await orgARequestStarted;

    // Switch to Org B while Org A is still in flight
    await page.selectOption('select[aria-label="Organization Switcher"]', orgBId);
    await expect(page.getByTestId("org-overview-name")).toHaveText("Org Beta");

    // Now release the slow Org A response
    resolveOrgA();
    await page.waitForTimeout(300);

    // Org B UI MUST remain uncorrupted
    await expect(page.getByTestId("org-overview-name")).toHaveText("Org Beta");
    await expect(page.getByTestId("org-overview-slug")).toHaveText("org-beta");
  });
});
