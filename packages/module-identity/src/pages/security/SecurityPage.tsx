import { useEffect, useMemo, useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useLocation } from "react-router";
import { useTranslation } from "react-i18next";
import type { TFunction } from "i18next";
import {
  AlertCircle,
  Check,
  ClipboardCheck,
  Copy,
  Eye,
  EyeOff,
  KeyRound,
  LogOut,
  MonitorSmartphone,
  ShieldCheck,
  ShieldOff,
  Smartphone,
} from "lucide-react";
import QRCode from "qrcode";
import {
  Badge,
  Button,
  Card,
  CardContent,
  CardDescription,
  CardHeader,
  CardTitle,
  Dialog,
  DialogBody,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
  ErrorBand,
  Input,
  Label,
  Skeleton,
  cn,
  linkSsoProvider,
  readSsoError,
  toast,
} from "@trislabcompany/framework-ui";
import {
  changePassword,
  disableTwoFactor,
  enrollTwoFactor,
  verifyEnrollTwoFactor,
  type TwoFactorEnrollmentResponse,
} from "../../api/identity";
import { apiFetch } from "../../api/http";
import type { UserDto } from "../../api/types";
import { getMySessions, revokeAllOtherSessions, revokeSession, type UserSessionDto } from "../../api/sessions";
import { getMySsoLinks, removeSsoLink } from "../../api/ssoLinks";
import { useSsoProviders } from "../../IdentityProvider";
import { MIN_PASSWORD_LENGTH, describe, useFormat } from "../../lib/format";

const ME_KEY = ["identity", "me", "security"] as const;

function describeDevice(s: UserSessionDto, t: TFunction): string {
  const browser = s.browser ?? t("sessions.unknownBrowser");
  const version = s.browserVersion ? ` ${s.browserVersion}` : "";
  const os = s.operatingSystem ?? t("sessions.unknownOs");
  return `${browser}${version} · ${os}`;
}

function deviceIcon(s: UserSessionDto) {
  const isMobile = (s.deviceType ?? "").toLowerCase().includes("mobile");
  return isMobile ? Smartphone : MonitorSmartphone;
}

// ─────────────────────────────────────────────────────────────────────────
// Page
// ─────────────────────────────────────────────────────────────────────────

