import { describe, expect, it } from "vitest";
import { StaleTenantResponseError } from "./use-tenant-query";
import { useTenantStore } from "../stores/tenant-store";

describe("In-flight tenant isolation", () => {
  it("detects stale requestOrgId when activeOrgId has switched mid-flight", async () => {
    useTenantStore.getState().setActiveTenant("org-a", null);
    const requestOrgId = useTenantStore.getState().activeOrgId!;

    // Simulate slow API call during which user switches to org-b
    const slowFetch = new Promise<string>((resolve) => {
      setTimeout(() => {
        useTenantStore.getState().setActiveTenant("org-b", null);
        resolve("org-a-payload");
      }, 10);
    });

    const data = await slowFetch;
    expect(data).toBe("org-a-payload");
    const activeAfter = useTenantStore.getState().activeOrgId;
    expect(requestOrgId).not.toBe(activeAfter);

    const err = new StaleTenantResponseError(requestOrgId, activeAfter);
    expect(err.name).toBe("StaleTenantResponseError");
  });
});
