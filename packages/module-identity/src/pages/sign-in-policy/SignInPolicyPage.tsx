import { useState } from "react";
import { useTranslation } from "react-i18next";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Loader2 } from "lucide-react";
import { ApiError, Button, Card, CardContent, CardDescription, CardHeader, CardTitle, ErrorBand, Label, PageHero, Skeleton, toast, useCan } from "@trislabcompany/framework-ui";
import { getSignInPolicy, setSignInPolicy } from "../../api/signInPolicy";
import { describe } from "../../lib/format";

const QUERY_KEY = ["identity", "sign-in-policy"] as const;
/** The radio value of "no provider is required". */
const ANY = "";

/**
 * Sign-in policy: whether the tenant's members must sign in through one single sign-on provider.
 * Anyone with `SignInPolicy.View` sees it; only `SignInPolicy.Manage` changes it.
 */
export function SignInPolicyPage() {
  const { t } = useTranslation("identitySignInPolicy");
  const queryClient = useQueryClient();
  const canManage = useCan("Permissions.SignInPolicy.Manage");
  const policy = useQuery({ queryKey: QUERY_KEY, queryFn: getSignInPolicy });
  // The choice the admin made and hasn't saved; undefined while it equals the saved one.
  const [choice, setChoice] = useState<string | undefined>(undefined);

  const saved = policy.data?.requiredSsoProvider ?? ANY;
  const selected = choice ?? saved;

  const save = useMutation({
    mutationFn: (provider: string) => setSignInPolicy(provider === ANY ? null : provider),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: QUERY_KEY });
      setChoice(undefined);
      toast.success(t("saved"));
    },
    onError: (err: unknown) => {
      // 409: only a session signed in by the provider can require it.
      toast.error(err instanceof ApiError && err.status === 409 ? t("needsSsoSession") : describe(err));
    },
  });

  const providers = policy.data?.providers ?? [];

  return (
    <div className="space-y-6">
      <PageHero eyebrow={t("eyebrow")} title={t("title")} subtitle={t("subtitle")} />

      {policy.isError && <ErrorBand message={describe(policy.error)} />}

      <Card>
        <CardHeader>
          <CardTitle>{t("card.title")}</CardTitle>
          <CardDescription>{t("card.description")}</CardDescription>
        </CardHeader>
        <CardContent>
          {policy.isPending ? (
            <Skeleton className="h-24 w-full" />
          ) : policy.data ? (
            providers.length === 0 ? (
              <p className="text-sm text-[var(--color-muted-foreground)]">{t("noProviders")}</p>
            ) : (
              <form
                className="space-y-5"
                onSubmit={(e) => {
                  e.preventDefault();
                  save.mutate(selected);
                }}
              >
                <fieldset className="space-y-2" disabled={!canManage || save.isPending}>
                  <legend className="mb-2 text-sm font-medium text-[var(--color-foreground)]">{t("legend")}</legend>
                  {[ANY, ...providers].map((value) => {
                    const id = `sign-in-policy-${value || "any"}`;
                    return (
                      <div key={id} className="flex items-center gap-3">
                        <input
                          id={id}
                          type="radio"
                          name="requiredSsoProvider"
                          value={value}
                          checked={selected === value}
                          onChange={() => setChoice(value)}
                          className="size-5 accent-[var(--color-primary)]"
                        />
                        <Label htmlFor={id} className="text-sm">
                          {value === ANY ? t("any") : t("only", { provider: value })}
                        </Label>
                      </div>
                    );
                  })}
                </fieldset>
                {!canManage && <p className="text-xs text-[var(--color-muted-foreground)]">{t("readOnly")}</p>}
                {canManage && (
                  <Button type="submit" disabled={save.isPending || selected === saved}>
                    {save.isPending && <Loader2 className="size-4 animate-spin" />}
                    {t("save")}
                  </Button>
                )}
              </form>
            )
          ) : null}
        </CardContent>
      </Card>
    </div>
  );
}

export default SignInPolicyPage;
