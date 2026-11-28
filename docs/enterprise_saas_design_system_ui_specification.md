# Enterprise Multi-Tenant SaaS — UI & Design System Specification (`design.md`)

**Version:** 1.0

**Stack:** Next.js 16 (App Router) · React 19 · Tailwind CSS v4 (`@theme`) · shadcn/ui (Radix Primitives) · Motion (`motion/react`) · Lucide Icons · Geist / Inter Typography

**Aesthetic Direction:** Precision Enterprise Minimalism (Linear / Vercel / Raycast caliber) — high information density without visual clutter, tactile micro-interactions, OKLCH perceptual color harmony, and zero-flicker runtime white-label theming.

## 1. Core Design Philosophy

1. **Content-First Restraint:** Chrome, borders, and shadows exist solely to establish hierarchy. Use `1px` hairline borders (`--border`) and subtle luminance shifts (`--bg-surface` vs. `--bg-elevated`) rather than heavy drop shadows or saturated fills.

2. **Perceptual Color Science (`OKLCH`):** All color tokens are defined in `oklch(L C H)` space so lightness and contrast remain mathematically consistent across Light Mode, Dark Mode, and custom tenant white-label brand hues.

3. **Runtime Tenant White-Labeling:** Tenants can customize their primary brand hue, border radius scale, and logo at runtime. Overrides inject CSS custom properties onto `:root` / `[data-tenant-theme]` without rebuilding CSS or causing hydration flicker.

4. **Purposeful, GPU-Accelerated Motion:** Animations communicate spatial continuity (drawer origins, org-switch transitions, optimistic row updates) using `transform` and `opacity` only—never layout-thrashing properties (`width`, `height`, `top`, `left`).

5. **Multi-Domain Adaptability:** Layout primitives cleanly support dense operational tables (Tally ledgers, attendance punches), spatial kanban/trees (Jira boards, BMS building hierarchies), and clean public catalogs (Store price lists).

## 2. Color System & Semantic Tokens (Tailwind CSS v4 + OKLCH)

Define all tokens inside `src/styles/tokens.css` using Tailwind v4's `@theme inline` directive so utilities (`bg-surface`, `text-fg-muted`, `border-hairline`) map directly to CSS variables.

### 2.1 Neutral Surface Ladder (Slate-Tinted Neutral)

Subtle cool undertone ($C = 0.006$, $H = 260$) prevents stark `#000000` / `#FFFFFF` eye strain while keeping text razor-sharp.

| Token | Light Mode (`oklch`) | Dark Mode (`oklch`) | Usage | 
| ----- | ----- | ----- | ----- | 
| `--bg-canvas` | `oklch(0.985 0.003 260)` | `oklch(0.135 0.008 260)` | App shell & page backdrop | 
| `--bg-surface` | `oklch(1.000 0.000 0)` | `oklch(0.165 0.009 260)` | Primary cards, tables, panels | 
| `--bg-elevated` | `oklch(0.992 0.003 260)` | `oklch(0.205 0.011 260)` | Popovers, dropdowns, command palette | 
| `--bg-subtle` | `oklch(0.962 0.005 260)` | `oklch(0.235 0.012 260)` | Table headers, hover states, skeleton base | 
| `--bg-active` | `oklch(0.935 0.008 260)` | `oklch(0.275 0.014 260)` | Selected sidebar items, active pills | 

### 2.2 Typography & Icon Ink Tokens (WCAG AAA / AA+)

| Token | Light Mode (`oklch`) | Dark Mode (`oklch`) | Contrast Target | Usage | 
| ----- | ----- | ----- | ----- | ----- | 
| `--fg-primary` | `oklch(0.175 0.012 260)` | `oklch(0.965 0.004 260)` | $\ge 13:1$ | Headings, primary data values, active labels | 
| `--fg-secondary` | `oklch(0.420 0.012 260)` | `oklch(0.740 0.008 260)` | $\ge 6.5:1$ | Descriptions, table secondary columns | 
| `--fg-muted` | `oklch(0.560 0.010 260)` | `oklch(0.540 0.008 260)` | $\ge 4.5:1$ | Placeholders, timestamps, metadata | 
| `--fg-disabled` | `oklch(0.700 0.006 260)` | `oklch(0.380 0.006 260)` | — | Disabled controls | 