export function SecurityPage() {
  const { t } = useTranslation("identitySecurity");
  const queryClient = useQueryClient();
  const { formatDateTimeMono } = useFormat();

  // The signed-in user's own record: it says whether two-factor is on.
  const profileQuery = useQuery({ queryKey: ME_KEY, queryFn: () => apiFetch<UserDto>("/identity/profile") });
  const twoFactorEnabled = profileQuery.data?.twoFactorEnabled ?? false;

  const sessionsQuery = useQuery({
    queryKey: ["identity", "sessions", "me"],
    queryFn: getMySessions,
    staleTime: 30_000,
  });

  const sessions = useMemo(() => {
    const data = sessionsQuery.data ?? [];
    return [...data].sort((a, b) => {
      if (a.isCurrentSession && !b.isCurrentSession) return -1;
      if (!a.isCurrentSession && b.isCurrentSession) return 1;
      if (a.isActive && !b.isActive) return -1;
      if (!a.isActive && b.isActive) return 1;
      return new Date(b.lastActivityAt).getTime() - new Date(a.lastActivityAt).getTime();
    });
  }, [sessionsQuery.data]);

  const revokeOne = useMutation({
    mutationFn: (id: string) => revokeSession(id),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ["identity", "sessions", "me"] });
      toast.success(t("sessions.toastRevoked"));
    },
    onError: (err) =>
      toast.error(describe(err) || t("sessions.revokeError")),
  });

  const revokeAll = useMutation({
    mutationFn: () => revokeAllOtherSessions(),
    onSuccess: (data) => {
      void queryClient.invalidateQueries({ queryKey: ["identity", "sessions", "me"] });
      toast.success(
        t("sessions.toastRevokedCount", { count: data.revokedCount }),
      );
    },
    onError: (err) =>
      toast.error(describe(err) || t("sessions.revokeAllError")),
  });

  const otherActiveCount = useMemo(
    () => sessions.filter((s) => s.isActive && !s.isCurrentSession).length,
    [sessions],
  );

  const sessionsError = sessionsQuery.error ? describe(sessionsQuery.error) || t("sessions.loadError") : null;

  return (
    <div className="space-y-6 tl-enter">
      <PasswordCard />
      <TwoFactorCard enabled={twoFactorEnabled} loading={profileQuery.isLoading} />
      <SsoLinksCard />

      {/* Active sessions — already wired to the backend. */}
      <Card>
        <CardHeader>
          <div className="flex items-start justify-between gap-4">
            <div>
              <CardTitle className="flex items-center gap-2">
                {t("sessions.title")}
                {!sessionsQuery.isLoading && (
                  <Badge variant="default">
                    {t("sessions.activeCount", {
                      count: sessions.filter((s) => s.isActive).length,
                    })}
                  </Badge>
                )}
              </CardTitle>
              <CardDescription>
                {t("sessions.description")}
              </CardDescription>
            </div>
            <Button
              variant="outline"
              size="sm"
              disabled={otherActiveCount === 0 || revokeAll.isPending}
              onClick={() => revokeAll.mutate()}
            >
              <LogOut className="mr-1.5 h-3.5 w-3.5" />
              {t("sessions.signOutOthers")}
            </Button>
          </div>
        </CardHeader>
        <CardContent className="p-0">
          {sessionsError && (
            <div className="border-t border-[var(--color-border)] px-6 py-4 text-sm text-[var(--color-destructive)] flex items-start gap-2">
              <AlertCircle className="mt-0.5 h-4 w-4 shrink-0" />
              <span>{sessionsError}</span>
            </div>
          )}

          {sessionsQuery.isLoading ? (
            <SessionsSkeleton />
          ) : sessions.length === 0 ? (
            <div className="px-6 py-12 text-center">
              <p className="text-sm font-medium tracking-tight">{t("sessions.emptyTitle")}</p>
              <p className="mt-1 text-xs text-[var(--color-muted-foreground)]">
                {t("sessions.emptyBody")}
              </p>
            </div>
          ) : (
            <ul>
              {sessions.map((s, idx) => {
                const Icon = deviceIcon(s);
                const isRevoking =
                  revokeOne.isPending && revokeOne.variables === s.id;
                return (
                  <li
                    key={s.id}
                    className={cn(
                      "tl-enter group/row flex items-center justify-between gap-4",
                      "border-t border-[var(--color-border)] px-6 py-4 first:border-t-0",
                      "transition-colors",
                      !s.isActive && "opacity-60",
                    )}
                    style={{ animationDelay: `${50 * idx}ms` }}
                  >
                    <div className="flex items-center gap-3">
                      <span
                        aria-hidden
                        className={cn(
                          "grid h-9 w-9 shrink-0 place-items-center rounded-full ring-1 ring-inset",
                          s.isCurrentSession
                            ? "bg-[var(--color-primary-soft)] text-[var(--color-primary-text)] ring-[var(--color-primary)]/30"
                            : "bg-[var(--color-muted)] text-[var(--color-muted-foreground)] ring-[var(--color-border)]",
                        )}
                      >
                        <Icon className="h-4 w-4" />
                      </span>
                      <div className="space-y-0.5">
                        <div className="flex flex-wrap items-center gap-2 text-sm font-medium tracking-tight">
                          {describeDevice(s, t)}
                          {s.isCurrentSession && <Badge variant="brand" className="text-[var(--color-primary-text)]">{t("sessions.thisDevice")}</Badge>}
                          {!s.isActive && <Badge variant="outline">{t("sessions.revokedBadge")}</Badge>}
                        </div>
                        <div className="font-mono text-[11px] text-[var(--color-muted-foreground)]">
                          {t("sessions.meta", {
                            ip: s.ipAddress ?? t("sessions.unknownIp"),
                            lastActivity: formatDateTimeMono(s.lastActivityAt),
                            expires: formatDateTimeMono(s.expiresAt),
                          })}
                        </div>
                      </div>
                    </div>
                    {s.isActive && !s.isCurrentSession && (
                      <Button
                        variant="ghost"
                        size="sm"
                        disabled={isRevoking}
                        onClick={() => revokeOne.mutate(s.id)}
                      >
                        <LogOut className="mr-1.5 h-3.5 w-3.5" />
                        {isRevoking ? t("sessions.revoking") : t("sessions.revoke")}
                      </Button>
                    )}
                  </li>
                );
              })}
            </ul>
          )}
        </CardContent>
      </Card>
    </div>
  );
}

