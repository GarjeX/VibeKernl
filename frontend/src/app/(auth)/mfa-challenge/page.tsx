"use client";

import { useRouter } from "next/navigation";
import { useState, type FormEvent } from "react";
import { ApiError, apiRequest } from "@/lib/api-client";
import { useTenantStore, type OrganizationSummary } from "@/stores/tenant-store";

export default function MfaChallengePage() {
  const router = useRouter();
  const [code, setCode] = useState("");
  const [error, setError] = useState<string | null>(null);

  async function onSubmit(e: FormEvent) {
    e.preventDefault();
    setError(null);
    const mfaChallengeToken = sessionStorage.getItem("mfa_challenge_token") ?? "";
    try {
      const res = await apiRequest<{ accessToken: string; user: { id: string; email: string } }>(
        "/api/v1/auth/mfa/challenge",
        {
          method: "POST",
          body: JSON.stringify({ mfaChallengeToken, code }),
        },
      );
      sessionStorage.removeItem("mfa_challenge_token");
      useTenantStore.getState().setAuth(res.accessToken, res.user);
      const orgs = await apiRequest<OrganizationSummary[]>("/api/v1/organizations");
      useTenantStore.getState().setOrganizations(orgs);
      if (orgs.length === 0) router.push("/onboarding");
      else {
        useTenantStore.getState().setActiveTenant(orgs[0].id, null);
        router.push(`/orgs/${orgs[0].id}`);
      }
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "Invalid MFA code.");
    }
  }

  return (
    <main className="flex min-h-screen items-center justify-center p-4">
      <div className="w-full max-w-md rounded-xl border border-neutral-200 bg-white p-6 shadow-sm dark:border-neutral-800 dark:bg-neutral-950">
        <h1 className="text-xl font-semibold">Two-Factor Authentication</h1>
        <p className="mt-1 text-sm text-neutral-500">Enter your 6-digit authenticator code or a backup code.</p>
        {error && <p className="mt-3 text-sm text-red-600">{error}</p>}
        <form onSubmit={onSubmit} className="mt-4 space-y-4">
          <input required placeholder="123456" value={code} onChange={(e) => setCode(e.target.value)}
            className="w-full rounded-md border border-neutral-300 px-3 py-2 text-sm dark:border-neutral-700 dark:bg-neutral-900" />
          <button type="submit" className="w-full rounded-md bg-neutral-900 px-4 py-2 text-sm text-white dark:bg-white dark:text-neutral-900">
            Verify
          </button>
        </form>
      </div>
    </main>
  );
}
