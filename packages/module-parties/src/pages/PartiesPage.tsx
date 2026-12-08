import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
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
  EntityInitialsAvatar,
  EntityListCard,
  EntityListHeader,
  EntityListLoading,
  EntityListRow,
  EntityPageHeader,
  EntitySearch,
  EntityStatusBadge,
  Field,
  toast,
  useCan,
} from "@trislabcompany/framework-ui";
import { Plus, Search, Users } from "lucide-react";
import { useEffect, useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { Link, useNavigate } from "react-router";
import { createParty, findDuplicates, searchParties } from "../api/parties";
import type { PartyDto, PartyKind } from "../api/types";
import { DuplicateWarning } from "../components/DuplicateWarning";
import { EMPTY_PARTY_FORM, PartyFormFields, inputOf, type PartyFormValues } from "../components/PartyForm";
import { describe } from "../lib/format";
import { usePartiesPath } from "../PartiesProvider";

const DESKTOP_COLUMNS = "grid-cols-[1fr_1fr_160px_120px]";
const PAGE_SIZE = 20;

export function PartiesPage() {
  const { t } = useTranslation("parties");
  const canCreate = useCan("Permissions.Parties.Parties.Create");
  const partiesPath = usePartiesPath();
  const [createOpen, setCreateOpen] = useState(false);
  const [search, setSearch] = useState("");
  const [debounced, setDebounced] = useState("");
  const [kind, setKind] = useState<PartyKind | null>(null);
  const [pageNumber, setPageNumber] = useState(1);

  useEffect(() => {
    const handle = setTimeout(() => {
      setDebounced(search.trim());
      setPageNumber(1);
    }, 250);
    return () => clearTimeout(handle);
  }, [search]);

  const query = useQuery({
    queryKey: ["parties", "list", { search: debounced, kind, pageNumber }],
    queryFn: () => searchParties({ search: debounced || undefined, kind: kind ?? undefined, pageNumber, pageSize: PAGE_SIZE }),
  });
  const parties = query.data?.items ?? [];
  const searchActive = debounced.length > 0 || kind !== null;

  return (
    <div className="space-y-4 sm:space-y-6">
      <EntityPageHeader
        icon={Users}
        title={t("list.title")}
        count={query.data ? t("list.count", { count: query.data.totalCount }) : undefined}
        description={t("list.description")}
      >
        {canCreate && (
          <Button onClick={() => setCreateOpen(true)} className="h-9 flex-1 gap-1.5 rounded-lg px-4 text-[13px] font-semibold sm:flex-none">
            <Plus className="size-4" />
            {t("list.new")}
          </Button>
        )}
      </EntityPageHeader>

      <div className="flex flex-wrap items-center gap-3">
        <div className="min-w-[240px] flex-1">
          <EntitySearch value={search} onChange={setSearch} placeholder={t("list.searchPlaceholder")} />
        </div>
        <Combobox
          variant="filter"
          label={t("list.kindFilter")}
          value={kind}
          onChange={(value) => {
            setKind((value as PartyKind | null) ?? null);
            setPageNumber(1);
          }}
          options={[
            { value: "Person", label: t("kind.Person") },
            { value: "Organization", label: t("kind.Organization") },
          ]}
          clearable
          emptyOptionLabel={t("list.allKinds")}
        />
      </div>

      {query.isLoading ? (
        <EntityListLoading rows={6} desktopColumns={DESKTOP_COLUMNS} />
      ) : parties.length === 0 ? (
        <EntityEmpty
          icon={searchActive ? Search : Users}
          title={searchActive ? t("list.emptyFoundTitle") : t("list.emptyTitle")}
          body={searchActive ? t("list.emptyFoundBody") : t("list.emptyBody")}
          action={
            searchActive ? (
              <Button
                variant="outline"
                onClick={() => {
                  setSearch("");
                  setKind(null);
                }}
                className="h-9 rounded-lg px-4 text-[13px]"
              >
                {t("list.clear")}
              </Button>
            ) : canCreate ? (
              <Button onClick={() => setCreateOpen(true)} className="h-9 rounded-lg px-4 text-[13px]">
                <Plus className="mr-1.5 size-4" />
                {t("list.new")}
              </Button>
            ) : undefined
          }
        />
      ) : (
        <>
          <EntityListCard>
            <EntityListHeader className={DESKTOP_COLUMNS}>
              <span>{t("list.colName")}</span>
              <span>{t("list.colContact")}</span>
              <span>{t("list.colKind")}</span>
              <span>{t("list.colFlags")}</span>
            </EntityListHeader>
            {parties.map((party, index) => (
              <PartyRow key={party.id} party={party} href={partiesPath(party.id)} isLast={index === parties.length - 1} />
            ))}
          </EntityListCard>
          {query.data && query.data.totalPages > 1 && (
            <div className="flex items-center justify-between">
              <Button variant="outline" size="sm" disabled={!query.data.hasPrevious} onClick={() => setPageNumber((n) => n - 1)}>
                {t("list.previous")}
              </Button>
              <span className="text-[12px] text-[var(--color-muted-foreground)]">
                {t("list.page", { page: query.data.pageNumber, pages: query.data.totalPages })}
              </span>
              <Button variant="outline" size="sm" disabled={!query.data.hasNext} onClick={() => setPageNumber((n) => n + 1)}>
                {t("list.next")}
              </Button>
            </div>
          )}
        </>
      )}

      {query.isError && (
        <div role="alert" className="rounded-lg border border-destructive/30 bg-destructive/6 px-3 py-2 text-sm text-[var(--color-destructive)]">
          {describe(query.error)}
        </div>
      )}

      <CreatePartyDialog open={createOpen} onClose={() => setCreateOpen(false)} />
    </div>
  );
}

function PartyRow({ party, href, isLast }: { party: PartyDto; href: string; isLast: boolean }) {
  const { t } = useTranslation("parties");
  return (
    <EntityListRow className={DESKTOP_COLUMNS} isLast={isLast}>
      <Link to={href} className="flex min-w-0 items-center gap-3 outline-none">
        <EntityInitialsAvatar name={party.name} size={36} />
        <div className="min-w-0">
          <span className="block truncate text-[14px] font-medium text-[var(--color-foreground)]">{party.name}</span>
          {party.organizationName && (
            <span className="block truncate text-[12px] text-[var(--color-muted-foreground)]">{party.organizationName}</span>
          )}
        </div>
      </Link>
      <div className="min-w-0 text-[12.5px] text-[var(--color-muted-foreground)]">
        <span className="block truncate">{party.email ?? "—"}</span>
        <span className="block truncate">{party.phone ?? ""}</span>
      </div>
      <span className="text-[12px] text-[var(--color-muted-foreground)]">{t(`kind.${party.kind}`)}</span>
      <div className="flex flex-wrap gap-1.5">
        {party.doNotContact && <EntityStatusBadge tone="warning">{t("flag.doNotContact")}</EntityStatusBadge>}
      </div>
    </EntityListRow>
  );
}

function CreatePartyDialog({ open, onClose }: { open: boolean; onClose: () => void }) {
  const { t } = useTranslation("parties");
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const partiesPath = usePartiesPath();
  const [kind, setKind] = useState<PartyKind>("Person");
  const [values, setValues] = useState<PartyFormValues>(EMPTY_PARTY_FORM);
  const [duplicates, setDuplicates] = useState<PartyDto[]>([]);

  const [wasOpen, setWasOpen] = useState(open);
  if (wasOpen !== open) {
    setWasOpen(open);
    if (!open) {
      setKind("Person");
      setValues(EMPTY_PARTY_FORM);
      setDuplicates([]);
    }
  }

  const mutation = useMutation({
    mutationFn: async ({ allowDuplicate }: { allowDuplicate: boolean }) => {
      if (!allowDuplicate) {
        const found = await findDuplicates(values.email, values.taxNumber);
        if (found.length > 0) return { duplicates: found, id: null };
      }
      const id = await createParty({ kind, ...inputOf(values, allowDuplicate), organizationId: kind === "Person" ? values.organizationId : null });
      return { duplicates: [], id };
    },
    onSuccess: ({ duplicates: found, id }) => {
      setDuplicates(found);
      if (id === null) return;
      toast.success(t("create.toastCreated"));
      void queryClient.invalidateQueries({ queryKey: ["parties"] });
      onClose();
      navigate(partiesPath(id));
    },
    onError: (error) => toast.error(t("create.toastFailed"), { description: describe(error) }),
  });

  const onSubmit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!values.name.trim()) return;
    mutation.mutate({ allowDuplicate: false });
  };

  return (
    <Dialog open={open} onOpenChange={(o) => (!o ? onClose() : undefined)}>
      <DialogContent>
        <form onSubmit={onSubmit}>
          <DialogHeader>
            <DialogTitle>{t("create.title")}</DialogTitle>
            <DialogDescription>{t("create.description")}</DialogDescription>
          </DialogHeader>
          <DialogBody className="space-y-4">
            <Field id="party-kind" label={t("field.kind")}>
              <Combobox
                id="party-kind"
                label={t("field.kind")}
                value={kind}
                onChange={(value) => {
                  setKind((value as PartyKind | null) ?? "Person");
                  setDuplicates([]);
                }}
                options={[
                  { value: "Person", label: t("kind.Person") },
                  { value: "Organization", label: t("kind.Organization") },
                ]}
              />
            </Field>
            <PartyFormFields
              kind={kind}
              values={values}
              onChange={(next) => {
                setValues(next);
                setDuplicates([]);
              }}
              idPrefix="create-party"
            />
            {duplicates.length > 0 && (
              <DuplicateWarning duplicates={duplicates} busy={mutation.isPending} onSaveAnyway={() => mutation.mutate({ allowDuplicate: true })} />
            )}
          </DialogBody>
          <DialogFooter>
            <DialogClose asChild>
              <Button type="button" variant="outline" disabled={mutation.isPending}>
                {t("cancel")}
              </Button>
            </DialogClose>
            <Button type="submit" disabled={mutation.isPending || !values.name.trim()}>
              {mutation.isPending ? t("create.creating") : t("create.submit")}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}

export default PartiesPage;