### 2.3 Hairline Borders & Rings

| Token | Light Mode (`oklch`) | Dark Mode (`oklch`) | Usage | 
| ----- | ----- | ----- | ----- | 
| `--border-hairline` | `oklch(0.910 0.006 260)` | `oklch(0.255 0.010 260)` | Card outlines, table dividers, sidebar edge | 
| `--border-strong` | `oklch(0.830 0.008 260)` | `oklch(0.340 0.012 260)` | Input borders, interactive control outlines | 
| `--ring-focus` | `oklch(from var(--brand-primary) l c h / 0.35)` | `oklch(from var(--brand-primary) l c h / 0.45)` | Keyboard `:focus-visible` halo (`2px` offset) | 

### 2.4 Brand & White-Label Dynamic Accent Tokens

By deriving brand shades dynamically from `--brand-hue` (default `258` — Electric Indigo) and `--brand-chroma` (default `0.19`), **changing a single variable re-themes the entire application** with guaranteed accessible foreground contrast.

```
:root {
  --brand-hue: 258;
  --brand-chroma: 0.19;

  /* Light mode primary */
  --brand-primary: oklch(0.54 var(--brand-chroma) var(--brand-hue));
  --brand-primary-hover: oklch(0.48 var(--brand-chroma) var(--brand-hue));
  --brand-primary-fg: oklch(0.99 0.005 var(--brand-hue));
  --brand-tint: oklch(0.95 0.03 var(--brand-hue));
  --brand-tint-fg: oklch(0.42 0.14 var(--brand-hue));
}

.dark {
  /* Dark mode primary automatically lifts lightness for contrast */
  --brand-primary: oklch(0.68 var(--brand-chroma) var(--brand-hue));
  --brand-primary-hover: oklch(0.74 var(--brand-chroma) var(--brand-hue));
  --brand-primary-fg: oklch(0.14 0.02 var(--brand-hue));
  --brand-tint: oklch(0.24 0.05 var(--brand-hue));
  --brand-tint-fg: oklch(0.84 0.11 var(--brand-hue));
}

```

### 2.5 Semantic Status Tokens (With Subtle Translucent Badges)

| Status | Light Fill (`--status-*-bg`) | Light Ink (`--status-*-fg`) | Dark Fill (`--status-*-bg`) | Dark Ink (`--status-*-fg`) | 
| ----- | ----- | ----- | ----- | ----- | 
| **Success** (Active, Paid, Synced) | `oklch(0.95 0.04 155)` | `oklch(0.40 0.13 155)` | `oklch(0.23 0.05 155)` | `oklch(0.80 0.13 155)` | 
| **Warning** (Trial, Pending, Rate-Limited) | `oklch(0.96 0.05 80)` | `oklch(0.45 0.13 75)` | `oklch(0.24 0.05 75)` | `oklch(0.84 0.13 80)` | 
| **Danger** (Suspended, Failed, Revoked) | `oklch(0.95 0.04 25)` | `oklch(0.46 0.17 25)` | `oklch(0.24 0.06 25)` | `oklch(0.80 0.15 25)` | 
| **Info** (Beta, Feature Flag, System) | `oklch(0.95 0.03 240)` | `oklch(0.44 0.13 240)` | `oklch(0.23 0.05 240)` | `oklch(0.82 0.12 240)` | 

### 2.6 Curated Theme Presets (Selectable in Org Branding & User Preferences)

1. **Obsidian Indigo (Default):** `--brand-hue: 258`, `--brand-chroma: 0.19` — Crisp architectural indigo.

2. **Emerald Ledger (Finance / Tally):** `--brand-hue: 162`, `--brand-chroma: 0.16` — Calm, authoritative forest-teal.

