"use client";

import { useTenantQuery } from "@/hooks/use-tenant-query";
import { apiRequest } from "@/lib/api-client";

interface AuditLogItem {
  id: string;
  action: string;
  resourceType: string;
  resourceId?: string;
  createdAt: string;
}

export default function AuditLogsPage() {
  const { data, isLoading } = useTenantQuery<{ items: AuditLogItem[] }>(["audit-logs"], (orgId) =>
    apiRequest<{ items: AuditLogItem[] }>(`/api/v1/organizations/${orgId}/audit-logs?page=1&pageSize=50`),
  );

  return (
    <div className="space-y-4">
      <h1 className="text-2xl font-semibold">Audit Logs</h1>
      {isLoading ? (
        <p className="text-sm text-neutral-500">Loading audit logs...</p>
      ) : (
        <div className="overflow-hidden rounded-lg border border-neutral-200 bg-white dark:border-neutral-800 dark:bg-neutral-950">
          <table className="w-full text-left text-sm">
            <thead className="border-b border-neutral-200 bg-neutral-50 text-xs uppercase text-neutral-500 dark:border-neutral-800 dark:bg-neutral-900">
              <tr>
                <th className="px-4 py-3">Action</th>
                <th className="px-4 py-3">Resource</th>
                <th className="px-4 py-3">Timestamp</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-neutral-200 dark:divide-neutral-800">
              {(data?.items ?? []).map((log) => (
                <tr key={log.id}>
                  <td className="px-4 py-3 font-mono text-xs">{log.action}</td>
                  <td className="px-4 py-3 text-xs">{log.resourceType} {log.resourceId}</td>
                  <td className="px-4 py-3 text-xs text-neutral-500">{new Date(log.createdAt).toLocaleString()}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </div>
  );
}