// ─────────────────────────────────────────────────────────────────────────
// Password card — Dialog-driven change-password flow
// ─────────────────────────────────────────────────────────────────────────

function PasswordCard() {
  const { t } = useTranslation("identitySecurity");
  const [open, setOpen] = useState(false);

  return (
    <>
      <Card>
        <CardHeader>
          <CardTitle>{t("password.title")}</CardTitle>
          <CardDescription>
            {t("password.description")}
          </CardDescription>
        </CardHeader>
        <CardContent className="flex items-center justify-between gap-4 px-6 pb-5 pt-1">
          <div className="text-sm text-[var(--color-muted-foreground)]">
            {t("password.recommendation")}
          </div>
          <Button variant="outline" size="sm" onClick={() => setOpen(true)}>
            {t("password.change")}
          </Button>
        </CardContent>
      </Card>

      <ChangePasswordDialog open={open} onOpenChange={setOpen} />
    </>
  );
}

// Labelled password field with an inline show/hide toggle. Reusable across the
// security dialogs so every secret entry behaves identically.
function PasswordField({
  id,
  label,
  value,
  onChange,
  autoComplete,
  autoFocus,
}: {
  id: string;
  label: string;
  value: string;
  onChange: (value: string) => void;
  autoComplete: string;
  autoFocus?: boolean;
}) {
  const { t } = useTranslation("identitySecurity");
  const [show, setShow] = useState(false);
  return (
    <div className="space-y-1.5">
      <Label htmlFor={id}>{label}</Label>
      <div className="relative">
        <Input
          id={id}
          type={show ? "text" : "password"}
          autoComplete={autoComplete}
          value={value}
          onChange={(e) => onChange(e.target.value)}
          autoFocus={autoFocus}
          required
          className="pr-10"
        />
        <button
          type="button"
          tabIndex={-1}
          aria-label={show ? t("password.hide") : t("password.show")}
          onClick={() => setShow((s) => !s)}
          className="absolute right-1.5 top-1/2 grid size-6 -translate-y-1/2 place-items-center rounded-md text-[var(--color-muted-foreground)] outline-none transition-colors hover:text-[var(--color-foreground)] focus-visible:ring-2 focus-visible:ring-ring/50"
        >
          {show ? <EyeOff className="size-4" /> : <Eye className="size-4" />}
        </button>
      </div>
    </div>
  );
}

// 0–4 heuristic: length tiers + mixed case + digit/symbol. Drives the meter only;
// the server enforces the real policy.
function passwordStrength(pw: string): { score: number; labelKey: string } {
  if (!pw) return { score: 0, labelKey: "" };
  let s = 0;
  if (pw.length >= 8) s++;
  if (pw.length >= 12) s++;
  if (/[a-z]/.test(pw) && /[A-Z]/.test(pw)) s++;
  if (/\d/.test(pw) && /[^A-Za-z0-9]/.test(pw)) s++;
  s = Math.max(1, Math.min(4, s));
  return {
    score: s,
    labelKey: (["", "strength.weak", "strength.fair", "strength.good", "strength.strong"] as const)[s],
  };
}

