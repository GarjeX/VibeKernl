"use client";

import { useState, type FormEvent } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { Can } from "@/components/can";
import { useTenantMutation, useTenantQuery } from "@/hooks/use-tenant-query";
import { apiRequest } from "@/lib/api-client";
import { useTenantStore } from "@/stores/tenant-store";

interface RoleItem {
  id: string;
  name: string;
  description?: string;
  isSystemRole: boolean;
  permissions: string[];
}

interface PermissionItem {
  key: string;
  module: string;
  description: string;
}

export default function RolesPage() {
  const queryClient = useQueryClient();
  const activeOrgId = useTenantStore((s) => s.activeOrgId);
  const [name, setName] = useState("");
  const [selectedPerms, setSelectedPerms] = useState<string[]>([]);

  const { data: roles } = useTenantQuery<RoleItem[]>(["roles"], (orgId) =>
    apiRequest<RoleItem[]>(`/api/v1/organizations/${orgId}/roles`),
  );

  const { data: permissions } = useTenantQuery<PermissionItem[]>(["permissions"], (orgId) =>
    apiRequest<PermissionItem[]>(`/api/v1/organizations/${orgId}/permissions`),
  );

  const createRole = useTenantMutation(
    (orgId, payload: { name: string; permissionKeys: string[] }) =>
      apiRequest(`/api/v1/organizations/${orgId}/roles`, {
        method: "POST",
        body: JSON.stringify(payload),
      }),
    {
      onSuccess: () => {
        setName("");
        setSelectedPerms([]);
        queryClient.invalidateQueries({ queryKey: ["orgs", activeOrgId, "roles"] });
      },
    },
  );

  function togglePerm(key: string) {
    setSelectedPerms((prev) =>
      prev.includes(key) ? prev.filter((k) => k !== key) : [...prev, key],
    );
  }

  function onSubmit(e: FormEvent) {
    e.preventDefault();
    createRole.mutate({ name, permissionKeys: selectedPerms });
  }

  return (
    <div className="space-y-6">
      <h1 className="text-2xl font-semibold">Roles &amp; Permissions</h1>

      <Can permission="roles.manage">
        <form onSubmit={onSubmit} className="space-y-4 rounded-lg border border-neutral-200 bg-white p-4 dark:border-neutral-800 dark:bg-neutral-950">
          <div className="font-medium">Create Custom Role</div>
          <input required placeholder="Role name" value={name} onChange={(e) => setName(e.target.value)}
            className="w-full max-w-sm rounded-md border border-neutral-300 px-3 py-2 text-sm dark:border-neutral-700 dark:bg-neutral-900" />
          <div className="grid gap-2 sm:grid-cols-3">
            {(permissions ?? []).map((p) => (
              <label key={p.key} className="flex items-center gap-2 text-xs">
                <input type="checkbox" checked={selectedPerms.includes(p.key)} onChange={() => togglePerm(p.key)} />
                <span className="font-mono">{p.key}</span>
              </label>
            ))}
          </div>
          <button type="submit" className="rounded-md bg-neutral-900 px-4 py-2 text-sm text-white dark:bg-white dark:text-neutral-900">
            Create Role
          </button>
        </form>
      </Can>

      <div className="grid gap-4 md:grid-cols-2">
        {(roles ?? []).map((r) => (
          <div key={r.id} className="rounded-lg border border-neutral-200 bg-white p-4 dark:border-neutral-800 dark:bg-neutral-950">
            <div className="flex items-center justify-between">
              <h2 className="font-semibold">{r.name}</h2>
              {r.isSystemRole && (
                <span className="rounded bg-neutral-100 px-2 py-0.5 text-xs dark:bg-neutral-800">System</span>
              )}
            </div>
            <div className="mt-2 flex flex-wrap gap-1">
              {r.permissions.map((p) => (
                <span key={p} className="rounded bg-neutral-100 px-1.5 py-0.5 font-mono text-[11px] dark:bg-neutral-800">
                  {p}
                </span>
              ))}
            </div>
          </div>
        ))}
      </div>
    </div>
  );
}
