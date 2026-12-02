import { useEffect, useMemo, useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { Link, useNavigate } from "react-router";
import {
  useMutation,
  useQuery,
  useQueryClient,
} from "@tanstack/react-query";
import {
  ChevronRight,
  Plus,
  Search,
  Star,
  UsersRound,
} from "lucide-react";
import {
  createGroup,
  listGroups,
  type GroupDto,
} from "../../api/identity";
import {
  Button,
  Dialog,
  DialogBody,
  DialogClose,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
  EntityEmpty,
  EntityInitialsAvatar,
  EntityListCard,
  EntityListHeader,
  EntityListLoading,
  EntityListRow,
  EntityMobileCard,
  EntityPageHeader,
  EntitySearch,
  EntityStatusBadge,
  Field,
  Input,
  Switch,
  cn,
  toast,
  useCan,
} from "@trislabcompany/framework-ui";
import { useIdentityPath } from "../../IdentityProvider";
import { describe } from "../../lib/format";

// The theme's plain tone colour on the avatar's tint is below the 4.5:1 text contrast WCAG AA asks for; this keeps the tint and darkens the text.
const AVATAR_TEXT = "[&>span]:text-[var(--color-primary-text)]";

const DESKTOP_COLUMNS = "grid-cols-[1fr_160px_120px_24px]";

export function GroupsPage() {
  const { t } = useTranslation("identityGroups");
  const canCreate = useCan("Permissions.Groups.Create");
  const [createOpen, setCreateOpen] = useState(false);
  const [search, setSearch] = useState("");
  const [debounced, setDebounced] = useState("");

  useEffect(() => {
    const t = setTimeout(() => setDebounced(search.trim()), 250);
    return () => clearTimeout(t);
  }, [search]);

  const query = useQuery({
    queryKey: ["identity", "groups", { search: debounced }],
    queryFn: () => listGroups(debounced || undefined),
  });

  const groups = useMemo(() => query.data ?? [], [query.data]);

  const searchActive = debounced.length > 0;

  return (
    <div className="space-y-4 sm:space-y-6">
      <EntityPageHeader
        icon={UsersRound}
        title={t("groupsList.title")}
        count={query.data ? t("groupsList.count", { count: groups.length }) : undefined}
        description={t("groupsList.description")}
      >
        {canCreate && (
          <Button
            onClick={() => setCreateOpen(true)}
            className="h-9 flex-1 gap-1.5 rounded-lg px-4 text-[13px] font-semibold sm:flex-none"
          >
            <Plus className="size-4" />
            {t("groupsList.newGroup")}
          </Button>
        )}
      </EntityPageHeader>

      <EntitySearch
        value={search}
        onChange={setSearch}
        placeholder={t("groupsList.searchPlaceholder")}
      />

      {query.isLoading ? (
        <EntityListLoading rows={6} desktopColumns={DESKTOP_COLUMNS} />
      ) : groups.length === 0 ? (
        <EntityEmpty
          icon={searchActive ? Search : UsersRound}
          title={searchActive ? t("groupsList.emptyFoundTitle") : t("groupsList.emptyTitle")}
          body={
            searchActive
              ? debounced
                ? t("groupsList.emptySearchBodyTerm", { term: debounced })
                : t("groupsList.emptySearchBodyNoTerm")
              : t("groupsList.emptyBody")
          }
          action={
            searchActive ? (
              <Button variant="outline" onClick={() => setSearch("")} className="h-9 rounded-lg px-4 text-[13px]">
                {t("groupsList.clearSearch")}
              </Button>
            ) : canCreate ? (
              <Button onClick={() => setCreateOpen(true)} className="h-9 rounded-lg px-4 text-[13px]">
                <Plus className="mr-1.5 size-4" />
                {t("groupsList.addGroup")}
              </Button>
            ) : undefined
          }
        />
      ) : (
        <div>
          <div className="mb-3 flex items-center justify-between">
            <p className="text-[12px] font-medium text-[var(--color-muted-foreground)]">
              {t("groupsList.found", { count: groups.length })}
            </p>
          </div>

          {/* Mobile cards */}
          <div className="space-y-2 md:hidden">
            {groups.map((group) => (
              <MobileGroupCard key={group.id} group={group} />
            ))}
          </div>

          {/* Desktop table */}
          <EntityListCard className="hidden md:block">
            <EntityListHeader className={DESKTOP_COLUMNS}>
              <span>{t("groupsList.colGroup")}</span>
              <span>{t("groupsList.colComposition")}</span>
              <span>{t("groupsList.colFlags")}</span>
              <span />
            </EntityListHeader>
            {groups.map((group, i) => (
              <DesktopGroupRow
                key={group.id}
                group={group}
                isLast={i === groups.length - 1}
              />
            ))}
          </EntityListCard>
        </div>
      )}

      {query.isError && (
        <div
          role="alert"
          className="flex items-start gap-2 rounded-lg border border-destructive/30 bg-destructive/6 px-3 py-2 text-sm text-[var(--color-destructive)]"
        >
          <span>{describe(query.error)}</span>
        </div>
      )}

      <CreateGroupDialog open={createOpen} onClose={() => setCreateOpen(false)} />
    </div>
  );
}

function MobileGroupCard({ group }: { group: GroupDto }) {
  const { t } = useTranslation("identityGroups");
  const identityPath = useIdentityPath();
  const navigate = useNavigate();
  const href = identityPath("groups", group.id);
  return (
    <EntityMobileCard
      href={href}
      aria-label={t("groupsList.openAria", { name: group.name })}
      onClick={(e) => {
        e.preventDefault();
        navigate(href);
      }}
    >
      <div className="flex items-center justify-between">
        <div className="flex min-w-0 items-center gap-3">
          <EntityInitialsAvatar name={group.name} size={40} className={AVATAR_TEXT} />
          <div className="min-w-0">
            <div className="flex items-center gap-1.5">
              <p className="truncate text-[14px] font-medium text-[var(--color-foreground)]">
                {group.name}
              </p>
              {group.isDefault && (
                <EntityStatusBadge tone="info">
                  <Star className="mr-0.5 size-2.5" />
                  {t("groupsList.default")}
                </EntityStatusBadge>
              )}
              {group.isSystemGroup && (
                <EntityStatusBadge tone="default">{t("groupsList.system")}</EntityStatusBadge>
              )}
            </div>
            <p
              className={cn(
                "mt-0.5 line-clamp-1 text-[12px] text-[var(--color-muted-foreground)]",
                !group.description && "italic opacity-70",
              )}
            >
              {group.description ?? t("groupsList.noDescription")}
            </p>
          </div>
        </div>
        <ChevronRight className="size-4 shrink-0 text-[var(--color-border)]" />
      </div>
      <div className="mt-2 ml-[52px] flex flex-wrap items-center gap-2 text-[11px] text-[var(--color-muted-foreground)]">
        <span>
          {t("groupsList.member", { count: group.memberCount })}
        </span>
        <span className="opacity-40">·</span>
        <span>
          {t("groupsList.role", { count: group.roleNames?.length ?? 0 })}
        </span>
      </div>
    </EntityMobileCard>
  );
}

function DesktopGroupRow({
  group,
  isLast,
}: {
  group: GroupDto;
  isLast: boolean;
}) {
  const { t } = useTranslation("identityGroups");
  const identityPath = useIdentityPath();
  return (
    <EntityListRow className={DESKTOP_COLUMNS} isLast={isLast}>
      {/* Name + description. The link is the row's one control; a button around it would nest interactive elements. */}
      <Link
        to={identityPath("groups", group.id)}
        className="flex min-w-0 items-center gap-3 outline-none"
      >
        <EntityInitialsAvatar name={group.name} size={36} className={AVATAR_TEXT} />
        <div className="min-w-0">
          <div className="flex items-center gap-1.5">
            <span className="truncate text-[14px] font-medium text-[var(--color-foreground)] transition-colors group-hover:text-[var(--color-primary-text)]">
              {group.name}
            </span>
          </div>
          <p
            className={cn(
              "mt-0.5 truncate text-[12px] text-[var(--color-muted-foreground)]",
              !group.description && "italic opacity-70",
            )}
          >
            {group.description ?? t("groupsList.noDescription")}
          </p>
        </div>
      </Link>

      {/* Composition */}
      <div className="flex flex-col text-[12px] text-[var(--color-muted-foreground)]">
        <span className="font-mono text-[11px] uppercase tracking-wider text-[var(--color-foreground)]">
          {t("groupsList.member", { count: group.memberCount })}
        </span>
        <span className="font-mono text-[11px] uppercase tracking-wider">
          {t("groupsList.role", { count: group.roleNames?.length ?? 0 })}
        </span>
      </div>

      {/* Flags */}
      <div className="flex flex-wrap items-center gap-1.5">
        {group.isDefault && (
          <EntityStatusBadge tone="info">
            <Star className="mr-0.5 size-2.5" />
            {t("groupsList.default")}
          </EntityStatusBadge>
        )}
        {group.isSystemGroup && (
          <EntityStatusBadge tone="default">{t("groupsList.system")}</EntityStatusBadge>
        )}
        {!group.isDefault && !group.isSystemGroup && (
          <span className="text-[12px] text-muted-foreground">
            —
          </span>
        )}
      </div>

      {/* Trailing chevron */}
      <ChevronRight className="size-4 text-[var(--color-border)] transition-colors group-hover:text-[var(--color-muted-foreground)]" />
    </EntityListRow>
  );
}

function CreateGroupDialog({ open, onClose }: { open: boolean; onClose: () => void }) {
  const { t } = useTranslation("identityGroups");
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const identityPath = useIdentityPath();
  const [name, setName] = useState("");
  const [description, setDescription] = useState("");
  const [isDefault, setIsDefault] = useState(false);

  // Clear the form whenever the dialog closes — adjusted during render
  // (react.dev "adjusting state when a prop changes").
  const [wasOpen, setWasOpen] = useState(open);
  if (wasOpen !== open) {
    setWasOpen(open);
    if (!open) {
      setName("");
      setDescription("");
      setIsDefault(false);
    }
  }

  const mutation = useMutation({
    mutationFn: () =>
      createGroup({
        name: name.trim(),
        description: description.trim() || undefined,
        isDefault,
        roleIds: [],
      }),
    onSuccess: (group) => {
      toast.success(t("groupsList.toastCreated"), { description: t("groupsList.toastCreatedDesc") });
      void queryClient.invalidateQueries({ queryKey: ["identity", "groups"] });
      onClose();
      navigate(identityPath("groups", group.id));
    },
    onError: (err) => toast.error(t("groupsList.toastCreateFailed"), { description: describe(err) }),
  });

  const onSubmit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    if (!name.trim()) return;
    mutation.mutate();
  };

  return (
    <Dialog open={open} onOpenChange={(o) => (!o ? onClose() : undefined)}>
      <DialogContent>
        <form onSubmit={onSubmit}>
          <DialogHeader>
            <DialogTitle>{t("groupsList.createTitle")}</DialogTitle>
            <DialogDescription>
              {t("groupsList.createDescription")}
            </DialogDescription>
          </DialogHeader>
          <DialogBody className="space-y-4">
            <Field id="group-name" label={t("field.name")} required>
              <Input
                id="group-name"
                value={name}
                onChange={(e) => setName(e.target.value)}
                placeholder={t("groupsList.namePlaceholder")}
                required
                autoFocus
                maxLength={128}
              />
            </Field>
            <Field
              id="group-description"
              label={t("field.description")}
              hint={t("groupsList.descHint")}
            >
              <Input
                id="group-description"
                value={description}
                onChange={(e) => setDescription(e.target.value)}
                placeholder={t("groupsList.descPlaceholder")}
                maxLength={512}
              />
            </Field>
            <div className="flex items-center justify-between gap-3 rounded-lg border border-[var(--color-border)] bg-[var(--color-muted)] px-4 py-3">
              <div className="min-w-0">
                <span className="block text-[11.5px] font-semibold uppercase tracking-wider text-[var(--color-muted-foreground)]">
                  {t("groupsList.defaultLabel")}
                </span>
                <span className="mt-0.5 block text-[12.5px] text-[var(--color-muted-foreground)]">
                  {t("groupsList.defaultHint")}
                </span>
              </div>
              <Switch
                checked={isDefault}
                onCheckedChange={setIsDefault}
                aria-label={t("groupsList.defaultLabel")}
              />
            </div>
          </DialogBody>
          <DialogFooter>
            <DialogClose asChild>
              <Button type="button" variant="outline" disabled={mutation.isPending}>
                {t("cancel")}
              </Button>
            </DialogClose>
            <Button type="submit" disabled={mutation.isPending || !name.trim()}>
              {mutation.isPending ? t("groupsList.creating") : t("groupsList.createSubmit")}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}

export default GroupsPage;