function StrengthMeter({ password }: { password: string }) {
  const { t } = useTranslation("identitySecurity");
  if (!password) return null;
  const { score, labelKey } = passwordStrength(password);
  const tone =
    score <= 1
      ? "var(--color-destructive)"
      : score < 4
        ? "var(--color-warning)"
        : "var(--color-success)";
  return (
    <div className="mt-2 flex items-center gap-2.5">
      <div className="flex flex-1 gap-1" aria-hidden>
        {[1, 2, 3, 4].map((i) => (
          <span
            key={i}
            className="h-1 flex-1 rounded-full transition-colors duration-[var(--duration-fast)]"
            style={{ backgroundColor: i <= score ? tone : "var(--color-muted)" }}
          />
        ))}
      </div>
      <span
        className="shrink-0 text-[11px] font-semibold tabular-nums"
        style={{ color: tone }}
      >
        {labelKey ? t(labelKey) : ""}
      </span>
    </div>
  );
}

function ChangePasswordDialog({
  open,
  onOpenChange,
}: {
  open: boolean;
  onOpenChange: (next: boolean) => void;
}) {
  const { t } = useTranslation("identitySecurity");
  const [current, setCurrent] = useState("");
  const [next, setNext] = useState("");
  const [confirm, setConfirm] = useState("");
  const [localError, setLocalError] = useState<string | null>(null);

  // Reset state every time the dialog opens so stale values don't bleed —
  // adjusted during render against the previous `open`, not in an effect.
  const [prevOpen, setPrevOpen] = useState(false);
  if (prevOpen !== open) {
    setPrevOpen(open);
    if (open) {
      setCurrent("");
      setNext("");
      setConfirm("");
      setLocalError(null);
    }
  }

  const mutation = useMutation({
    mutationFn: () =>
      changePassword({
        password: current,
        newPassword: next,
        confirmNewPassword: confirm,
      }),
    onSuccess: () => {
      toast.success(t("password.toastSuccess"), {
        description: t("password.toastSuccessDesc"),
      });
      onOpenChange(false);
    },
    onError: (err) => setLocalError(describe(err) || t("password.changeError")),
  });

  const onSubmit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    setLocalError(null);

    if (next.length < MIN_PASSWORD_LENGTH) {
      setLocalError(t("validation.min8"));
      return;
    }
    if (next !== confirm) {
      setLocalError(t("validation.mismatch"));
      return;
    }
    if (next === current) {
      setLocalError(t("validation.mustDiffer"));
      return;
    }
    mutation.mutate();
  };

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent>
        <DialogHeader>
          <div className="flex items-center gap-3">
            <span className="grid size-9 shrink-0 place-items-center rounded-lg bg-primary/10 ring-1 ring-inset ring-primary/20">
              <KeyRound className="size-4 text-[var(--color-primary-text)]" />
            </span>
            <DialogTitle>{t("password.change")}</DialogTitle>
          </div>
          <DialogDescription>
            {t("password.dialogDescription")}
          </DialogDescription>
        </DialogHeader>

        <form onSubmit={onSubmit} className="contents" noValidate>
          <DialogBody className="space-y-4">
            <PasswordField
              id="cp-current"
              label={t("password.current")}
              value={current}
              onChange={setCurrent}
              autoComplete="current-password"
              autoFocus
            />

            <div>
              <PasswordField
                id="cp-next"
                label={t("password.new")}
                value={next}
                onChange={setNext}
                autoComplete="new-password"
              />
              <StrengthMeter password={next} />
            </div>

            <div>
              <PasswordField
                id="cp-confirm"
                label={t("password.confirm")}
                value={confirm}
                onChange={setConfirm}
                autoComplete="new-password"
              />
              {confirm.length > 0 &&
                (confirm === next ? (
                  <p className="mt-1.5 flex items-center gap-1 text-[11px] font-medium text-[var(--color-success-text)]">
                    <Check className="size-3.5" /> {t("password.match")}
                  </p>
                ) : (
                  <p className="mt-1.5 text-[11px] text-[var(--color-muted-foreground)]">
                    {t("password.mismatchYet")}
                  </p>
                ))}
            </div>

            {localError && (
              <div
                role="alert"
                className="flex items-start gap-2 rounded-lg border border-destructive/40 bg-destructive/8 px-3 py-2 text-sm text-[var(--color-destructive)]"
              >
                <AlertCircle className="mt-0.5 h-4 w-4 shrink-0" />
                <span className="leading-snug">{localError}</span>
              </div>
            )}
          </DialogBody>

          <DialogFooter>
            <Button
              type="button"
              variant="ghost"
              onClick={() => onOpenChange(false)}
              disabled={mutation.isPending}
            >
              {t("password.cancel")}
            </Button>
            <Button
              type="submit"
              disabled={mutation.isPending || !current || !next || !confirm}
            >
              <KeyRound className="mr-1 h-3.5 w-3.5" />
              {mutation.isPending ? t("password.updating") : t("password.update")}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}

