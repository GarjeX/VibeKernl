"use client";

import { useTenantQuery } from "@/hooks/use-tenant-query";
import { apiRequest } from "@/lib/api-client";

interface OrgDetails {
  id: string;
  name: string;
  slug: string;
  status: string;
  createdAt: string;
}

export default function OrgOverviewPage() {
  const { data, isLoading, error } = useTenantQuery<OrgDetails>(["overview"], (orgId, _scopeId, signal) =>
    apiRequest<OrgDetails>(`/api/v1/organizations/${orgId}`, { signal }),
  );

  if (isLoading) return <p className="text-sm text-neutral-500">Loading organization...</p>;
  if (error) return <p className="text-sm text-red-600">{error.message}</p>;

  return (
    <div className="space-y-4">
      <h1 className="text-2xl font-semibold" data-testid="org-overview-name">{data?.name}</h1>
      <div className="grid gap-4 sm:grid-cols-3">
        <div className="rounded-lg border border-neutral-200 bg-white p-4 dark:border-neutral-800 dark:bg-neutral-950">
          <div className="text-xs text-neutral-500">Slug</div>
          <div className="mt-1 font-mono text-sm" data-testid="org-overview-slug">{data?.slug}</div>
        </div>
        <div className="rounded-lg border border-neutral-200 bg-white p-4 dark:border-neutral-800 dark:bg-neutral-950">
          <div className="text-xs text-neutral-500">Status</div>
          <div className="mt-1 text-sm font-medium">{data?.status}</div>
        </div>
        <div className="rounded-lg border border-neutral-200 bg-white p-4 dark:border-neutral-800 dark:bg-neutral-950">
          <div className="text-xs text-neutral-500">Tenant ID</div>
          <div className="mt-1 truncate font-mono text-xs">{data?.id}</div>
        </div>
      </div>
    </div>
  );
}
