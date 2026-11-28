"use client";

import { useState } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { useTenantMutation, useTenantQuery } from "@/hooks/use-tenant-query";
import { apiRequest } from "@/lib/api-client";
import { useTenantStore } from "@/stores/tenant-store";

interface PrefItem {
  category: string;
  inAppEnabled: boolean;
  emailEnabled: boolean;
}

const CATEGORIES = ["quota", "billing", "security", "system"];

export default function NotificationSettingsPage() {
  const queryClient = useQueryClient();
  const activeOrgId = useTenantStore((s) => s.activeOrgId);
  const [savedMsg, setSavedMsg] = useState<string | null>(null);

  const { data: prefs } = useTenantQuery<PrefItem[]>(["notification-prefs"], (orgId) =>
    apiRequest<PrefItem[]>(`/api/v1/organizations/${orgId}/notifications/preferences`),
  );

  const savePref = useTenantMutation(
    (orgId, payload: PrefItem) =>
      apiRequest(`/api/v1/organizations/${orgId}/notifications/preferences`, {
        method: "PUT",
        body: JSON.stringify(payload),
      }),
    {
      onSuccess: () => {
        setSavedMsg("Preferences updated.");
        queryClient.invalidateQueries({ queryKey: ["orgs", activeOrgId, "notification-prefs"] });
      },
    },
  );

  return (
    <div className="max-w-xl space-y-4">
      <h1 className="text-2xl font-semibold">Notification Preferences</h1>
      {savedMsg && <p className="text-sm text-green-600">{savedMsg}</p>}
      <div className="space-y-3">
        {CATEGORIES.map((cat) => {
          const existing = (prefs ?? []).find((p) => p.category === cat) ?? {
            category: cat,
            inAppEnabled: true,
            emailEnabled: true,
          };
          return (
            <div key={cat} className="flex items-center justify-between rounded-lg border border-neutral-200 bg-white p-4 dark:border-neutral-800 dark:bg-neutral-950">
              <span className="font-medium capitalize">{cat}</span>
              <div className="flex gap-4 text-sm">
                <label className="flex items-center gap-1.5">
                  <input
                    type="checkbox"
                    checked={existing.inAppEnabled}
                    onChange={(e) =>
                      savePref.mutate({ ...existing, inAppEnabled: e.target.checked })
                    }
                  />
                  In-App
                </label>
                <label className="flex items-center gap-1.5">
                  <input
                    type="checkbox"
                    checked={existing.emailEnabled}
                    onChange={(e) =>
                      savePref.mutate({ ...existing, emailEnabled: e.target.checked })
                    }
                  />
                  Email
                </label>
              </div>
            </div>
          );
        })}
      </div>
    </div>
  );
}