// ─────────────────────────────────────────────────────────────────────────
// Two-factor card — real enroll/verify/disable flow
// ─────────────────────────────────────────────────────────────────────────

function TwoFactorCard({ enabled, loading }: { enabled: boolean; loading: boolean }) {
  const { t } = useTranslation("identitySecurity");
  return (
    <Card>
      <CardHeader>
        <CardTitle className="flex items-center gap-2">
          {t("twoFa.title")}
          {loading ? (
            <Skeleton className="h-5 w-16 rounded-full" />
          ) : enabled ? (
            <Badge variant="success">{t("twoFa.badgeOn")}</Badge>
          ) : (
            <Badge variant="warning" className="text-[var(--color-foreground)]">{t("twoFa.badgeOff")}</Badge>
          )}
        </CardTitle>
        <CardDescription>
          {t("twoFa.description")}
        </CardDescription>
      </CardHeader>
      <CardContent className="px-6 pb-5 pt-1">
        {loading ? (
          <Skeleton className="h-9 w-40" />
        ) : enabled ? (
          <TwoFactorDisable />
        ) : (
          <TwoFactorEnroll />
        )}
      </CardContent>
    </Card>
  );
}

function TwoFactorEnroll() {
  const { t } = useTranslation("identitySecurity");
  const queryClient = useQueryClient();
  const [enrollment, setEnrollment] = useState<TwoFactorEnrollmentResponse | null>(null);
  const [code, setCode] = useState("");
  // The rendered QR is stored keyed by the enrollment it was drawn for, so a
  // stale or missing enrollment reads as "no QR" without an effect reset.
  const [qr, setQr] = useState<{
    enrollment: TwoFactorEnrollmentResponse;
    svg: string;
  } | null>(null);
  const qrSvg = enrollment !== null && qr?.enrollment === enrollment ? qr.svg : null;
  const [copiedKey, setCopiedKey] = useState(false);

  const beginMutation = useMutation({
    mutationFn: enrollTwoFactor,
    onSuccess: (data) => setEnrollment(data),
    onError: (err) =>
      toast.error(t("twoFa.enrollFailed"), {
        description: describe(err) || t("twoFa.enrollStartError"),
      }),
  });

  const verifyMutation = useMutation({
    mutationFn: (otp: string) => verifyEnrollTwoFactor(otp),
    onSuccess: (data) => {
      if (data.success) {
        toast.success(t("twoFa.enabledToast"), {
          description: t("twoFa.enabledToastDesc"),
        });
        setEnrollment(null);
        setCode("");
        setQr(null);
        void queryClient.invalidateQueries({ queryKey: ME_KEY });
      } else {
        toast.error(t("twoFa.verifyFailed"), {
          description: t("twoFa.verifyMismatch"),
        });
      }
    },
    onError: (err) =>
      toast.error(t("twoFa.verifyFailed"), {
        description: describe(err) || t("twoFa.verifyError"),
      }),
  });

  // Render the QR as inline SVG when the otpauth URI changes. Keeps the
  // image source-of-truth in JS without an extra <canvas>, and lets us
  // theme it via currentColor so it tracks dark/light mode.
  useEffect(() => {
    if (!enrollment) return;
    let cancelled = false;
    void QRCode.toString(enrollment.authenticatorUri, {
      type: "svg",
      margin: 1,
      width: 200,
      errorCorrectionLevel: "M",
    }).then((svg) => {
      if (cancelled) return;
      const themed = svg
        .replace(/fill="#ffffff"/gi, 'fill="transparent"') // raw-color-allowed: the fills of the QR code's SVG, matched to recolour it
        .replace(/fill="#FFFFFF"/gi, 'fill="transparent"') // raw-color-allowed: the fills of the QR code's SVG, matched to recolour it
        .replace(/fill="#000000"/gi, 'fill="currentColor"') // raw-color-allowed: the fills of the QR code's SVG, matched to recolour it
        .replace(/fill="#000"/gi, 'fill="currentColor"'); // raw-color-allowed: the fills of the QR code's SVG, matched to recolour it
      setQr({ enrollment, svg: themed });
    });
    return () => {
      cancelled = true;
    };
  }, [enrollment]);

  const copyKey = async () => {
    if (!enrollment) return;
    try {
      await navigator.clipboard.writeText(enrollment.sharedKey);
      setCopiedKey(true);
      window.setTimeout(() => setCopiedKey(false), 1500);
    } catch {
      /* clipboard unavailable — silently noop */
    }
  };

  if (!enrollment) {
    return (
      <div className="flex flex-wrap items-center gap-3">
        <Button
          onClick={() => beginMutation.mutate()}
          disabled={beginMutation.isPending}
        >
          <ShieldCheck className="mr-1.5 h-3.5 w-3.5" />
          {beginMutation.isPending ? t("twoFa.generating") : t("twoFa.enable")}
        </Button>
        <span className="text-xs text-[var(--color-muted-foreground)]">
          {t("twoFa.enrollHint")}
        </span>
      </div>
    );
  }

  return (
    <div className="space-y-5">
      <div className="grid gap-5 sm:grid-cols-[14rem_1fr] sm:items-start">
        <div className="grid h-52 w-52 place-items-center rounded-md border border-[var(--color-border)] bg-[var(--color-card)] p-2 text-[var(--color-foreground)]">
          {qrSvg ? (
            <div
              aria-label={t("twoFa.qrAlt")}
              role="img"
              className="h-full w-full [&_svg]:h-full [&_svg]:w-full"
              dangerouslySetInnerHTML={{ __html: qrSvg }}
            />
          ) : (
            <span className="text-[11px] font-semibold uppercase tracking-wider text-[var(--color-muted-foreground)]">
              {t("twoFa.rendering")}
            </span>
          )}
        </div>
        <div className="space-y-3">
          <div>
            <div className="text-[11px] font-semibold uppercase tracking-wider text-[var(--color-muted-foreground)]">
              {t("twoFa.manualEntry")}
            </div>
            <div className="mt-1 flex items-center gap-2">
              <code className="break-all rounded-md border border-[var(--color-border)] bg-[var(--color-muted)] px-2 py-1 font-mono text-[11px]">
                {enrollment.sharedKey}
              </code>
              <button
                type="button"
                onClick={copyKey}
                className="inline-flex h-7 items-center gap-1 rounded-md px-2 text-[11px] font-semibold uppercase tracking-wider text-[var(--color-muted-foreground)] transition-colors hover:bg-[var(--color-muted)] hover:text-[var(--color-foreground)]"
              >
                {copiedKey ? (
                  <>
                    <ClipboardCheck className="h-3 w-3" /> {t("twoFa.copied")}
                  </>
                ) : (
                  <>
                    <Copy className="h-3 w-3" /> {t("twoFa.copy")}
                  </>
                )}
              </button>
            </div>
          </div>

          <div className="space-y-1.5">
            <Label htmlFor="totp-code">{t("twoFa.codeLabel")}</Label>
            <Input
              id="totp-code"
              inputMode="numeric"
              autoComplete="one-time-code"
              placeholder={t("twoFa.codePlaceholder")}
              maxLength={8}
              value={code}
              onChange={(e) => setCode(e.target.value.replace(/\s/g, ""))}
              className={cn(
                "font-mono text-lg tracking-[0.4em]",
                code.length >= 6 && "border-[var(--color-primary)]",
              )}
            />
          </div>

          <div className="flex flex-wrap items-center gap-2 pt-1">
            <Button
              onClick={() => verifyMutation.mutate(code)}
              disabled={code.length < 6 || verifyMutation.isPending}
            >
              {verifyMutation.isPending ? t("twoFa.verifying") : t("twoFa.confirmEnable")}
            </Button>
            <Button
              variant="ghost"
              onClick={() => {
                setEnrollment(null);
                setCode("");
              }}
              disabled={verifyMutation.isPending}
            >
              {t("twoFa.cancel")}
            </Button>
          </div>
        </div>
      </div>
    </div>
  );
}