3. **Cobalt Blueprint (Construction / BMS):** `--brand-hue: 235`, `--brand-chroma: 0.18` — High-clarity engineering blue.

4. **Graphite Monochrome (Ultra-Minimal):** `--brand-hue: 260`, `--brand-chroma: 0.01` — Pure black/white contrast with zero chromatic distraction.

5. **Amber Terracotta (Retail / Storefront):** `--brand-hue: 45`, `--brand-chroma: 0.17` — Warm, high-energy commerce accent.

## 3. Typography & Spatial Scale

### 3.1 Font Stack

* **Sans (`--font-sans`):** `Geist Sans` (fallback: `Inter`, `system-ui`, `sans-serif`) with `font-feature-settings: "cv02", "cv03", "cv04", "cv11"`.

* **Monospace (`--font-mono`):** `Geist Mono` (fallback: `JetBrains Mono`, `monospace`) — mandatory for UUIDs, API keys, webhook signatures, Tally voucher numbers, invoice amounts, and sequence keys (`PROJ-104`).

* **Numeric Alignment:** Apply `tabular-nums` (`font-variant-numeric: tabular-nums`) to **all** table numbers, currency values, timestamps, quota meters, and pagination counters so digits never jitter horizontally when live data updates.

### 3.2 Type Scale (Compact Enterprise Density)

| Role | Size / Line-Height | Weight | Tracking | Usage | 
| ----- | ----- | ----- | ----- | ----- | 
| **Page Title** | `1.25rem` (`20px`) / `1.75rem` | `600` (SemiBold) | `-0.02em` | Top header page title | 
| **Section Heading** | `0.9375rem` (`15px`) / `1.375rem` | `600` (SemiBold) | `-0.01em` | Card headers, settings groups | 
| **Body Default** | `0.875rem` (`14px`) / `1.375rem` | `400` (Regular) | `0em` | Standard UI copy, form labels, paragraphs | 
| **Table / Dense UI** | `0.8125rem` (`13px`) / `1.25rem` | `400` / `500` | `0em` | Data table cells, dropdown items, sidebar links | 
| **Micro / Badge / Kbd** | `0.6875rem` (`11px`) / `1rem` | `500` (Medium) | `+0.02em` | Status pills, uppercase table column headers, `⌘K` hints | 

### 3.3 Spacing, Radius & Density Modes

* **Base Grid:** `4px` (`0.25rem`).

* **Border Radius Scale (White-Label Configurable):**

  * `Sharp` (Enterprise Technical): `--radius-sm: 4px`, `--radius-md: 6px`, `--radius-lg: 8px`

  * `Balanced` (Default): `--radius-sm: 6px`, `--radius-md: 8px`, `--radius-lg: 12px`

  * `Soft` (Consumer / Retail): `--radius-sm: 8px`, `--radius-md: 12px`, `--radius-lg: 16px`

* **Density Toggle (`Comfortable` vs. `Compact`):**

  * `Comfortable`: Table row height `44px`, input height `36px`, card padding `20px`.

  * `Compact`: Table row height `34px`, input height `32px`, card padding `14px` (ideal for Tally dashboards, Jira backlogs, and audit logs).

## 4. Motion & Micro-Interaction Specification

Powered by **Motion (`motion/react`)** paired with CSS `@starting-style` / transitions for lightweight primitives.

### 4.1 Motion Tokens & Physics

```
// src/lib/motion.ts
export const MOTION_EASE = {
  /** Standard UI transitions: snappy start, silk deceleration */
  outQuint: [0.22, 1, 0.36, 1] as const,
  /** Exiting elements: quick, non-lingering exit */
  inQuad: [0.55, 0.085, 0.68, 0.53] as const,
  /** Spring for tactile toggles, active tabs, and drag-and-drop */
  tactileSpring: { type: "spring", stiffness: 520, damping: 36, mass: 0.8 } as const,
  /** Gentle spring for slide-over drawers and modals */
  panelSpring: { type: "spring", stiffness: 420, damping: 38, mass: 0.9 } as const,
};

export const MOTION_DURATION = {
  instant: 0.1,   // Hover, button press, checkbox
  fast: 0.16,     // Dropdowns, tooltips, popovers
  normal: 0.24,   // Page crossfade, drawer slide, tab indicator
  slow: 0.36,     // Onboarding step transitions, initial chart reveal
};

```

