"use client";

import { useTenantQuery } from "@/hooks/use-tenant-query";
import { apiRequest } from "@/lib/api-client";

interface FeatureFlagResult {
  flagKey: string;
  enabled: boolean;
}

export function useFeatureFlag(flagKey: string) {
  const query = useTenantQuery<FeatureFlagResult>(
    ["feature-flag", flagKey],
    (orgId, _scopeId, signal) =>
      apiRequest<FeatureFlagResult>(
        `/api/v1/organizations/${orgId}/feature-flags/${encodeURIComponent(flagKey)}`,
        { signal },
      ),
  );

  return {
    enabled: query.data?.enabled ?? false,
    isLoading: query.isLoading,
  };
}
