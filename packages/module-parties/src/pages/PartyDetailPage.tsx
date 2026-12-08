import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  Badge,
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
  EntityDetailAvatar,
  EntityDetailBack,
  EntityDetailHero,
  EntityDetailSection,
  ErrorBand,
  Field,
  Input,
  Skeleton,
  Switch,
  toast,
  useCan,
} from "@trislabcompany/framework-ui";
import { Building2, Trash2, User } from "lucide-react";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Link, useNavigate, useParams } from "react-router";
import {
  deleteParty,
  findDuplicates,
  getParty,
  getPartiesSettings,
  searchParties,
  setDoNotContact,
  setMarketing,
  updateParty,
} from "../api/parties";
import type { MarketingStatus, PartyDto } from "../api/types";
import { DuplicateWarning } from "../components/DuplicateWarning";
import { PartyFormFields, formValuesOf, inputOf, type PartyFormValues } from "../components/PartyForm";
import { describe, useFormatDate } from "../lib/format";
import { usePartiesPath } from "../PartiesProvider";

export function PartyDetailPage() {
  const { t } = useTranslation("parties");
  const { partyId = "" } = useParams();
  const partiesPath = usePartiesPath();
  const query = useQuery({ queryKey: ["parties", "party", partyId], queryFn: () => getParty(partyId) });

  if (query.isLoading) {
    return (
      <div className="space-y-4">
        <Skeleton className="h-24 w-full" />
        <Skeleton className="h-64 w-full" />
      </div>
    );
  }
  if (query.isError || !query.data) {
    return (
      <div className="space-y-4">
        <EntityDetailBack to={partiesPath()} label={t("detail.back")} />
        <ErrorBand message={query.isError ? describe(query.error) : t("detail.notFound")} />
      </div>
    );
  }
  return <PartyDetail party={query.data} />;
}

