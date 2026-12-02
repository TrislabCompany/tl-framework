import { useState, type FormEvent, type ReactNode } from "react";
import { Link, useLocation, useSearchParams } from "react-router";
import { useTranslation } from "react-i18next";
import { useMutation } from "@tanstack/react-query";
import { AlertCircle, ArrowRight, CheckCircle2, Loader2, LogIn, MailCheck } from "lucide-react";
import { ApiError, Button, ErrorBand, Input, Label, acceptInvitationBySso, cn, readSsoError, useSession } from "@trislabcompany/framework-ui";
import { acceptInvitation, type AcceptInvitationResponse } from "../../api/identity";
import { useSignInHref, useSsoProviders } from "../../IdentityProvider";
import { MIN_PASSWORD_LENGTH, describe, isNewPasswordReady } from "../../lib/format";
import { AuthHeadline, AuthShell } from "./AuthShell";
import { NewPasswordFields } from "./NewPasswordFields";

/** The server's code for "this account is confirmed: sign in first, then accept". */
const SIGN_IN_REQUIRED = "Identity.InvitationSignInRequired";

/**
 * Accept-invitation landing — the link e-mailed when an administrator invites an address:
 *
 *   /accept-invitation?token=<token>&new=<1|0>
 *
 * Users are global. `new=1` is an account its owner hasn't proven yet: they set their password here (and
 * optionally their name), which also confirms the address. `new=0` is a confirmed account: its owner signs in
 * and accepts, and the tenant joins the ones they can switch between.
 *
 * The page is public: it works signed out and signed in. When the product offers single sign-on providers, each
 * gets a button that accepts the invitation by that provider's sign-in. A failed sign-in comes back as
 * `?ssoError=<code>`.
 */
