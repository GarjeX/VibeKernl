"use client";

import {
  useMutation,
  useQuery,
  useQueryClient,
  type UseMutationOptions,
  type UseQueryOptions,
} from "@tanstack/react-query";
import { useRouter } from "next/navigation";
import { useTenantStore } from "@/stores/tenant-store";

export const tenantKeys = {
  all: (orgId: string) => ["orgs", orgId] as const,
  scoped: (orgId: string, scopeId: string | null, resource: string) =>
    scopeId
      ? (["orgs", orgId, "scopes", scopeId, resource] as const)
      : (["orgs", orgId, resource] as const),
};

export class StaleTenantResponseError extends Error {
  constructor(requestOrgId: string, activeOrgId: string | null) {
    super(
      `Discarded stale response for org '${requestOrgId}' (active org is '${activeOrgId ?? "none"}')`,
    );
    this.name = "StaleTenantResponseError";
  }
}

export function useTenantQuery<TData>(
  keySuffix: readonly unknown[],
  fetcher: (orgId: string, scopeId: string | null, signal: AbortSignal) => Promise<TData>,
  options?: Omit<UseQueryOptions<TData, Error>, "queryKey" | "queryFn">,
) {
  const activeOrgId = useTenantStore((s) => s.activeOrgId);
  const activeScopeId = useTenantStore((s) => s.activeScopeId);

  return useQuery<TData, Error>({
    queryKey: activeScopeId
      ? ["orgs", activeOrgId, "scopes", activeScopeId, ...keySuffix]
      : ["orgs", activeOrgId, ...keySuffix],
    enabled: Boolean(activeOrgId) && (options?.enabled ?? true),
    queryFn: async ({ signal }) => {
      const requestOrgId = activeOrgId!;
      const requestScopeId = activeScopeId;
      const data = await fetcher(requestOrgId, requestScopeId, signal);
      if (requestOrgId !== useTenantStore.getState().activeOrgId) {
        throw new StaleTenantResponseError(
          requestOrgId,
          useTenantStore.getState().activeOrgId,
        );
      }
      return data;
    },
    ...options,
  });
}

export function useTenantMutation<TData, TVariables>(
  mutator: (orgId: string, variables: TVariables) => Promise<TData>,
  options?: Omit<UseMutationOptions<TData, Error, TVariables>, "mutationFn">,
) {
  return useMutation<TData, Error, TVariables>({
    mutationFn: async (variables) => {
      const requestOrgId = useTenantStore.getState().activeOrgId;
      if (!requestOrgId) {
        throw new Error("No active organization selected.");
      }
      const result = await mutator(requestOrgId, variables);
      if (requestOrgId !== useTenantStore.getState().activeOrgId) {
        throw new StaleTenantResponseError(
          requestOrgId,
          useTenantStore.getState().activeOrgId,
        );
      }
      return result;
    },
    onSuccess: (data, variables, onMutateResult, context) => {
      options?.onSuccess?.(data, variables, onMutateResult, context);
    },
    onError: (error, variables, onMutateResult, context) => {
      if (error instanceof StaleTenantResponseError) return;
      options?.onError?.(error, variables, onMutateResult, context);
    },
  });
}

export function useSwitchOrganization() {
  const queryClient = useQueryClient();
  const router = useRouter();

  return async (nextOrgId: string, options?: { cancelPrevious?: boolean }) => {
    const previousOrgId = useTenantStore.getState().activeOrgId;
    useTenantStore.getState().setActiveTenant(nextOrgId, null);

    if (previousOrgId && options?.cancelPrevious !== false) {
      await queryClient.cancelQueries({ queryKey: tenantKeys.all(previousOrgId) });
      queryClient.removeQueries({ queryKey: tenantKeys.all(previousOrgId) });
    }

    router.push(`/orgs/${nextOrgId}`);
  };
}
