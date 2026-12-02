import type { ReactNode } from "react";

// ────────────────────────────────────────────────────────────────────────
// AuthShell — calm centered-card chrome for the signed-out invitation page:
// atmospheric blur orbs, the display-face brand lockup and a warm-paper card
// with backdrop blur. No parallax, no animation: calm.
// ────────────────────────────────────────────────────────────────────────

/**
 * Display headline — display-face, semibold, calm tracking. `lead`/`accent`/`trail` compose,
 * the accent underlined in the primary colour (the orange itself is too light for text).
 */
export function AuthHeadline({
  lead,
  accent,
  trail,
}: {
  lead?: string;
  accent?: string;
  trail?: string;
}) {
  return (
    <h1 className="mb-1.5 font-display text-[22px] font-semibold tracking-tight text-[var(--color-foreground)]">
      {lead && <>{lead} </>}
      {accent && <span className="underline decoration-[var(--color-primary)] decoration-2 underline-offset-4">{accent}</span>}
      {trail && <>{trail}</>}
    </h1>
  );
}

export function AuthShell({
  children,
  footer,
}: {
  /** Card body */
  children: ReactNode;
  /** Optional row beneath the card — e.g. "Back to sign in" link */
  footer?: ReactNode;
}) {
  return (
    <div className="relative flex min-h-screen items-center justify-center overflow-hidden bg-[var(--color-background)] px-5 py-8 sm:py-12">
      {/* Atmospheric background — blur orbs at descending opacities. */}
      <div className="pointer-events-none absolute inset-0" aria-hidden>
        <div
          className="absolute -top-[25%] -left-[15%] h-[70vw] w-[70vw] rounded-full blur-[140px]"
          style={{ backgroundColor: "color-mix(in oklab, var(--color-primary) 5%, transparent)" }}
        />
        <div
          className="absolute -bottom-[20%] -right-[10%] h-[55vw] w-[55vw] rounded-full blur-[120px]"
          style={{ backgroundColor: "color-mix(in oklab, var(--color-saffron) 7%, transparent)" }}
        />
        <div
          className="absolute top-[10%] right-[5%] h-[30vw] w-[30vw] rounded-full blur-[80px]"
          style={{ backgroundColor: "color-mix(in oklab, var(--color-primary) 2.5%, transparent)" }}
        />
      </div>

      {/* Card column */}
      <div className="relative z-10 w-full max-w-[420px] tl-enter tl-enter-1">
        {/* Brand lockup — logo mark + display-face wordmark */}
        <div className="mb-8 flex flex-col items-center">
          <div className="flex items-center gap-2.5">
            <span aria-hidden className="brand-mark grid size-9 shrink-0 place-items-center rounded-lg font-display text-[15px] font-bold text-[var(--color-primary-foreground)]">T</span>
            <span className="font-display text-[26px] font-semibold tracking-tight text-[var(--color-foreground)]">
              Tris<span className="text-[var(--color-primary-text)]">lab</span>
            </span>
          </div>
        </div>

        {/* Form card — warm-paper with backdrop blur */}
        <div className="rounded-xl border border-[var(--color-border)] bg-card/85 backdrop-blur-xl shadow-[0_1px_3px_color-mix(in_oklab,var(--shadow-color)_4%,transparent),0_8px_24px_color-mix(in_oklab,var(--shadow-color)_6%,transparent)]">
          <div className="px-6 py-7 sm:px-8 sm:py-9">{children}</div>
        </div>

        {footer && (
          <div className="mt-6 text-center text-[12.5px] text-[var(--color-muted-foreground)]">
            {footer}
          </div>
        )}
      </div>
    </div>
  );
}
