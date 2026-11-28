"use client";

import { useState, type FormEvent } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { useTenantMutation, useTenantQuery } from "@/hooks/use-tenant-query";
import { apiRequest } from "@/lib/api-client";
import { useTenantStore } from "@/stores/tenant-store";

interface ScopeItem {
  id: string;
  scopeType: string;
  name: string;
  code: string;
  depth: number;
  isArchived: boolean;
}

export default function ScopesPage() {
  const queryClient = useQueryClient();
  const activeOrgId = useTenantStore((s) => s.activeOrgId);
  const [scopeType, setScopeType] = useState("Project");
  const [name, setName] = useState("");
  const [code, setCode] = useState("");

  const { data: scopes } = useTenantQuery<ScopeItem[]>(["scopes"], (orgId) =>
    apiRequest<ScopeItem[]>(`/api/v1/organizations/${orgId}/scopes`),
  );

  const createScope = useTenantMutation(
    (orgId, payload: { scopeType: string; name: string; code: string }) =>
      apiRequest(`/api/v1/organizations/${orgId}/scopes`, {
        method: "POST",
        body: JSON.stringify(payload),
      }),
    {
      onSuccess: () => {
        setName("");
        setCode("");
        queryClient.invalidateQueries({ queryKey: ["orgs", activeOrgId, "scopes"] });
      },
    },
  );

  function onSubmit(e: FormEvent) {
    e.preventDefault();
    createScope.mutate({ scopeType, name, code });
  }

  return (
    <div className="space-y-6">
      <h1 className="text-2xl font-semibold">Hierarchical Sub-Scopes</h1>

      <form onSubmit={onSubmit} className="flex flex-wrap gap-3 rounded-lg border border-neutral-200 bg-white p-4 dark:border-neutral-800 dark:bg-neutral-950">
        <input required placeholder="Type (e.g. Project, Branch)" value={scopeType} onChange={(e) => setScopeType(e.target.value)}
          className="rounded-md border border-neutral-300 px-3 py-2 text-sm dark:border-neutral-700 dark:bg-neutral-900" />
        <input required placeholder="Scope name" value={name} onChange={(e) => setName(e.target.value)}
          className="flex-1 rounded-md border border-neutral-300 px-3 py-2 text-sm dark:border-neutral-700 dark:bg-neutral-900" />
        <input required placeholder="Code" value={code} onChange={(e) => setCode(e.target.value)}
          className="w-32 rounded-md border border-neutral-300 px-3 py-2 text-sm dark:border-neutral-700 dark:bg-neutral-900" />
        <button type="submit" className="rounded-md bg-neutral-900 px-4 py-2 text-sm text-white dark:bg-white dark:text-neutral-900">
          Add Scope
        </button>
      </form>

      <div className="space-y-2">
        {(scopes ?? []).map((s) => (
          <div key={s.id} style={{ marginLeft: `${s.depth * 20}px` }}
            className="flex items-center justify-between rounded-lg border border-neutral-200 bg-white p-3 text-sm dark:border-neutral-800 dark:bg-neutral-950">
            <div>
              <span className="font-medium">{s.name}</span>{" "}
              <span className="font-mono text-xs text-neutral-500">({s.code})</span>
            </div>
            <span className="rounded bg-neutral-100 px-2 py-0.5 text-xs dark:bg-neutral-800">{s.scopeType}</span>
          </div>
        ))}
      </div>
    </div>
  );
}
