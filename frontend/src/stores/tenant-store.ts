import { create } from "zustand";

export interface OrganizationSummary {
  id: string;
  name: string;
  slug: string;
  status: string;
  membershipId?: string;
}

export interface AuthUser {
  id: string;
  email: string;
  isPlatformAdmin?: boolean;
  platformRole?: string | null;
}

interface TenantState {
  accessToken: string | null;
  user: AuthUser | null;
  activeOrgId: string | null;
  activeScopeId: string | null;
  organizations: OrganizationSummary[];
  permissions: string[];
  setAuth: (accessToken: string | null, user: AuthUser | null) => void;
  setOrganizations: (organizations: OrganizationSummary[]) => void;
  setActiveTenant: (orgId: string | null, scopeId?: string | null) => void;
  setPermissions: (permissions: string[]) => void;
  reset: () => void;
}

export const useTenantStore = create<TenantState>((set) => ({
  accessToken: null,
  user: null,
  activeOrgId: null,
  activeScopeId: null,
  organizations: [],
  permissions: [],
  setAuth: (accessToken, user) => set({ accessToken, user }),
  setOrganizations: (organizations) => set({ organizations }),
  setActiveTenant: (orgId, scopeId = null) =>
    set({ activeOrgId: orgId, activeScopeId: scopeId }),
  setPermissions: (permissions) => set({ permissions }),
  reset: () =>
    set({
      accessToken: null,
      user: null,
      activeOrgId: null,
      activeScopeId: null,
      organizations: [],
      permissions: [],
    }),
}));
