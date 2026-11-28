---
name: nextjs-tenant-switching
description: Use when implementing tenant-scoped TanStack Query hooks, Zustand tenant store, organization switching, or openapi-fetch API calls in Next.js 16.
---

# Next.js Tenant Switching & In-Flight Isolation SOP

## 1. Tenant-Keyed Query Keys

Every tenant-scoped TanStack Query key MUST start with `['orgs', organizationId, ...]` (and include `scopeId` if sub-scoped):

```ts
export const tenantKeys = {
  all: (orgId: string) => ['orgs', orgId] as const,
  scoped: (orgId: string, scopeId: string, resource: string) =>
    ['orgs', orgId, 'scopes', scopeId, resource] as const,
};
```

## 2. `useTenantQuery` Wrapper (In-Flight Isolation)

Capture `requestOrgId` at invocation time and verify before returning/committing state:

```ts
export function useTenantQuery<TData>(
  keySuffix: readonly unknown[],
  fetcher: (orgId: string, signal: AbortSignal) => Promise<TData>,
) {
  const activeOrgId = useTenantStore((s) => s.activeOrgId);

  return useQuery({
    queryKey: ['orgs', activeOrgId, ...keySuffix],
    enabled: Boolean(activeOrgId),
    queryFn: async ({ signal }) => {
      const requestOrgId = activeOrgId!;
      const data = await fetcher(requestOrgId, signal);
      if (requestOrgId !== useTenantStore.getState().activeOrgId) {
        throw new DOMException('Stale organization response discarded', 'AbortError');
      }
      return data;
    },
  });
}
```

## 3. `useTenantMutation` Wrapper

Before committing `onSuccess` / `onError` UI updates or toasts, verify `requestOrgId === useTenantStore.getState().activeOrgId`. If mismatched, silently ignore.

## 4. Organization Switching Protocol

1. Capture `previousOrgId = useTenantStore.getState().activeOrgId`.
2. Update `activeOrgId` in Zustand store and navigate/update URL.
3. Cancel in-flight queries for `previousOrgId`: `await queryClient.cancelQueries({ queryKey: ['orgs', previousOrgId] })`.
4. Remove stale cache entries: `queryClient.removeQueries({ queryKey: ['orgs', previousOrgId] })`.
5. Reset local modal/drawer/form state.
6. Fetch new tenant context & permissions via `openapi-fetch`.
