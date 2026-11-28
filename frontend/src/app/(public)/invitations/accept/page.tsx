"use client";

import Link from "next/link";
import { useRouter, useSearchParams } from "next/navigation";
import { Suspense, useState } from "react";
import { ApiError, apiRequest } from "@/lib/api-client";
import { useTenantStore } from "@/stores/tenant-store";

function AcceptInvitationInner() {
  const params = useSearchParams();
  const router = useRouter();
  const token = params.get("token") ?? "";
  const accessToken = useTenantStore((s) => s.accessToken);
  const [error, setError] = useState<string | null>(null);
  const [status, setStatus] = useState<"idle" | "accepted" | "rejected">("idle");

  async function handleAccept() {
    setError(null);
    try {
      const res = await apiRequest<{ organizationId: string }>("/api/v1/invitations/accept", {
        method: "POST",
        body: JSON.stringify({ token }),
      });
      setStatus("accepted");
      useTenantStore.getState().setActiveTenant(res.organizationId, null);
      router.push(`/orgs/${res.organizationId}`);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "Failed to accept invitation.");
    }
  }

  async function handleReject() {
    setError(null);
    try {
      await apiRequest("/api/v1/invitations/reject", {
        method: "POST",
        body: JSON.stringify({ token }),
      });
      setStatus("rejected");
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "Failed to reject invitation.");
    }
  }

  return (
    <div className="w-full max-w-md rounded-xl border border-neutral-200 bg-white p-6 shadow-sm dark:border-neutral-800 dark:bg-neutral-950">
      <h1 className="text-xl font-semibold">Organization Invitation</h1>
      {!accessToken ? (
        <div className="mt-4 space-y-3 text-sm">
          <p className="text-neutral-600 dark:text-neutral-300">Please sign in to accept or reject this invitation.</p>
          <Link href="/login" className="inline-block rounded-md bg-neutral-900 px-4 py-2 text-white dark:bg-white dark:text-neutral-900">
            Sign in
          </Link>
        </div>
      ) : status === "rejected" ? (
        <p className="mt-4 text-sm text-neutral-600">Invitation declined.</p>
      ) : (
        <div className="mt-4 space-y-4">
          {error && <p className="text-sm text-red-600">{error}</p>}
          <div className="flex gap-3">
            <button onClick={handleAccept} className="flex-1 rounded-md bg-neutral-900 px-4 py-2 text-sm text-white dark:bg-white dark:text-neutral-900">
              Accept Invitation
            </button>
            <button onClick={handleReject} className="flex-1 rounded-md border border-neutral-300 px-4 py-2 text-sm dark:border-neutral-700">
              Decline
            </button>
          </div>
        </div>
      )}
    </div>
  );
}

export default function AcceptInvitationPage() {
  return (
    <main className="flex min-h-screen items-center justify-center p-4">
      <Suspense fallback={<p className="text-sm">Loading...</p>}>
        <AcceptInvitationInner />
      </Suspense>
    </main>
  );
}
