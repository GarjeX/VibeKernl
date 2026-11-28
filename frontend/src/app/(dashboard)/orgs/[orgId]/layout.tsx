"use client";

import Link from "next/link";
import { useParams, useRouter } from "next/navigation";
import { useTheme } from "next-themes";
import { useEffect, type ReactNode } from "react";
import { Building2, Layers, LogOut, Moon, ScrollText, Settings, Shield, Sun, Users } from "lucide-react";
import { useSwitchOrganization, useTenantQuery } from "@/hooks/use-tenant-query";
import { apiRequest } from "@/lib/api-client";
import { useTenantStore, type OrganizationSummary } from "@/stores/tenant-store";

interface ScopeItem {
  id: string;
  name: string;
  code: string;
}

export default function OrgDashboardLayout({ children }: { children: ReactNode }) {
  const params = useParams<{ orgId: string }>();
  const router = useRouter();
  const { theme, setTheme } = useTheme();
  const switchOrg = useSwitchOrganization();

  const organizations = useTenantStore((s) => s.organizations);
  const activeOrgId = useTenantStore((s) => s.activeOrgId);
  const activeScopeId = useTenantStore((s) => s.activeScopeId);
  const user = useTenantStore((s) => s.user);

  useEffect(() => {
    if (params.orgId && params.orgId !== activeOrgId) {
      useTenantStore.getState().setActiveTenant(params.orgId, null);
    }
  }, [params.orgId, activeOrgId]);

  useEffect(() => {
    if (useTenantStore.getState().accessToken && organizations.length === 0) {
      apiRequest<OrganizationSummary[]>("/api/v1/organizations")
        .then((orgs) => useTenantStore.getState().setOrganizations(orgs))
        .catch(() => {});
    }
  }, [organizations.length]);

  const { data: scopes } = useTenantQuery<ScopeItem[]>(["scopes"], (orgId) =>
    apiRequest<ScopeItem[]>(`/api/v1/organizations/${orgId}/scopes`),
  );

  async function handleLogout() {
    await apiRequest("/api/v1/auth/logout", { method: "POST" }).catch(() => {});
    useTenantStore.getState().reset();
    router.push("/login");
  }

  const navItems = [
    { href: `/orgs/${params.orgId}`, label: "Overview", icon: Building2 },
    { href: `/orgs/${params.orgId}/scopes`, label: "Sub-Scopes", icon: Layers },
    { href: `/orgs/${params.orgId}/members`, label: "Members", icon: Users },
    { href: `/orgs/${params.orgId}/roles`, label: "Roles & RBAC", icon: Shield },
    { href: `/orgs/${params.orgId}/audit-logs`, label: "Audit Logs", icon: ScrollText },
    { href: `/orgs/${params.orgId}/settings`, label: "Settings", icon: Settings },
  ];

  return (
    <div className="flex min-h-screen bg-neutral-50 dark:bg-neutral-900">
      <aside className="hidden w-64 flex-col border-r border-neutral-200 bg-white p-4 md:flex dark:border-neutral-800 dark:bg-neutral-950">
        <div className="mb-4 font-semibold tracking-tight">VibeKernl</div>

        <label className="text-xs font-medium text-neutral-500">Organization</label>
        <select
          aria-label="Organization Switcher"
          value={params.orgId}
          onChange={(e) => switchOrg(e.target.value)}
          className="mt-1 mb-3 w-full rounded-md border border-neutral-300 bg-transparent px-2 py-1.5 text-sm dark:border-neutral-700"
        >
          {organizations.map((org) => (
            <option key={org.id} value={org.id}>
              {org.name}
            </option>
          ))}
        </select>

        <label className="text-xs font-medium text-neutral-500">Sub-Scope</label>
        <select
          aria-label="Sub-Scope Selector"
          value={activeScopeId ?? ""}
          onChange={(e) => useTenantStore.getState().setActiveTenant(params.orgId, e.target.value || null)}
          className="mt-1 mb-6 w-full rounded-md border border-neutral-300 bg-transparent px-2 py-1.5 text-sm dark:border-neutral-700"
        >
          <option value="">All Organization</option>
          {(scopes ?? []).map((s) => (
            <option key={s.id} value={s.id}>
              {s.name} ({s.code})
            </option>
          ))}
        </select>

        <nav className="flex-1 space-y-1">
          {navItems.map((item) => {
            const Icon = item.icon;
            return (
              <Link
                key={item.href}
                href={item.href}
                className="flex items-center gap-2 rounded-md px-3 py-2 text-sm text-neutral-700 hover:bg-neutral-100 dark:text-neutral-300 dark:hover:bg-neutral-800"
              >
                <Icon className="h-4 w-4" />
                {item.label}
              </Link>
            );
          })}
        </nav>

        <div className="border-t border-neutral-200 pt-3 dark:border-neutral-800">
          <Link href="/account/security" className="block truncate text-xs text-neutral-500 hover:underline">
            {user?.email ?? "Account Security"}
          </Link>
        </div>
      </aside>

      <div className="flex flex-1 flex-col">
        <header className="flex h-14 items-center justify-between border-b border-neutral-200 bg-white px-6 dark:border-neutral-800 dark:bg-neutral-950">
          <div className="text-sm font-medium">Workspace: {params.orgId}</div>
          <div className="flex items-center gap-3">
            <button
              type="button"
              aria-label="Toggle theme"
              onClick={() => setTheme(theme === "dark" ? "light" : "dark")}
              className="rounded-md p-2 hover:bg-neutral-100 dark:hover:bg-neutral-800"
            >
              {theme === "dark" ? <Sun className="h-4 w-4" /> : <Moon className="h-4 w-4" />}
            </button>
            <button
              type="button"
              onClick={handleLogout}
              className="flex items-center gap-1 rounded-md border border-neutral-300 px-3 py-1.5 text-xs hover:bg-neutral-100 dark:border-neutral-700 dark:hover:bg-neutral-800"
            >
              <LogOut className="h-3.5 w-3.5" />
              Sign out
            </button>
          </div>
        </header>
        <main className="flex-1 p-6">{children}</main>
      </div>
    </div>
  );
}