function TwoFactorDisable() {
  const { t } = useTranslation("identitySecurity");
  const queryClient = useQueryClient();
  const [password, setPassword] = useState("");

  const mutation = useMutation({
    mutationFn: (pw: string) => disableTwoFactor(pw),
    onSuccess: (data) => {
      if (data.success) {
        toast.success(t("twoFa.disabledToast"));
        setPassword("");
        void queryClient.invalidateQueries({ queryKey: ME_KEY });
      } else {
        toast.error(t("twoFa.disableFailed"), {
          description: t("twoFa.disableWrongPassword"),
        });
      }
    },
    onError: (err) =>
      toast.error(t("twoFa.disableFailed"), {
        description: describe(err) || t("twoFa.disableError"),
      }),
  });

  return (
    <div className="space-y-3">
      <p className="text-sm text-[var(--color-muted-foreground)]">
        {t("twoFa.disableDescription")}
      </p>
      <div className="grid gap-3 sm:grid-cols-[1fr_auto] sm:items-end">
        <PasswordField
          id="disable-pw"
          label={t("password.current")}
          value={password}
          onChange={setPassword}
          autoComplete="current-password"
        />
        <Button
          type="button"
          variant="destructive"
          onClick={() => mutation.mutate(password)}
          disabled={password.length === 0 || mutation.isPending}
        >
          <ShieldOff className="mr-1 h-3.5 w-3.5" />
          {mutation.isPending ? t("twoFa.disabling") : t("twoFa.disable")}
        </Button>
      </div>
    </div>
  );
}

