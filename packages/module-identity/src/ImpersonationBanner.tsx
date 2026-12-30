import { useMutation } from "@tanstack/react-query";
import { Button, toast, useSession } from "@trislabcompany/framework-ui";
import { Eye } from "lucide-react";
import { useTranslation } from "react-i18next";
import { endImpersonation } from "./api/identity";
import { describe } from "./lib/format";

/**
 * A strip for the top of the app's layout, shown only while a product admin looks in as a user (ADR-015): who is looking
 * in, as whom, and a button that ends it. Ending it ends the impersonation in the API (audited) and the BFF brings
 * the user's own session back, or, in the app that only holds the impersonation (the dashboard, after a handoff
 * from the admin console), ends the session; either way the page then reloads. Render it inside `IdentityProvider`.
 */
export function ImpersonationBanner() {
  const { t } = useTranslation("identity");
  const { me } = useSession();
  const end = useMutation({
    mutationFn: endImpersonation,
    onSuccess: () => window.location.assign("/"),
    onError: (error) => toast.error(t("impersonationBanner.endFailed"), { description: describe(error) }),
  });

  if (!me?.impersonation) return null;
  return (
    <div role="status" className="flex flex-wrap items-center gap-3 border-b bg-muted px-4 py-2 text-sm">
      <Eye className="h-4 w-4 shrink-0" aria-hidden />
      <span className="flex-1">
        {t("impersonationBanner.text", { actor: me.impersonation.actorDisplayName, name: me.displayName })}
      </span>
      <Button size="sm" variant="outline" onClick={() => end.mutate()} disabled={end.isPending}>
        {end.isPending ? t("impersonationBanner.ending") : t("impersonationBanner.end")}
      </Button>
    </div>
  );
}
