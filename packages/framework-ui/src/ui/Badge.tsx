import * as React from "react";
import { cva, type VariantProps } from "class-variance-authority";
import { cn } from "./cn";

/**
 * Badge — compact status pill. Variants map to semantic tokens so a
 * brand re-tone propagates without touching call sites. The `soft`
 * style uses the matching `*-soft` background where defined and falls
 * back to a tinted layer otherwise.
 */
const badgeVariants = cva(
  "inline-flex items-center gap-1.5 rounded-full border px-2 py-0.5 text-[11px] font-medium tracking-tight",
  {
    variants: {
      variant: {
        default:
          "border-[var(--color-border)] bg-[var(--color-card)] text-[var(--color-foreground)]",
        brand:
          "border-transparent bg-[var(--color-primary-soft)] text-[var(--color-primary-text)]",
        success:
          "border-transparent bg-success/14 text-[var(--color-success-text)]",
        warning:
          "border-transparent bg-warning/16 text-[var(--color-warning-text)]",
        info:
          "border-transparent bg-info/14 text-[var(--color-info)]",
        danger:
          "border-transparent bg-destructive/14 text-[var(--color-destructive)]",
        outline:
          "border-[var(--color-border-strong)] bg-transparent text-[var(--color-muted-foreground)]",
      },
    },
    defaultVariants: { variant: "default" },
  },
);

export interface BadgeProps
  extends React.HTMLAttributes<HTMLSpanElement>,
    VariantProps<typeof badgeVariants> {}

export function Badge({ className, variant, ...props }: BadgeProps) {
  return <span className={cn(badgeVariants({ variant }), className)} {...props} />;
}