### 4.2 Signature Micro-Interactions (Must-Have Polish)

1. **Shared-Layout Tab & Sidebar Pill (`layoutId`):** Use Framer/Motion `layoutId="active-nav-pill"` with `tactileSpring` so the active indicator glides smoothly between navigation items or horizontal sub-tabs.

2. **Tenant Switch Crossfade & Skeleton Guard:** When switching organizations via the Organization Switcher:

   * The main workspace container fades to `opacity: 0.45` with a subtle top progress shimmer bar (`height: 2px`, `--brand-primary`) while new tenant queries resolve.

   * Once verified data arrives for the new `organizationId`, content crossfades in (`y: 4 -> 0`, `opacity: 0 -> 1`, `160ms`).

3. **Command Palette (`⌘K` / `Ctrl+K`):** Scale `0.97 -> 1.0`, `opacity: 0 -> 1` over `150ms` (`outQuint`) with backdrop blur `backdrop-blur-xs`. Supports instant keyboard navigation across Organizations, Sub-Scopes (Projects/Branches/Units), Settings, and Quick Actions.

4. **Slide-Over Detail Drawers:** Clicking an audit log row, member, or invoice opens a right-aligned `480px`–`640px` sheet (`x: "100%" -> 0%`, `panelSpring`) rather than navigating away and losing table scroll/filter state.

5. **Tactile Button Press:** Primary and secondary buttons apply `active:scale-[0.985]` (`transition-transform duration-100`).

6. **Reduced Motion Compliance:** Wrap the app root in `<MotionConfig reducedMotion="user">` so users with `prefers-reduced-motion: reduce` get instant opacity transitions without spatial movement.

## 5. Application Shell & Layout Architecture

### 5.1 Multi-Tenant Workspace Frame

* **Collapsible Left Sidebar (`248px` expanded / `60px` icon-rail collapsed):**

  * **Top Slot:** **Organization Switcher** (displays Org Logo/Monogram + Org Name + Plan Pill + Sub-Scope selector if the product uses Projects/Branches/Units).

  * **Middle Slot:** Permission-filtered navigation grouped into clean sections (`Workspace`, `Operations`, `Administration`). Hidden automatically if the user lacks `module.view` permission.

  * **Bottom Slot:** Quota usage mini-meter (if >75% utilized), Help/Command Palette trigger (`⌘K`), and User Profile menu (Theme toggle, Density toggle, Security settings, Logout).

* **Sticky Top Header (`52px` height):**

  * Left: Sidebar collapse toggle + Dynamic Breadcrumbs (`Org Name / Sub-Scope / Current Page`).

  * Right: Global Search / `⌘K` trigger, Real-time Notification Bell (with animated unread dot), and primary contextual CTA button.

* **Super Admin Mode Banner:** When viewing `/platform/*` routes (or during audited Support Impersonation), display a persistent `28px` top status strip in high-contrast warning amber (`PLATFORM ADMIN MODE` or `IMPERSONATING: Acme Corp — Expires in 14:22`) so administrators never confuse platform vs. tenant context.

## 6. Core Reusable Component Patterns

All components wrap **shadcn/ui** primitives with enterprise multi-tenant ergonomics:

### 6.1 Enterprise Data Table (`<DataTable />`)

* **Sticky Header & First Column:** Horizontal scrolling never hides the primary identifier column.

* **Integrated Toolbar:** Debounced search input, faceted multi-select filter chips (Status, Role, Date Range), active filter reset button, Density toggle, Column visibility picker, and Export CSV action.

