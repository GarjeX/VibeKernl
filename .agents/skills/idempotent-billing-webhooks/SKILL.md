---
name: idempotent-billing-webhooks
description: Use when implementing Stripe or Razorpay webhook handlers, deduplication, row-level locking, and out-of-order event protection.
---

# Idempotent & Order-Safe Billing Webhooks SOP

## 1. Signature Verification First

- Verify the raw request body signature (`Stripe-Signature` or `X-Razorpay-Signature`) before parsing or touching the database. Reject invalid signatures with `400 Bad Request` / `401 Unauthorized`.

## 2. Deduplication via Unique Constraint

Persist incoming webhook events in a `billing_webhook_events` table with a unique index on `(provider, provider_event_id)`:
- If insert violates unique constraint (`23505`), return `200 OK` immediately (already processed) without re-running side effects.

## 3. Row-Level Locking & Ordering Guard

Inside a PostgreSQL transaction:
1. Lock the target subscription row using `SELECT ... FOR UPDATE`:
   ```sql
   SELECT id, status, subscription_version, last_provider_event_at
   FROM subscriptions
   WHERE tenant_id = @tenantId AND provider_subscription_id = @subId
   FOR UPDATE;
   ```
2. Compare incoming `provider_event_created_at` (and/or `subscription_version`) against `last_provider_event_at`:
   - If `incomingEvent.CreatedAt < subscription.LastProviderEventAt`, mark the webhook event log as `IgnoredStale` and commit `200 OK` **without** mutating the subscription.
   - Otherwise, apply the state transition, update `last_provider_event_at` and increment `subscription_version`, and emit Wolverine outbox events.

## 4. Atomic Quota Updates

Never read-modify-write quotas in C#. Execute an atomic SQL update:
```sql
UPDATE usage_counters
SET used = used + @delta
WHERE tenant_id = @tid AND metric = @metric AND used + @delta <= quota_limit;
```
If affected rows == 0, return `Result.Failure("QuotaExceeded")`.
