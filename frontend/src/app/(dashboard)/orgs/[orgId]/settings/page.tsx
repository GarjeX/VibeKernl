"use client";

import { useState, type FormEvent } from "react";
import { useTenantMutation, useTenantQuery } from "@/hooks/use-tenant-query";
import { apiRequest } from "@/lib/api-client";

interface OrgDetails {
  name: string;
  slug: string;
}

export default function OrgSettingsPage() {
  const { data } = useTenantQuery<OrgDetails>(["overview"], (orgId) =>
    apiRequest<OrgDetails>(`/api/v1/organizations/${orgId}`),
  );
  const [nameInput, setNameInput] = useState<string | null>(null);
  const [slugInput, setSlugInput] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);

  const name = nameInput ?? data?.name ?? "";
  const slug = slugInput ?? data?.slug ?? "";

  const updateOrg = useTenantMutation(
    (orgId, payload: { name: string; slug: string }) =>
      apiRequest(`/api/v1/organizations/${orgId}`, {
        method: "PATCH",
        body: JSON.stringify(payload),
      }),
    { onSuccess: () => setSaved(true) },
  );

  function onSubmit(e: FormEvent) {
    e.preventDefault();
    setSaved(false);
    updateOrg.mutate({ name, slug });
  }

  return (
    <div className="max-w-lg space-y-6">
      <h1 className="text-2xl font-semibold">Organization Settings</h1>
      <form onSubmit={onSubmit} className="space-y-4 rounded-lg border border-neutral-200 bg-white p-4 dark:border-neutral-800 dark:bg-neutral-950">
        {saved && <p className="text-sm text-green-600">Settings saved.</p>}
        <div>
          <label className="block text-sm font-medium">Name</label>
          <input required value={name} onChange={(e) => setNameInput(e.target.value)}
            className="mt-1 w-full rounded-md border border-neutral-300 px-3 py-2 text-sm dark:border-neutral-700 dark:bg-neutral-900" />
        </div>
        <div>
          <label className="block text-sm font-medium">Slug</label>
          <input required value={slug} onChange={(e) => setSlugInput(e.target.value)}
            className="mt-1 w-full rounded-md border border-neutral-300 px-3 py-2 text-sm dark:border-neutral-700 dark:bg-neutral-900" />
        </div>
        <button type="submit" className="rounded-md bg-neutral-900 px-4 py-2 text-sm text-white dark:bg-white dark:text-neutral-900">
          Save Changes
        </button>
      </form>
    </div>
  );
}
