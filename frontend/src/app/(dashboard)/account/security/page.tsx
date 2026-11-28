"use client";

import { useEffect, useState } from "react";
import { apiRequest } from "@/lib/api-client";

interface SessionItem {
  id: string;
  ipAddress?: string;
  userAgent?: string;
  lastSeenAt: string;
}

export default function AccountSecurityPage() {
  const [sessions, setSessions] = useState<SessionItem[]>([]);
  const [mfaSecret, setMfaSecret] = useState<string | null>(null);
  const [totpCode, setTotpCode] = useState("");
  const [backupCodes, setBackupCodes] = useState<string[]>([]);

  useEffect(() => {
    apiRequest<SessionItem[]>("/api/v1/users/me/sessions").then(setSessions).catch(() => {});
  }, []);

  async function setupMfa() {
    const res = await apiRequest<{ secret: string }>("/api/v1/auth/mfa/setup", { method: "POST" });
    setMfaSecret(res.secret);
  }

  async function enableMfa() {
    const res = await apiRequest<{ backupCodes: string[] }>("/api/v1/auth/mfa/enable", {
      method: "POST",
      body: JSON.stringify({ code: totpCode }),
    });
    setBackupCodes(res.backupCodes);
  }

  async function revokeSession(id: string) {
    await apiRequest(`/api/v1/users/me/sessions/${id}`, { method: "DELETE" });
    setSessions((prev) => prev.filter((s) => s.id !== id));
  }

  return (
    <main className="mx-auto max-w-2xl space-y-6 p-6">
      <h1 className="text-2xl font-semibold">Account Security &amp; Sessions</h1>

      <section className="space-y-3 rounded-lg border border-neutral-200 bg-white p-4 dark:border-neutral-800 dark:bg-neutral-950">
        <h2 className="font-medium">Two-Factor Authentication (TOTP)</h2>
        {!mfaSecret ? (
          <button onClick={setupMfa} className="rounded-md bg-neutral-900 px-3 py-1.5 text-sm text-white dark:bg-white dark:text-neutral-900">
            Configure Authenticator
          </button>
        ) : (
          <div className="space-y-3 text-sm">
            <p>Secret: <code className="font-mono">{mfaSecret}</code></p>
            <div className="flex gap-2">
              <input placeholder="6-digit code" value={totpCode} onChange={(e) => setTotpCode(e.target.value)}
                className="rounded-md border border-neutral-300 px-3 py-1.5 dark:border-neutral-700 dark:bg-neutral-900" />
              <button onClick={enableMfa} className="rounded-md bg-neutral-900 px-3 py-1.5 text-white dark:bg-white dark:text-neutral-900">
                Enable MFA
              </button>
            </div>
            {backupCodes.length > 0 && (
              <div className="rounded bg-neutral-100 p-3 font-mono text-xs dark:bg-neutral-900">
                Backup codes: {backupCodes.join(", ")}
              </div>
            )}
          </div>
        )}
      </section>

      <section className="space-y-3 rounded-lg border border-neutral-200 bg-white p-4 dark:border-neutral-800 dark:bg-neutral-950">
        <h2 className="font-medium">Active Sessions</h2>
        <div className="space-y-2">
          {sessions.map((s) => (
            <div key={s.id} className="flex items-center justify-between border-b border-neutral-200 pb-2 text-xs dark:border-neutral-800">
              <div>
                <div className="font-medium">{s.ipAddress ?? "Unknown IP"}</div>
                <div className="text-neutral-500">{s.userAgent}</div>
              </div>
              <button onClick={() => revokeSession(s.id)} className="text-red-600 hover:underline">Revoke</button>
            </div>
          ))}
        </div>
      </section>
    </main>
  );
}
