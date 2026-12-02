import { useEffect, useMemo, useState, type FormEvent, type MouseEvent } from "react";
import { useTranslation } from "react-i18next";
import type { TFunction } from "i18next";
import { Link, useNavigate } from "react-router";
import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ChevronRight, Plus, UserPlus, Users } from "lucide-react";
import {
  Button,
  Combobox,
  Dialog,
  DialogBody,
  DialogClose,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
  EntityEmpty,
  EntityFilterPill,
  EntityInitialsAvatar,
  EntityListCard,
  EntityListHeader,
  EntityListLoading,
  EntityListRow,
  EntityMobileCard,
  EntityPageHeader,
  EntityPager,
  EntitySearch,
  EntityStatusBadge,
  Field,
  Input,
  cn,
  toast,
} from "@trislabcompany/framework-ui";
import { inviteUser, listRoles, searchUsers, type UserDto } from "../../api/identity";
import { useIdentityPath } from "../../IdentityProvider";
import { describe } from "../../lib/format";
import { PendingInvitations } from "./PendingInvitations";

const PAGE_SIZE = 20;

type StatusFilter = "all" | "active" | "inactive";
type EmailFilter = "all" | "confirmed" | "unconfirmed";

// Desktop grid template, shared by header + rows + skeleton.
const DESKTOP_COLS =
  "grid-cols-[1fr_140px_24px] lg:grid-cols-[1.6fr_140px_180px_24px]";

function fullName(u: UserDto, t: TFunction<"identity">): string {
  const parts = [u.firstName, u.lastName].filter(Boolean);
  if (parts.length > 0) return parts.join(" ");
  return u.userName ?? u.email ?? t("unnamedUser");
}

// ───────────────────────────────────────────────────────────────────────
//  Page
// ───────────────────────────────────────────────────────────────────────

