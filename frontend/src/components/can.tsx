"use client";

import type { ReactNode } from "react";
import { useTenantStore } from "@/stores/tenant-store";

interface CanProps {
  permission: string;
  children: ReactNode;
  fallback?: ReactNode;
}

export function Can({ permission, children, fallback = null }: CanProps) {
  const permissions = useTenantStore((s) => s.permissions);
  if (!permissions.includes(permission)) {
    return <>{fallback}</>;
  }
  return <>{children}</>;
}
