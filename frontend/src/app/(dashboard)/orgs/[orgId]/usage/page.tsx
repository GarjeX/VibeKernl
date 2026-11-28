"use client";

import { Bar, BarChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from "recharts";
import { useTenantQuery } from "@/hooks/use-tenant-query";
import { apiRequest } from "@/lib/api-client";

interface UsageCounterItem {
  id: string;
  metricKey: string;
  currentValue: number;
  limitValue: number | null;
}

export default function UsagePage() {
  const { data: counters, isLoading } = useTenantQuery<UsageCounterItem[]>(["usage-counters"], (orgId) =>
    apiRequest<UsageCounterItem[]>(`/api/v1/organizations/${orgId}/usage/counters`),
  );

  const chartData = (counters ?? []).map((c) => ({
    metric: c.metricKey,
    used: c.currentValue,
    limit: c.limitValue ?? c.currentValue,
    percent: c.limitValue ? Math.round((c.currentValue * 100) / c.limitValue) : 0,
  }));

  return (
    <div className="space-y-6">
      <h1 className="text-2xl font-semibold">Usage &amp; Quotas</h1>

      {chartData.some((c) => c.percent >= 80) && (
        <div role="alert" className="rounded-lg border border-amber-300 bg-amber-50 p-4 text-sm text-amber-900 dark:border-amber-800 dark:bg-amber-950/40 dark:text-amber-200">
          One or more quotas have exceeded 80% of your plan limit. Consider upgrading your subscription.
        </div>
      )}

      {isLoading ? (
        <p className="text-sm text-neutral-500">Loading usage...</p>
      ) : (
        <>
          <div className="grid gap-4 sm:grid-cols-3">
            {(counters ?? []).map((c) => (
              <div key={c.id} className="rounded-lg border border-neutral-200 bg-white p-4 dark:border-neutral-800 dark:bg-neutral-950">
                <div className="font-mono text-xs text-neutral-500">{c.metricKey}</div>
                <div className="mt-1 text-xl font-semibold">
                  {c.currentValue} <span className="text-sm font-normal text-neutral-500">/ {c.limitValue ?? "∞"}</span>
                </div>
              </div>
            ))}
          </div>

          <div className="h-72 rounded-lg border border-neutral-200 bg-white p-4 dark:border-neutral-800 dark:bg-neutral-950">
            <ResponsiveContainer width="100%" height="100%">
              <BarChart data={chartData}>
                <XAxis dataKey="metric" />
                <YAxis />
                <Tooltip />
                <Bar dataKey="used" fill="#171717" radius={[4, 4, 0, 0]} />
              </BarChart>
            </ResponsiveContainer>
          </div>
        </>
      )}
    </div>
  );
}