export function UsersPage() {
  const { t } = useTranslation("identity");
  const [search, setSearch] = useState("");
  const [debouncedSearch, setDebouncedSearch] = useState("");
  const [pageNumber, setPageNumber] = useState(1);
  const [statusFilter, setStatusFilter] = useState<StatusFilter>("all");
  const [emailFilter, setEmailFilter] = useState<EmailFilter>("all");
  const [roleFilter, setRoleFilter] = useState<string | null>(null);
  const [registerOpen, setRegisterOpen] = useState(false);

  useEffect(() => {
    const t = setTimeout(() => {
      setDebouncedSearch(search.trim());
      setPageNumber(1);
    }, 250);
    return () => clearTimeout(t);
  }, [search]);

  // Changing a filter jumps back to page 1 — done in the handler, not an effect.
  const changeStatusFilter = (v: StatusFilter) => {
    if (v !== statusFilter) setPageNumber(1);
    setStatusFilter(v);
  };
  const changeEmailFilter = (v: EmailFilter) => {
    if (v !== emailFilter) setPageNumber(1);
    setEmailFilter(v);
  };
  const changeRoleFilter = (v: string | null) => {
    if (v !== roleFilter) setPageNumber(1);
    setRoleFilter(v);
  };

  const queryParams = useMemo(
    () => ({
      pageNumber,
      pageSize: PAGE_SIZE,
      search: debouncedSearch || undefined,
      sort: "userName asc",
      isActive: statusFilter === "all" ? null : statusFilter === "active",
      emailConfirmed:
        emailFilter === "all" ? null : emailFilter === "confirmed",
      roleId: roleFilter,
    }),
    [pageNumber, debouncedSearch, statusFilter, emailFilter, roleFilter],
  );

  const query = useQuery({
    queryKey: ["identity", "users", queryParams],
    queryFn: () => searchUsers(queryParams),
    placeholderData: keepPreviousData,
  });

  const rolesQuery = useQuery({
    queryKey: ["identity", "roles"],
    queryFn: listRoles,
    staleTime: 60_000,
  });

  const data = query.data;
  const items = data?.items ?? [];

  const filtersApplied =
    statusFilter !== "all" || emailFilter !== "all" || roleFilter !== null;
  const searchActive = debouncedSearch.length > 0 || filtersApplied;

  const clearFilters = () => {
    setSearch("");
    changeStatusFilter("all");
    changeEmailFilter("all");
    changeRoleFilter(null);
  };

  return (
    <div className="space-y-4 sm:space-y-6">
      <EntityPageHeader
        icon={Users}
        title={t("usersList.title")}
        count={data ? t("usersList.count", { count: data.totalCount }) : undefined}
        description={t("usersList.description")}
      >
        <Button
          onClick={() => setRegisterOpen(true)}
          className="h-9 flex-1 gap-1.5 rounded-lg px-4 text-[13px] font-semibold sm:flex-none"
        >
          <Plus className="size-4" />
          {t("usersList.inviteUser")}
        </Button>
      </EntityPageHeader>

      <EntitySearch
        value={search}
        onChange={setSearch}
        placeholder={t("usersList.searchPlaceholder")}
      />

      <div className="flex flex-wrap items-center gap-2">
        <EntityFilterPill
          label={t("usersList.filterAccountStatus")}
          value={statusFilter}
          onChange={changeStatusFilter}
          options={[
            { value: "all", label: t("usersList.filterAll") },
            { value: "active", label: t("usersList.filterActive") },
            { value: "inactive", label: t("usersList.filterInactive") },
          ]}
        />
        <EntityFilterPill
          label={t("usersList.filterEmailStatus")}
          value={emailFilter}
          onChange={changeEmailFilter}
          options={[
            { value: "all", label: t("usersList.filterAnyEmail") },
            { value: "confirmed", label: t("usersList.filterConfirmed") },
            { value: "unconfirmed", label: t("usersList.filterPending") },
          ]}
        />
        <Combobox
          label={t("usersList.filterRole")}
          value={roleFilter}
          onChange={changeRoleFilter}
          options={(rolesQuery.data ?? []).map((r) => ({
            value: r.id,
            label: r.name,
          }))}
          variant="filter"
          searchable
          clearable
        />
      </div>

      {query.isLoading && items.length === 0 ? (
        <EntityListLoading desktopColumns={DESKTOP_COLS} />
      ) : items.length === 0 ? (
        <EntityEmpty
          icon={Users}
          title={searchActive ? t("usersList.emptyFoundTitle") : t("usersList.emptyTitle")}
          body={
            searchActive
              ? debouncedSearch
                ? t("usersList.emptySearchBodyTerm", { term: debouncedSearch })
                : t("usersList.emptySearchBodyNoTerm")
              : t("usersList.emptyBody")
          }
          action={
            searchActive ? (
              <Button
                variant="outline"
                onClick={clearFilters}
                className="h-9 rounded-lg px-4 text-[13px]"
              >
                {t("usersList.clearFilters")}
              </Button>
            ) : (
              <Button
                onClick={() => setRegisterOpen(true)}
                className="h-9 rounded-lg px-4 text-[13px]"
              >
                <Plus className="mr-1.5 size-4" />
                {t("usersList.inviteUser")}
              </Button>
            )
          }
        />
      ) : (
        <div>
          <div className="mb-3 flex items-center justify-between">
            <p className="text-[12px] font-medium text-[var(--color-muted-foreground)]">
              {t("usersList.found", { count: data?.totalCount ?? 0 })}
            </p>
          </div>

          {/* Mobile: card list */}
          <div className="space-y-2 md:hidden">
            {items.map((user) => (
              <UserMobileCard key={user.id ?? user.userName} user={user} />
            ))}
          </div>

          {/* Desktop: table */}
          <EntityListCard className="hidden md:block">
            <EntityListHeader className={DESKTOP_COLS}>
              <span>{t("usersList.colName")}</span>
              <span>{t("usersList.colUsername")}</span>
              <span className="hidden lg:block">{t("usersList.colStatus")}</span>
              <span />
            </EntityListHeader>

            {items.map((user, i) => (
              <UserDesktopRow
                key={user.id ?? i}
                user={user}
                isLast={i === items.length - 1}
              />
            ))}
          </EntityListCard>

          <EntityPager
            page={data?.pageNumber ?? 1}
            totalPages={Math.max(data?.totalPages ?? 1, 1)}
            hasPrev={data?.hasPrevious ?? false}
            hasNext={data?.hasNext ?? false}
            onPrev={() => setPageNumber((p) => Math.max(1, p - 1))}
            onNext={() => setPageNumber((p) => p + 1)}
          />
        </div>
      )}

      {query.isError && (
        <div
          role="alert"
          className="rounded-lg border border-destructive/30 bg-destructive/6 px-3 py-2 text-sm text-[var(--color-destructive)]"
        >
          {describe(query.error)}
        </div>
      )}

      <PendingInvitations />

      <InviteUserDialog
        open={registerOpen}
        onClose={() => setRegisterOpen(false)}
      />
    </div>
  );
}