* **States:**

  * *Loading:* Row-matched shimmer skeletons (never a centered spinner replacing the whole table).

  * *Empty (No Data Yet):* Centered minimal illustration/icon, clear value statement, and single primary action button.

  * *Empty (Filtered):* *"No records match your current filters"* with one-click **Clear Filters** button.

  * *Error:* Inline RFC 9457 Problem Details alert banner with correlation ID copy button and **Retry** action.

### 6.2 Multi-Step & Resumable Onboarding Wizard

* Clean split-pane or centered `640px` card with segmented progress bar, keyboard-friendly inputs, instant Zod validation on blur, and automatic draft persistence indicator (*"Saved"* badge).

### 6.3 Quota & Usage Meters

* Segmented linear bar (`6px` height, rounded-full):

  * `< 75%`: `--brand-primary`

  * `75% – 94%`: `--status-warning-fg`

  * `>= 95%`: `--status-danger-fg` + contextual **Upgrade Plan** inline link.

### 6.4 White-Label Theme Provider (`<TenantThemeProvider />`)

* Reads tenant branding config (`brandHue`, `brandChroma`, `radiusPreset`, `logoUrl`, `faviconUrl`, `customCssVars`) from initial server layout props.

* Injects a server-rendered `<style id="tenant-theme-vars">` tag in `<head>` so white-labeled colors apply on **First Contentful Paint (0ms flash of default theme)**.

* Includes a live **Theme Studio Preview** inside Organization Settings where admins can drag a Hue slider, test Light/Dark contrast automatically (with WCAG contrast pass/fail indicator), and preview buttons, badges, and charts in real time before saving.

## 7. File & Folder Structure (`frontend/src/`)

```
frontend/src/
  styles/
    globals.css             # Tailwind v4 @import + base resets
    tokens.css              # OKLCH light/dark variables & @theme inline mapping
  lib/
    motion.ts               # Standard easing curves, springs, and variants
    theme-engine.ts         # OKLCH contrast checker & tenant CSS variable generator
  providers/
    theme-provider.tsx      # next-themes + TenantThemeProvider + MotionConfig
  components/
    ui/                     # Customized shadcn/ui primitives (Button, Badge, Dialog, Sheet, etc.)
    shell/
      app-shell.tsx         # Responsive sidebar + sticky header + impersonation banner
      org-switcher.tsx      # Multi-org + Sub-Scope switcher with keyboard navigation
      command-palette.tsx   # Global Cmd+K search & quick actions
    data-display/
      data-table.tsx        # TanStack Table v8 wrapper with sticky cols, filters & skeletons
      stat-card.tsx         # KPI metric card with tabular-nums & sparkline support
      status-badge.tsx      # Semantic OKLCH status pill with subtle dot indicator
      empty-state.tsx       # Standardized empty & filtered-empty views
    feedback/
      problem-alert.tsx     # RFC 9457 error display with Trace ID copy
      quota-meter.tsx       # Plan limit progress bar with threshold coloring

```

## 8. Quality & Accessibility Checklist (Definition of Done for UI)

* \[ \] **Zero-Flicker Theming:** Switching Light/Dark mode or switching between two white-labeled tenants never flashes unstyled or wrong-brand colors.

* \[ \] **Keyboard-First Navigation:** Every modal, drawer, dropdown, and table row action is reachable via `Tab`, `Arrow` keys, `Enter`, and `Escape`, with visible `--ring-focus` outlines.

* \[ \] **Tabular Numerals:** All numbers in tables, billing invoices, usage meters, and charts use `tabular-nums`.

* \[ \] **Responsive Breakpoints:** Full functionality from `375px` mobile (bottom/drawer nav, responsive stacked cards) to `2560px` ultrawide monitors (`max-w-[1600px]` centered fluid container).

* \[ \] **WCAG Contrast Verification:** Custom tenant brand hues automatically clamp lightness/chroma if user-selected values drop below `4.5:1` text contrast.