"use client";

import { useRouter } from "next/navigation";
import { useState, type FormEvent } from "react";
import { ApiError, apiRequest } from "@/lib/api-client";
import { useTenantStore, type OrganizationSummary } from "@/stores/tenant-store";

export default function OnboardingPage() {
  const router = useRouter();
  const [name, setName] = useState("");
  const [slug, setSlug] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);

  async function onSubmit(e: FormEvent) {
    e.preventDefault();
    setError(null);
    setLoading(true);
    try {
      const org = await apiRequest<OrganizationSummary>("/api/v1/organizations", {
        method: "POST",
        body: JSON.stringify({ name, slug }),
      });
      const orgs = await apiRequest<OrganizationSummary[]>("/api/v1/organizations");
      useTenantStore.getState().setOrganizations(orgs);
      useTenantStore.getState().setActiveTenant(org.id, null);
      router.push(`/orgs/${org.id}`);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "Failed to create organization.");
    } finally {
      setLoading(false);
    }
  }

  return (
    <main className="flex min-h-screen items-center justify-center p-4">
      <div className="w-full max-w-md rounded-xl border border-neutral-200 bg-white p-6 shadow-sm dark:border-neutral-800 dark:bg-neutral-950">
        <h1 className="text-xl font-semibold">Create your organization</h1>
        <p className="mt-1 text-sm text-neutral-500">Set up your first multi-tenant workspace.</p>
        {error && <p className="mt-3 text-sm text-red-600">{error}</p>}
        <form onSubmit={onSubmit} className="mt-4 space-y-4">
          <div>
            <label htmlFor="orgName" className="block text-sm font-medium">Organization name</label>
            <input id="orgName" required value={name}
              onChange={(e) => {
                setName(e.target.value);
                setSlug(e.target.value.toLowerCase().replace(/[^a-z0-9]+/g, "-").replace(/^-|-$/g, ""));
              }}
              className="mt-1 w-full rounded-md border border-neutral-300 px-3 py-2 text-sm dark:border-neutral-700 dark:bg-neutral-900" />
          </div>
          <div>
            <label htmlFor="orgSlug" className="block text-sm font-medium">Slug</label>
            <input id="orgSlug" required value={slug} onChange={(e) => setSlug(e.target.value)}
              className="mt-1 w-full rounded-md border border-neutral-300 px-3 py-2 text-sm dark:border-neutral-700 dark:bg-neutral-900" />
          </div>
          <button type="submit" disabled={loading}
            className="w-full rounded-md bg-neutral-900 px-4 py-2 text-sm font-medium text-white disabled:opacity-50 dark:bg-white dark:text-neutral-900">
            {loading ? "Creating..." : "Create organization"}
          </button>
        </form>
      </div>
    </main>
  );
}