// ───────────────────────────────────────────────────────────────────────
//  Rows
// ───────────────────────────────────────────────────────────────────────

function UserMobileCard({ user }: { user: UserDto }) {
  const { t } = useTranslation("identity");
  const navigate = useNavigate();
  const display = fullName(user, t);
  const identityPath = useIdentityPath();
  const href = user.id ? identityPath("users", user.id) : "#";
  return (
    <EntityMobileCard
      href={href}
      onClick={(e: MouseEvent<HTMLAnchorElement>) => {
        // A plain tap goes through the router; a modified click (new tab) keeps the link's own way.
        if (!user.id || e.defaultPrevented || e.button !== 0 || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey) return;
        e.preventDefault();
        void navigate(href);
      }}
      aria-label={t("usersList.openAria", { name: display })}
      dim={!user.isActive}
    >
      <div className="flex items-center justify-between">
        <div className="flex min-w-0 items-center gap-3">
          <EntityInitialsAvatar name={display} size={40} />
          <div className="min-w-0">
            <p className="truncate text-[14px] font-medium text-[var(--color-foreground)]">
              {display}
            </p>
            <p className="mt-0.5 truncate text-[11px] text-[var(--color-muted-foreground)]">
              {user.email ?? t("usersList.noEmail")}
            </p>
          </div>
        </div>
        <ChevronRight className="size-4 shrink-0 text-[var(--color-border)]" />
      </div>
      <div className="mt-2 ml-[52px] flex flex-wrap items-center gap-1.5">
        <EntityStatusBadge tone={user.isActive ? "success" : "default"}>
          {user.isActive ? t("badge.active") : t("badge.inactive")}
        </EntityStatusBadge>
        <EntityStatusBadge tone={user.emailConfirmed ? "info" : "warning"}>
          {user.emailConfirmed ? t("badge.emailConfirmed") : t("badge.emailPending")}
        </EntityStatusBadge>
      </div>
    </EntityMobileCard>
  );
}

function UserDesktopRow({ user, isLast }: { user: UserDto; isLast: boolean }) {
  const { t } = useTranslation("identity");
  const display = fullName(user, t);
  const identityPath = useIdentityPath();
  const href = user.id ? identityPath("users", user.id) : "#";
  return (
    <EntityListRow className={DESKTOP_COLS} isLast={isLast} dim={!user.isActive}>
      {/* Name + email */}
      <Link
        to={href}
        aria-disabled={!user.id}
        className="flex min-w-0 items-center gap-3 outline-none"
      >
        <EntityInitialsAvatar name={display} size={36} />
        <div className="min-w-0">
          <span className="block truncate text-[14px] font-medium text-[var(--color-foreground)] transition-colors group-hover:text-[var(--color-primary-text)]">
            {display}
          </span>
          <span
            className={cn(
              "block truncate text-[12px] text-[var(--color-muted-foreground)]",
              !user.email && "italic opacity-60",
            )}
          >
            {user.email ?? t("usersList.noEmailFile")}
          </span>
        </div>
      </Link>

      {/* Username */}
      <code
        title={user.userName ?? undefined}
        className="truncate font-mono text-[12px] text-[var(--color-muted-foreground)]"
      >
        {user.userName ? `@${user.userName}` : "—"}
      </code>

      {/* Status (lg+) */}
      <div className="hidden items-center gap-1.5 lg:flex">
        <EntityStatusBadge tone={user.isActive ? "success" : "default"}>
          {user.isActive ? t("badge.active") : t("badge.inactive")}
        </EntityStatusBadge>
        <EntityStatusBadge tone={user.emailConfirmed ? "info" : "warning"}>
          {user.emailConfirmed ? t("usersList.badgeConfirmed") : t("usersList.badgePending")}
        </EntityStatusBadge>
      </div>

      <div className="flex items-center justify-end">
        <ChevronRight className="size-4 text-[var(--color-border)] transition-colors group-hover:text-[var(--color-muted-foreground)]" />
      </div>
    </EntityListRow>
  );
}

