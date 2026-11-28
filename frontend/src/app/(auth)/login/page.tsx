"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useState, type FormEvent } from "react";
import { ApiError, apiRequest } from "@/lib/api-client";
import { useTenantStore, type OrganizationSummary } from "@/stores/tenant-store";

interface LoginResponse {
  accessToken: string | null;
  mfaRequired: boolean;
  mfaChallengeToken: string | null;
  user: { id: string; email: string; isPlatformAdmin?: boolean; platformRole?: string | null };
}

export default function LoginPage() {
  const router = useRouter();
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);

  async function onSubmit(e: FormEvent) {
    e.preventDefault();
    setError(null);
    setLoading(true);
    try {
      const res = await apiRequest<LoginResponse>("/api/v1/auth/login", {
        method: "POST",
        body: JSON.stringify({ email, password }),
      });

      if (res.mfaRequired && res.mfaChallengeToken) {
        sessionStorage.setItem("mfa_challenge_token", res.mfaChallengeToken);
        router.push("/mfa-challenge");
        return;
      }

      useTenantStore.getState().setAuth(res.accessToken, res.user);
      const orgs = await apiRequest<OrganizationSummary[]>("/api/v1/organizations");
      useTenantStore.getState().setOrganizations(orgs);

      if (orgs.length === 0) {
        router.push("/onboarding");
      } else {
        useTenantStore.getState().setActiveTenant(orgs[0].id, null);
        router.push(`/orgs/${orgs[0].id}`);
      }
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "Failed to sign in.");
    } finally {
      setLoading(false);
    }
  }

  return (
    <main className="flex min-h-screen items-center justify-center p-4">
      <div className="w-full max-w-md rounded-xl border border-neutral-200 bg-white p-6 shadow-sm dark:border-neutral-800 dark:bg-neutral-950">
        <h1 className="text-xl font-semibold">Sign in to VibeKernl</h1>
        <p className="mt-1 text-sm text-neutral-500">Enter your credentials to access your workspace.</p>

        {error && (
          <div role="alert" className="mt-4 rounded-md bg-red-50 p-3 text-sm text-red-700 dark:bg-red-950/50 dark:text-red-300">
            {error}
          </div>
        )}

        <form onSubmit={onSubmit} className="mt-4 space-y-4">
          <div>
            <label htmlFor="email" className="block text-sm font-medium">Email</label>
            <input
              id="email"
              type="email"
              required
              value={email}
              onChange={(e) => setEmail(e.target.value)}
              className="mt-1 w-full rounded-md border border-neutral-300 px-3 py-2 text-sm dark:border-neutral-700 dark:bg-neutral-900"
            />
          </div>
          <div>
            <label htmlFor="password" className="block text-sm font-medium">Password</label>
            <input
              id="password"
              type="password"
              required
              value={password}
              onChange={(e) => setPassword(e.target.value)}
              className="mt-1 w-full rounded-md border border-neutral-300 px-3 py-2 text-sm dark:border-neutral-700 dark:bg-neutral-900"
            />
          </div>
          <button
            type="submit"
            disabled={loading}
            className="w-full rounded-md bg-neutral-900 px-4 py-2 text-sm font-medium text-white hover:bg-neutral-800 disabled:opacity-50 dark:bg-white dark:text-neutral-900"
          >
            {loading ? "Signing in..." : "Sign in"}
          </button>
        </form>

        <div className="mt-4 flex justify-between text-xs text-neutral-500">
          <Link href="/signup" className="hover:underline">Create an account</Link>
          <Link href="/forgot-password" className="hover:underline">Forgot password?</Link>
        </div>
      </div>
    </main>
  );
}