// ─────────────────────────────────────────────────────────────────────────
// Single sign-on: the user's linked sign-ins
// ─────────────────────────────────────────────────────────────────────────

const SSO_LINKS_KEY = ["identity", "sso-links", "me"] as const;

/** The texts of the codes the BFF sends back in `?ssoError=` after a link; any other code gets the general one. */
const LINK_ERRORS: Record<string, string> = {
  "Identity.SsoLinkEmailMismatch": "sso.errorEmailMismatch",
  "Identity.SsoLinkedToAnotherAccount": "sso.errorLinkedToAnother",
  "Bff.SsoExpired": "sso.errorExpired",
};

/**
 * The single sign-on providers linked to the account. A provider the product offers (IdentityProvider's
 * `ssoProviders`) and the API trusts can be linked here; a linked one can be removed, unless a tenant of the user
 * requires it. Linking runs the provider's sign-in through the BFF and comes back to this page.
 */
function SsoLinksCard() {
  const { t } = useTranslation("identitySecurity");
  const queryClient = useQueryClient();
  const location = useLocation();
  const offered = useSsoProviders();
  const [removing, setRemoving] = useState<string | null>(null);
  const linkError = readSsoError(location.search);

  const query = useQuery({ queryKey: SSO_LINKS_KEY, queryFn: getMySsoLinks });
  const remove = useMutation({
    mutationFn: (provider: string) => removeSsoLink(provider),
    onSuccess: (_data, provider) => {
      setRemoving(null);
      toast.success(t("sso.removedToast", { provider: labelOf(provider) }));
      void queryClient.invalidateQueries({ queryKey: SSO_LINKS_KEY });
      void queryClient.invalidateQueries({ queryKey: ["identity", "sessions", "me"] });
    },
    onError: (err) => toast.error(t("sso.removeError"), { description: describe(err) }),
  });

  function labelOf(provider: string): string {
    return offered.find((p) => p.name.toLowerCase() === provider)?.label ?? provider;
  }

  const links = query.data?.links ?? [];
  const trusted = query.data?.providers ?? [];
  const rows = [
    ...links.map((l) => ({ provider: l.provider, linked: true, required: l.requiredByTenant })),
    ...offered
      .map((p) => p.name.toLowerCase())
      .filter((name) => trusted.includes(name) && !links.some((l) => l.provider === name))
      .map((name) => ({ provider: name, linked: false, required: false })),
  ];

  // Nothing until the list is in, so a product without providers never shows the card, not even loading.
  if (query.isLoading || (!query.error && rows.length === 0)) return null;

  return (
    <Card id="sso">
      <CardHeader>
        <CardTitle>{t("sso.title")}</CardTitle>
        <CardDescription>{t("sso.description")}</CardDescription>
      </CardHeader>
      <CardContent className="space-y-3 px-6 pb-5 pt-1">
        {linkError && (
          <ErrorBand message={t(LINK_ERRORS[linkError] ?? "sso.errorOther", { code: linkError })} />
        )}
        {query.error ? (
          <ErrorBand message={describe(query.error) || t("sso.loadError")} />
        ) : (
          <ul className="divide-y divide-[var(--color-border)]">
            {rows.map((row) => (
              <li key={row.provider} className="flex flex-wrap items-center justify-between gap-3 py-3">
                <div className="flex items-center gap-2">
                  <KeyRound aria-hidden className="h-4 w-4 text-[var(--color-muted-foreground)]" />
                  <span className="font-medium">{labelOf(row.provider)}</span>
                  {row.linked ? (
                    <Badge variant="success">{t("sso.linked")}</Badge>
                  ) : (
                    <Badge variant="outline">{t("sso.notLinked")}</Badge>
                  )}
                </div>
                {row.linked ? (
                  row.required ? (
                    <span className="text-sm text-[var(--color-muted-foreground)]">{t("sso.requiredByTenant")}</span>
                  ) : (
                    <Button
                      type="button"
                      variant="outline"
                      size="sm"
                      aria-label={t("sso.removeLabel", { provider: labelOf(row.provider) })}
                      onClick={() => setRemoving(row.provider)}
                    >
                      {t("sso.remove")}
                    </Button>
                  )
                ) : (
                  <Button
                    type="button"
                    size="sm"
                    onClick={() => linkSsoProvider(row.provider, { returnUrl: `${location.pathname}#sso` })}
                  >
                    {t("sso.link", { provider: labelOf(row.provider) })}
                  </Button>
                )}
              </li>
            ))}
          </ul>
        )}
      </CardContent>

      <Dialog open={removing !== null} onOpenChange={(o) => (!o ? setRemoving(null) : undefined)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{t("sso.removeTitle", { provider: labelOf(removing ?? "") })}</DialogTitle>
            <DialogDescription>{t("sso.removeBody", { provider: labelOf(removing ?? "") })}</DialogDescription>
          </DialogHeader>
          <DialogFooter>
            <Button type="button" variant="outline" onClick={() => setRemoving(null)} disabled={remove.isPending}>
              {t("sso.cancel")}
            </Button>
            <Button
              type="button"
              variant="destructive"
              onClick={() => removing && remove.mutate(removing)}
              disabled={remove.isPending}
            >
              {remove.isPending ? t("sso.removing") : t("sso.removeConfirm")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </Card>
  );
}

function SessionsSkeleton() {
  return (
    <ul>
      {[0, 1].map((i) => (
        <li
          key={i}
          className="flex items-center justify-between gap-4 border-t border-[var(--color-border)] px-6 py-4 first:border-t-0"
        >
          <div className="flex items-center gap-3">
            <Skeleton className="h-9 w-9 rounded-full" />
            <div className="space-y-1.5">
              <Skeleton className="h-4 w-48" />
              <Skeleton className="h-3 w-64" />
            </div>
          </div>
          <Skeleton className="h-8 w-20" />
        </li>
      ))}
    </ul>
  );
}

export default SecurityPage;