function PartyDetail({ party }: { party: PartyDto }) {
  const { t } = useTranslation("parties");
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const partiesPath = usePartiesPath();
  const formatDate = useFormatDate();
  const canUpdate = useCan("Permissions.Parties.Parties.Update");
  const canDelete = useCan("Permissions.Parties.Parties.Delete");
  const canContact = useCan("Permissions.Parties.Parties.Contact");
  const [confirmDelete, setConfirmDelete] = useState(false);
  const settings = useQuery({ queryKey: ["parties", "settings"], queryFn: getPartiesSettings });
  const people = useQuery({
    queryKey: ["parties", "people", party.id],
    queryFn: () => searchParties({ organizationId: party.id, pageSize: 100 }),
    enabled: party.kind === "Organization",
  });

  const refresh = () => queryClient.invalidateQueries({ queryKey: ["parties"] });

  const remove = useMutation({
    mutationFn: () => deleteParty(party.id),
    onSuccess: () => {
      toast.success(t("detail.toastDeleted"));
      void refresh();
      navigate(partiesPath());
    },
    onError: (error) => toast.error(t("detail.toastDeleteFailed"), { description: describe(error) }),
  });

  return (
    <div className="space-y-5 pb-12">
      <EntityDetailBack to={partiesPath()} label={t("detail.back")} />
      <EntityDetailHero
        avatar={<EntityDetailAvatar name={party.name} icon={party.kind === "Organization" ? Building2 : User} />}
        title={party.name}
        badges={
          <>
            <Badge variant="outline">{t(`kind.${party.kind}`)}</Badge>
            {party.doNotContact && <Badge variant="outline">{t("flag.doNotContact")}</Badge>}
          </>
        }
        subtitle={
          party.organizationId && party.organizationName ? (
            <Link to={partiesPath(party.organizationId)} className="underline">
              {party.organizationName}
            </Link>
          ) : (
            [party.email, party.phone].filter(Boolean).join(" · ") || t("detail.noContact")
          )
        }
        actions={
          canDelete ? (
            <Button variant="destructive" size="sm" onClick={() => setConfirmDelete(true)}>
              <Trash2 className="mr-1 h-3.5 w-3.5" /> {t("detail.delete")}
            </Button>
          ) : undefined
        }
      />

      <EntityDetailSection title={t("detail.sectionDetails")} description={t("detail.sectionDetailsHint")}>
        <EditPartyForm party={party} canUpdate={canUpdate} onSaved={refresh} />
      </EntityDetailSection>

      <EntityDetailSection title={t("detail.sectionContact")} description={t("detail.sectionContactHint")}>
        <ContactPreferences party={party} canContact={canContact} onSaved={refresh} />
      </EntityDetailSection>

      {settings.data?.marketingFieldsEnabled && (
        <EntityDetailSection title={t("detail.sectionMarketing")} description={t("detail.sectionMarketingHint")}>
          <MarketingFields party={party} canContact={canContact} onSaved={refresh} formatDate={formatDate} />
        </EntityDetailSection>
      )}

      {party.kind === "Organization" && (
        <EntityDetailSection title={t("detail.sectionPeople")} padded={false}>
          {people.data && people.data.items.length > 0 ? (
            <ul className="divide-y divide-[var(--color-border)]">
              {people.data.items.map((person) => (
                <li key={person.id} className="px-5 py-3 text-[13px]">
                  <Link to={partiesPath(person.id)} className="font-medium text-[var(--color-primary-text)] underline">
                    {person.name}
                  </Link>
                  {person.email ? <span className="text-[var(--color-muted-foreground)]"> · {person.email}</span> : null}
                </li>
              ))}
            </ul>
          ) : (
            <p className="px-5 py-4 text-[13px] text-[var(--color-muted-foreground)]">{t("detail.noPeople")}</p>
          )}
        </EntityDetailSection>
      )}

      <Dialog open={confirmDelete} onOpenChange={setConfirmDelete}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{t("detail.deleteTitle", { name: party.name })}</DialogTitle>
            <DialogDescription>{t("detail.deleteBody")}</DialogDescription>
          </DialogHeader>
          <DialogBody />
          <DialogFooter>
            <DialogClose asChild>
              <Button variant="outline" disabled={remove.isPending}>
                {t("cancel")}
              </Button>
            </DialogClose>
            <Button variant="destructive" disabled={remove.isPending} onClick={() => remove.mutate()}>
              {t("detail.deleteConfirm")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </div>
  );
}

function EditPartyForm({ party, canUpdate, onSaved }: { party: PartyDto; canUpdate: boolean; onSaved: () => void }) {
  const { t } = useTranslation("parties");
  const [values, setValues] = useState<PartyFormValues>(() => formValuesOf(party));
  const [duplicates, setDuplicates] = useState<PartyDto[]>([]);

  const save = useMutation({
    mutationFn: async ({ allowDuplicate }: { allowDuplicate: boolean }) => {
      if (!allowDuplicate) {
        const found = await findDuplicates(values.email, values.taxNumber, party.id);
        if (found.length > 0) return found;
      }
      await updateParty(party.id, { ...inputOf(values, allowDuplicate), organizationId: party.kind === "Person" ? values.organizationId : null });
      return [];
    },
    onSuccess: (found) => {
      setDuplicates(found);
      if (found.length > 0) return;
      toast.success(t("detail.toastSaved"));
      onSaved();
    },
    onError: (error) => toast.error(t("detail.toastSaveFailed"), { description: describe(error) }),
  });

  return (
    <form
      className="space-y-4"
      onSubmit={(event) => {
        event.preventDefault();
        if (values.name.trim()) save.mutate({ allowDuplicate: false });
      }}
    >
      <fieldset disabled={!canUpdate || save.isPending} className="space-y-4 border-0 p-0">
        <PartyFormFields
          kind={party.kind}
          values={values}
          onChange={(next) => {
            setValues(next);
            setDuplicates([]);
          }}
          idPrefix="edit-party"
        />
      </fieldset>
      {duplicates.length > 0 && (
        <DuplicateWarning duplicates={duplicates} busy={save.isPending} onSaveAnyway={() => save.mutate({ allowDuplicate: true })} />
      )}
      {canUpdate && (
        <Button type="submit" disabled={save.isPending || !values.name.trim()}>
          {save.isPending ? t("detail.saving") : t("detail.save")}
        </Button>
      )}
    </form>
  );
}

function ContactPreferences({ party, canContact, onSaved }: { party: PartyDto; canContact: boolean; onSaved: () => void }) {
  const { t } = useTranslation("parties");
  const [reason, setReason] = useState(party.doNotContactReason ?? "");
  const mutation = useMutation({
    mutationFn: (doNotContact: boolean) => setDoNotContact(party.id, doNotContact, doNotContact ? reason.trim() || undefined : undefined),
    onSuccess: () => {
      toast.success(t("detail.toastSaved"));
      onSaved();
    },
    onError: (error) => toast.error(t("detail.toastSaveFailed"), { description: describe(error) }),
  });
  return (
    <div className="space-y-4">
      <div className="flex items-center justify-between gap-3">
        <div className="min-w-0">
          <span className="block text-[13px] font-medium text-[var(--color-foreground)]">{t("contact.doNotContact")}</span>
          <span className="block text-[12px] text-[var(--color-muted-foreground)]">{t("contact.doNotContactHint")}</span>
        </div>
        <Switch
          checked={party.doNotContact}
          disabled={!canContact || mutation.isPending}
          onCheckedChange={(checked) => mutation.mutate(checked)}
          aria-label={t("contact.doNotContact")}
        />
      </div>
      <Field id="dnc-reason" label={t("contact.reason")}>
        <Input
          id="dnc-reason"
          value={reason}
          disabled={!canContact || mutation.isPending}
          onChange={(event) => setReason(event.target.value)}
          maxLength={500}
        />
      </Field>
      {party.doNotContact && (
        <p className="text-[12px] text-[var(--color-muted-foreground)]">{t("contact.setOn", { date: party.doNotContactOnUtc?.slice(0, 10) ?? "" })}</p>
      )}
    </div>
  );
}

function MarketingFields({
  party,
  canContact,
  onSaved,
  formatDate,
}: {
  party: PartyDto;
  canContact: boolean;
  onSaved: () => void;
  formatDate: (iso: string | null | undefined) => string;
}) {
  const { t } = useTranslation("parties");
  const [source, setSource] = useState(party.source ?? "");
  const [basis, setBasis] = useState(party.legalBasisNote ?? "");
  const [status, setStatus] = useState<MarketingStatus>(party.marketingStatus);
  const mutation = useMutation({
    mutationFn: () => setMarketing(party.id, { source: source.trim() || undefined, legalBasisNote: basis.trim() || undefined, marketingStatus: status }),
    onSuccess: () => {
      toast.success(t("detail.toastSaved"));
      onSaved();
    },
    onError: (error) => toast.error(t("detail.toastSaveFailed"), { description: describe(error) }),
  });
  return (
    <form
      className="space-y-4"
      onSubmit={(event) => {
        event.preventDefault();
        mutation.mutate();
      }}
    >
      <fieldset disabled={!canContact || mutation.isPending} className="space-y-4 border-0 p-0">
        <Field id="marketing-status" label={t("marketing.status")}>
          <Combobox
            id="marketing-status"
            label={t("marketing.status")}
            value={status}
            onChange={(value) => setStatus((value as MarketingStatus | null) ?? "Unknown")}
            options={(["Unknown", "OptedIn", "OptedOut"] as const).map((value) => ({ value, label: t(`marketing.${value}`) }))}
          />
        </Field>
        <Field id="marketing-source" label={t("marketing.source")}>
          <Input id="marketing-source" value={source} onChange={(event) => setSource(event.target.value)} maxLength={200} />
        </Field>
        <Field id="marketing-basis" label={t("marketing.legalBasis")} hint={t("marketing.legalBasisHint")}>
          <Input id="marketing-basis" value={basis} onChange={(event) => setBasis(event.target.value)} maxLength={1000} />
        </Field>
      </fieldset>
      {party.marketingStatusSetOnUtc && (
        <p className="text-[12px] text-[var(--color-muted-foreground)]">
          {t("marketing.setOn", { date: formatDate(party.marketingStatusSetOnUtc) })}
        </p>
      )}
      {canContact && (
        <Button type="submit" disabled={mutation.isPending}>
          {t("detail.save")}
        </Button>
      )}
    </form>
  );
}

export default PartyDetailPage;
