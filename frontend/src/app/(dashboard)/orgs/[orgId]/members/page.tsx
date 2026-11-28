"use client";

import { useState, type FormEvent } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { useTenantMutation, useTenantQuery } from "@/hooks/use-tenant-query";
import { apiRequest } from "@/lib/api-client";
import { useTenantStore } from "@/stores/tenant-store";

interface MemberItem {
  membershipId: string;
  email: string;
  fullName: string;
  status: string;
  roles: { roleId: string; roleName: string }[];
}

interface RoleItem {
  id: string;
  name: string;
}

export default function MembersPage() {
  const queryClient = useQueryClient();
  const activeOrgId = useTenantStore((s) => s.activeOrgId);
  const [inviteEmail, setInviteEmail] = useState("");
  const [inviteRoleId, setInviteRoleId] = useState("");

  const { data: membersData } = useTenantQuery<{ items: MemberItem[] }>(["members"], (orgId) =>
    apiRequest<{ items: MemberItem[] }>(`/api/v1/organizations/${orgId}/members?page=1&pageSize=50`),
  );

  const { data: roles } = useTenantQuery<RoleItem[]>(["roles"], (orgId) =>
    apiRequest<RoleItem[]>(`/api/v1/organizations/${orgId}/roles`),
  );

  const inviteMutation = useTenantMutation(
    (orgId, payload: { email: string; roleId: string }) =>
      apiRequest(`/api/v1/organizations/${orgId}/invitations`, {
        method: "POST",
        body: JSON.stringify(payload),
      }),
    {
      onSuccess: () => {
        setInviteEmail("");
        queryClient.invalidateQueries({ queryKey: ["orgs", activeOrgId, "members"] });
      },
    },
  );

  function onInvite(e: FormEvent) {
    e.preventDefault();
    const roleId = inviteRoleId || roles?.[0]?.id;
    if (!roleId) return;
    inviteMutation.mutate({ email: inviteEmail, roleId });
  }

  return (
    <div className="space-y-6">
      <h1 className="text-2xl font-semibold">Members &amp; Invitations</h1>

      <form onSubmit={onInvite} className="flex flex-wrap gap-3 rounded-lg border border-neutral-200 bg-white p-4 dark:border-neutral-800 dark:bg-neutral-950">
        <input type="email" required placeholder="colleague@company.com" value={inviteEmail}
          onChange={(e) => setInviteEmail(e.target.value)}
          className="flex-1 rounded-md border border-neutral-300 px-3 py-2 text-sm dark:border-neutral-700 dark:bg-neutral-900" />
        <select value={inviteRoleId} onChange={(e) => setInviteRoleId(e.target.value)}
          className="rounded-md border border-neutral-300 px-3 py-2 text-sm dark:border-neutral-700 dark:bg-neutral-900">
          {(roles ?? []).map((r) => (
            <option key={r.id} value={r.id}>{r.name}</option>
          ))}
        </select>
        <button type="submit" className="rounded-md bg-neutral-900 px-4 py-2 text-sm text-white dark:bg-white dark:text-neutral-900">
          Send Invite
        </button>
      </form>

      <div className="overflow-hidden rounded-lg border border-neutral-200 bg-white dark:border-neutral-800 dark:bg-neutral-950">
        <table className="w-full text-left text-sm">
          <thead className="border-b border-neutral-200 bg-neutral-50 text-xs uppercase text-neutral-500 dark:border-neutral-800 dark:bg-neutral-900">
            <tr>
              <th className="px-4 py-3">Name</th>
              <th className="px-4 py-3">Email</th>
              <th className="px-4 py-3">Roles</th>
              <th className="px-4 py-3">Status</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-neutral-200 dark:divide-neutral-800">
            {(membersData?.items ?? []).map((m) => (
              <tr key={m.membershipId}>
                <td className="px-4 py-3 font-medium">{m.fullName}</td>
                <td className="px-4 py-3 text-neutral-500">{m.email}</td>
                <td className="px-4 py-3">{m.roles.map((r) => r.roleName).join(", ")}</td>
                <td className="px-4 py-3">{m.status}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </div>
  );
}
