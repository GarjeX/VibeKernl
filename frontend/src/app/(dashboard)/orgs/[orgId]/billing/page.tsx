"use client";

import { useState } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { useTenantMutation, useTenantQuery } from "@/hooks/use-tenant-query";
import { apiRequest } from "@/lib/api-client";
import { useTenantStore } from "@/stores/tenant-store";

interface PlanItem {
  id: string;
  code: string;
  name: string;
  monthlyPriceCents: number;
  annualPriceCents: number;
  trialDays: number;
}

interface SubscriptionSummary {
  subscription: {
    id: string;
    status: string;
    billingCycle: string;
    provider: string;
    currentPeriodEnd: string;
    cancelAtPeriodEnd: boolean;
  } | null;
  plan: PlanItem | null;
}

interface InvoiceItem {
  id: string;
  invoiceNumber: string;
  amountCents: number;
  currency: string;
  status: string;
  issuedAt: string;
}

export default function BillingPage() {
  const queryClient = useQueryClient();
  const activeOrgId = useTenantStore((s) => s.activeOrgId);
  const [annual, setAnnual] = useState(false);

  const { data: plans } = useTenantQuery<PlanItem[]>(["plans"], () =>
    apiRequest<PlanItem[]>("/api/v1/plans"),
  );

  const { data: subData } = useTenantQuery<SubscriptionSummary>(["subscription"], (orgId) =>
    apiRequest<SubscriptionSummary>(`/api/v1/organizations/${orgId}/billing/subscription`),
  );

  const { data: invoices } = useTenantQuery<InvoiceItem[]>(["invoices"], (orgId) =>
    apiRequest<InvoiceItem[]>(`/api/v1/organizations/${orgId}/billing/invoices`),
  );

  const checkout = useTenantMutation(
    (orgId, payload: { planCode: string; provider: string }) =>
      apiRequest<{ checkoutUrl: string }>(`/api/v1/organizations/${orgId}/billing/checkout`, {
        method: "POST",
        body: JSON.stringify({
          planCode: payload.planCode,
          billingCycle: annual ? "annual" : "monthly",
          provider: payload.provider,
          returnUrl: window.location.href,
        }),
      }),
    {
      onSuccess: () => {
        queryClient.invalidateQueries({ queryKey: ["orgs", activeOrgId, "subscription"] });
      },
    },
  );

  const openPortal = useTenantMutation((orgId) =>
    apiRequest<{ url: string }>(`/api/v1/organizations/${orgId}/billing/portal`, {
      method: "POST",
      body: JSON.stringify({ returnUrl: window.location.href }),
    }),
  );

  return (
    <div className="space-y-6">
      <div className="flex items-center justify-between">
        <h1 className="text-2xl font-semibold">Billing &amp; Plans</h1>
        <div className="flex items-center gap-3 text-sm">
          <button
            type="button"
            onClick={() => setAnnual((v) => !v)}
            className="rounded-md border border-neutral-300 px-3 py-1.5 dark:border-neutral-700"
          >
            Cycle: {annual ? "Annual (2 mo free)" : "Monthly"}
          </button>
          <button
            type="button"
            onClick={() => openPortal.mutate(undefined)}
            className="rounded-md bg-neutral-900 px-3 py-1.5 text-white dark:bg-white dark:text-neutral-900"
          >
            Billing Portal
          </button>
        </div>
      </div>

      <section className="rounded-lg border border-neutral-200 bg-white p-4 dark:border-neutral-800 dark:bg-neutral-950">
        <div className="text-xs text-neutral-500">Current Plan</div>
        <div className="mt-1 flex items-center gap-3">
          <span className="text-lg font-semibold">{subData?.plan?.name ?? "Free"}</span>
          <span className="rounded bg-neutral-100 px-2 py-0.5 text-xs dark:bg-neutral-800">
            {subData?.subscription?.status ?? "Active"}
          </span>
        </div>
      </section>

      <div className="grid gap-4 md:grid-cols-4">
        {(plans ?? []).map((p) => {
          const price = annual ? p.annualPriceCents : p.monthlyPriceCents;
          const isCurrent = subData?.plan?.code === p.code;
          return (
            <div key={p.id} className="flex flex-col justify-between rounded-lg border border-neutral-200 bg-white p-4 dark:border-neutral-800 dark:bg-neutral-950">
              <div>
                <h2 className="font-semibold">{p.name}</h2>
                <div className="mt-2 text-2xl font-bold">
                  ${(price / 100).toFixed(0)}
                  <span className="text-xs font-normal text-neutral-500">/{annual ? "yr" : "mo"}</span>
                </div>
                {p.trialDays > 0 && (
                  <p className="mt-1 text-xs text-neutral-500">{p.trialDays}-day free trial</p>
                )}
              </div>
              <div className="mt-4 flex gap-2">
                <button
                  type="button"
                  disabled={isCurrent}
                  onClick={() => checkout.mutate({ planCode: p.code, provider: "Stripe" })}
                  className="flex-1 rounded-md bg-neutral-900 px-2 py-1.5 text-xs text-white disabled:opacity-40 dark:bg-white dark:text-neutral-900"
                >
                  {isCurrent ? "Current" : "Stripe"}
                </button>
                <button
                  type="button"
                  disabled={isCurrent}
                  onClick={() => checkout.mutate({ planCode: p.code, provider: "Razorpay" })}
                  className="flex-1 rounded-md border border-neutral-300 px-2 py-1.5 text-xs disabled:opacity-40 dark:border-neutral-700"
                >
                  Razorpay
                </button>
              </div>
            </div>
          );
        })}
      </div>

      <section className="overflow-hidden rounded-lg border border-neutral-200 bg-white dark:border-neutral-800 dark:bg-neutral-950">
        <div className="border-b border-neutral-200 px-4 py-3 font-medium dark:border-neutral-800">Invoice History</div>
        <table className="w-full text-left text-sm">
          <thead className="border-b border-neutral-200 bg-neutral-50 text-xs uppercase text-neutral-500 dark:border-neutral-800 dark:bg-neutral-900">
            <tr>
              <th className="px-4 py-2">Invoice</th>
              <th className="px-4 py-2">Amount</th>
              <th className="px-4 py-2">Status</th>
              <th className="px-4 py-2">Issued</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-neutral-200 dark:divide-neutral-800">
            {(invoices ?? []).map((inv) => (
              <tr key={inv.id}>
                <td className="px-4 py-2 font-mono text-xs">{inv.invoiceNumber}</td>
                <td className="px-4 py-2">{(inv.amountCents / 100).toFixed(2)} {inv.currency}</td>
                <td className="px-4 py-2">{inv.status}</td>
                <td className="px-4 py-2 text-xs text-neutral-500">{new Date(inv.issuedAt).toLocaleDateString()}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </section>
    </div>
  );
}