export function AcceptInvitationPage() {
  const { t } = useTranslation("identityInvitation");
  const { status, refresh } = useSession();
  const providers = useSsoProviders();
  const signInHref = useSignInHref();
  const location = useLocation();
  const [params] = useSearchParams();
  const token = params.get("token") ?? "";
  const needsPassword = params.get("new") === "1";
  const ssoError = readSsoError(location.search);
  const isAuthenticated = status === "signedIn";

  const [firstName, setFirstName] = useState("");
  const [lastName, setLastName] = useState("");
  const [password, setPassword] = useState("");
  const [confirm, setConfirm] = useState("");
  const [formError, setFormError] = useState<string | null>(null);
  const [signInRequired, setSignInRequired] = useState(false);
  const [accepted, setAccepted] = useState<AcceptInvitationResponse | null>(null);
  const [failure, setFailure] = useState<string | null>(null);

  const accept = useMutation({
    mutationFn: () =>
      needsPassword
        ? acceptInvitation({
            token,
            password,
            firstName: firstName.trim() || undefined,
            lastName: lastName.trim() || undefined,
            anonymous: true,
          })
        : acceptInvitation({ token, anonymous: false }),
    onSuccess: (response) => {
      setAccepted(response);
      // Signed in: the new tenant joins the user's memberships, so read the session again.
      if (isAuthenticated) void refresh();
    },
    onError: (err: unknown) => {
      if (err instanceof ApiError && err.status === 401 && err.code === SIGN_IN_REQUIRED) {
        setSignInRequired(true);
        return;
      }
      // A rejected password can be fixed in the form; an expired, used or revoked link can't.
      if (needsPassword && err instanceof ApiError && err.status === 400) setFormError(describe(err));
      else setFailure(describe(err));
    },
  });

  const onSubmitNew = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    if (password !== confirm) {
      setFormError(t("reset.errMismatch"));
      return;
    }
    if (password.length < MIN_PASSWORD_LENGTH) {
      setFormError(t("reset.errTooShort"));
      return;
    }
    setFormError(null);
    accept.mutate();
  };

  const tenantName = accepted?.tenantName || accepted?.tenant;
  const labelClass = "block text-[11.5px] font-semibold uppercase tracking-wider text-[var(--color-muted-foreground)]";
  const errorBox = cn(
    "tl-enter flex items-start gap-2 rounded-lg border px-3 py-2 text-sm",
    "border-destructive/30",
    "bg-destructive/6",
    "text-[var(--color-destructive)]",
  );

  // One button per provider of the product: the token goes to the BFF in a posted form, and the provider's sign-in
  // must be the invited account's.
  const ssoButtons =
    providers.length > 0 ? (
      <div className="space-y-2.5">
        <div className="flex items-center gap-3 text-[11px] font-semibold uppercase tracking-wider text-[var(--color-muted-foreground)]">
          <span aria-hidden className="h-px flex-1 bg-[var(--color-border)]" />
          <span>{t("invite.or")}</span>
          <span aria-hidden className="h-px flex-1 bg-[var(--color-border)]" />
        </div>
        {providers.map((provider) => (
          <Button
            key={provider.name}
            type="button"
            variant="outline"
            className="h-11 w-full text-[14px] font-semibold"
            onClick={() => acceptInvitationBySso(provider.name, token, { returnUrl: "/" })}
          >
            <LogIn className="size-4" />
            <span>{t("invite.ssoButton", { provider: provider.label })}</span>
          </Button>
        ))}
      </div>
    ) : null;

  let body: ReactNode;
  if (status === "loading") {
    body = (
      <div className="grid place-items-center py-6" role="status" aria-label={t("invite.accepting")}>
        <Loader2 className="size-5 animate-spin text-[var(--color-muted-foreground)]" />
      </div>
    );
  } else if (!token || failure) {
    body = (
      <div className="tl-enter space-y-5 text-center">
        <div className="grid place-items-center">
          <span
            aria-hidden
            className="grid size-14 place-items-center rounded-2xl bg-destructive/10 text-[var(--color-destructive)]"
          >
            <AlertCircle className="size-6" />
          </span>
        </div>
        <div>
          <AuthHeadline lead={t("invite.errorLead")} accent={t("invite.errorAccent")} />
          <p className="text-[13px] leading-relaxed text-[var(--color-muted-foreground)]">
            {failure ?? t("invite.malformed")}
          </p>
          <p className="mt-2 text-[12px] leading-relaxed text-[var(--color-muted-foreground)]">{t("invite.errorHint")}</p>
        </div>
        {/* The product's sign-in, which its BFF serves (IdentityProvider's signInPath). */}
        <Button asChild variant="outline">
          <a href={signInHref()}>{t("invite.backToSignIn")}</a>
        </Button>
      </div>
    );
  } else if (accepted) {
    body = (
      <div className="tl-enter space-y-5 text-center">
        <div className="grid place-items-center">
          <span
            aria-hidden
            className="grid size-14 place-items-center rounded-2xl bg-success/10 text-[var(--color-success-text)]"
          >
            <CheckCircle2 className="size-6" />
          </span>
        </div>
        <div>
          <AuthHeadline lead={t("invite.doneLead")} accent={t("invite.doneAccent")} />
          <p className="text-[13px] leading-relaxed text-[var(--color-muted-foreground)]">
            {t("invite.doneBody", { tenant: tenantName })}
          </p>
        </div>
        {isAuthenticated ? (
          <Button asChild className="group h-11 w-full text-[14px] font-semibold">
            <Link to="/">
              <span>{t("invite.openTenant", { tenant: tenantName })}</span>
              <ArrowRight className="size-[14px] opacity-60" />
            </Link>
          </Button>
        ) : (
          // Signed out: the product's sign-in (IdentityProvider's signInPath), for the new tenant.
          <Button asChild className="group h-11 w-full text-[14px] font-semibold">
            <a href={signInHref({ tenant: accepted.tenant })}>
              <span>{t("invite.continueSignIn")}</span>
              <ArrowRight className="size-[14px] opacity-60" />
            </a>
          </Button>
        )}
      </div>
    );
  } else if (signInRequired || (!needsPassword && !isAuthenticated)) {
    body = (
      <div className="space-y-5">
        <div>
          <AuthHeadline lead={t("invite.signInLead")} accent={t("invite.signInAccent")} />
          <p className="text-[13px] leading-relaxed text-[var(--color-muted-foreground)]">{t("invite.signInBody")}</p>
        </div>
        {/* The product's sign-in (IdentityProvider's signInPath); the link brings the user back to this page. */}
        <Button asChild className="group h-11 w-full text-[14px] font-semibold">
          <a href={signInHref({ returnUrl: `${location.pathname}${location.search}` })}>
            <LogIn className="size-4" />
            <span>{t("invite.signIn")}</span>
          </a>
        </Button>
        {ssoButtons}
      </div>
    );
  } else if (needsPassword) {
    body = (
      <>
        <div className="mb-6 sm:mb-8">
          <AuthHeadline lead={t("invite.newLead")} accent={t("invite.newAccent")} />
          <p className="text-[13px] leading-relaxed text-[var(--color-muted-foreground)]">{t("invite.newBody")}</p>
        </div>
        <form onSubmit={onSubmitNew} className="space-y-5" noValidate aria-describedby={formError ? "invite-error" : undefined}>
          <div className="grid gap-3 sm:grid-cols-2">
            <div className="space-y-1.5">
              <Label htmlFor="invite-first" className={labelClass}>
                {t("invite.firstName")}
              </Label>
              <Input
                id="invite-first"
                value={firstName}
                onChange={(e) => setFirstName(e.target.value)}
                autoComplete="given-name"
                className="h-11 text-[14px]"
              />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="invite-last" className={labelClass}>
                {t("invite.lastName")}
              </Label>
              <Input
                id="invite-last"
                value={lastName}
                onChange={(e) => setLastName(e.target.value)}
                autoComplete="family-name"
                className="h-11 text-[14px]"
              />
            </div>
          </div>
          <NewPasswordFields
            password={password}
            confirm={confirm}
            onPasswordChange={(value) => {
              setPassword(value);
              setFormError(null);
            }}
            onConfirmChange={(value) => {
              setConfirm(value);
              setFormError(null);
            }}
            errorId={formError ? "invite-error" : undefined}
          />
          {formError && (
            <div id="invite-error" role="alert" className={errorBox}>
              <AlertCircle className="mt-0.5 size-4 shrink-0" />
              <span className="leading-snug">{formError}</span>
            </div>
          )}
          <div className="pt-1.5">
            <Button
              type="submit"
              disabled={accept.isPending || !isNewPasswordReady(password, confirm)}
              className="group h-11 w-full text-[14px] font-semibold"
            >
              {accept.isPending ? <Loader2 className="size-4 animate-spin" /> : <MailCheck className="size-4" />}
              <span>{accept.isPending ? t("invite.accepting") : t("invite.accept")}</span>
            </Button>
          </div>
        </form>
        {ssoButtons && <div className="mt-5">{ssoButtons}</div>}
      </>
    );
  } else {
    body = (
      <div className="space-y-5">
        <div>
          <AuthHeadline lead={t("invite.existingLead")} accent={t("invite.existingAccent")} />
          <p className="text-[13px] leading-relaxed text-[var(--color-muted-foreground)]">{t("invite.existingBody")}</p>
        </div>
        <Button
          type="button"
          disabled={accept.isPending}
          onClick={() => accept.mutate()}
          className="group h-11 w-full text-[14px] font-semibold"
        >
          {accept.isPending ? <Loader2 className="size-4 animate-spin" /> : <MailCheck className="size-4" />}
          <span>{accept.isPending ? t("invite.accepting") : t("invite.accept")}</span>
        </Button>
      </div>
    );
  }

  return (
    <AuthShell
      footer={
        <a href={signInHref()} className="text-[var(--color-foreground)] underline-offset-4 hover:underline">
          {t("invite.backToSignIn")}
        </a>
      }
    >
      {ssoError && (
        <div className="mb-5">
          <ErrorBand message={t("invite.ssoError", { code: ssoError })} />
        </div>
      )}
      {body}
    </AuthShell>
  );
}

export default AcceptInvitationPage;