// ───────────────────────────────────────────────────────────────────────
//  Invite dialog — users are global: the address gets an e-mail, and its
//  owner accepts it with their own password (or their existing account).
// ───────────────────────────────────────────────────────────────────────

function InviteUserDialog({
  open,
  onClose,
}: {
  open: boolean;
  onClose: () => void;
}) {
  const { t } = useTranslation("identity");
  const queryClient = useQueryClient();
  const [firstName, setFirstName] = useState("");
  const [lastName, setLastName] = useState("");
  const [email, setEmail] = useState("");

  // Clear the form whenever the dialog closes — adjusted during render
  // (react.dev "adjusting state when a prop changes").
  const [wasOpen, setWasOpen] = useState(open);
  if (wasOpen !== open) {
    setWasOpen(open);
    if (!open) {
      setFirstName("");
      setLastName("");
      setEmail("");
    }
  }

  const mutation = useMutation({
    mutationFn: () =>
      inviteUser({
        email: email.trim(),
        firstName: firstName.trim() || undefined,
        lastName: lastName.trim() || undefined,
      }),
    onSuccess: () => {
      toast.success(t("usersList.toastInvited"), {
        description: t("usersList.toastInvitedDesc", { email: email.trim() }),
      });
      void queryClient.invalidateQueries({ queryKey: ["identity", "invitations"] });
      onClose();
    },
    onError: (err) =>
      toast.error(t("usersList.toastInviteFailed"), { description: describe(err) }),
  });

  const onSubmit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    if (!email.trim()) return;
    mutation.mutate();
  };

  return (
    <Dialog open={open} onOpenChange={(o) => (!o ? onClose() : undefined)}>
      <DialogContent className="!max-w-lg">
        <form onSubmit={onSubmit}>
          <DialogHeader>
            <DialogTitle>{t("usersList.inviteTitle")}</DialogTitle>
            <DialogDescription>
              {t("usersList.inviteDescription")}
            </DialogDescription>
          </DialogHeader>

          <DialogBody className="space-y-4">
            <Field id="invite-email" label={t("field.email")} required>
              <Input
                id="invite-email"
                type="email"
                value={email}
                onChange={(e) => setEmail(e.target.value)}
                placeholder={t("usersList.emailPlaceholder")}
                autoFocus
                required
              />
            </Field>

            <div className="grid gap-3 sm:grid-cols-2">
              <Field id="invite-first" label={t("field.firstName")} hint={t("usersList.nameHint")}>
                <Input
                  id="invite-first"
                  value={firstName}
                  onChange={(e) => setFirstName(e.target.value)}
                  placeholder={t("usersList.firstPlaceholder")}
                />
              </Field>
              <Field id="invite-last" label={t("field.lastName")}>
                <Input
                  id="invite-last"
                  value={lastName}
                  onChange={(e) => setLastName(e.target.value)}
                  placeholder={t("usersList.lastPlaceholder")}
                />
              </Field>
            </div>
          </DialogBody>

          <DialogFooter>
            <DialogClose asChild>
              <Button
                type="button"
                variant="outline"
                disabled={mutation.isPending}
              >
                {t("cancel")}
              </Button>
            </DialogClose>
            <Button
              type="submit"
              disabled={mutation.isPending || !email.trim()}
              className="gap-1.5"
            >
              <UserPlus className="h-4 w-4" />
              {mutation.isPending ? t("usersList.inviting") : t("usersList.inviteSubmit")}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}


export default UsersPage;
