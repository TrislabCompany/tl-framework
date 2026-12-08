import { Combobox, Field, Input } from "@trislabcompany/framework-ui";
import { useTranslation } from "react-i18next";
import type { PartyDto, PartyInput, PartyKind } from "../api/types";
import { PartyPicker } from "./PartyPicker";

/** The register fields as text in a form. */
export interface PartyFormValues {
  name: string;
  email: string;
  phone: string;
  taxNumber: string;
  addressLine: string;
  postalCode: string;
  city: string;
  countryCode: string;
  language: string;
  organizationId: string | null;
}

export const EMPTY_PARTY_FORM: PartyFormValues = {
  name: "",
  email: "",
  phone: "",
  taxNumber: "",
  addressLine: "",
  postalCode: "",
  city: "",
  countryCode: "",
  language: "",
  organizationId: null,
};

export function formValuesOf(party: PartyDto): PartyFormValues {
  return {
    name: party.name,
    email: party.email ?? "",
    phone: party.phone ?? "",
    taxNumber: party.taxNumber ?? "",
    addressLine: party.addressLine ?? "",
    postalCode: party.postalCode ?? "",
    city: party.city ?? "",
    countryCode: party.countryCode ?? "",
    language: party.language ?? "",
    organizationId: party.organizationId,
  };
}

/** The request body of a form; empty text is sent as nothing. */
export function inputOf(values: PartyFormValues, allowDuplicate = false): PartyInput {
  const text = (value: string) => value.trim() || undefined;
  return {
    name: values.name.trim(),
    email: text(values.email),
    phone: text(values.phone),
    taxNumber: text(values.taxNumber),
    addressLine: text(values.addressLine),
    postalCode: text(values.postalCode),
    city: text(values.city),
    countryCode: text(values.countryCode)?.toUpperCase(),
    language: text(values.language),
    organizationId: values.organizationId,
    allowDuplicate,
  };
}

const LANGUAGES = ["sl-SI", "en-US"] as const;

/** The fields of a party; a natural person also chooses the legal person it belongs to. */
export function PartyFormFields({
  kind,
  values,
  onChange,
  idPrefix = "party",
}: {
  kind: PartyKind;
  values: PartyFormValues;
  onChange: (values: PartyFormValues) => void;
  idPrefix?: string;
}) {
  const { t } = useTranslation("parties");
  const set = (patch: Partial<PartyFormValues>) => onChange({ ...values, ...patch });
  return (
    <div className="grid gap-4 sm:grid-cols-2">
      <div className="sm:col-span-2">
        <Field id={`${idPrefix}-name`} label={t("field.name")} required>
          <Input id={`${idPrefix}-name`} value={values.name} onChange={(e) => set({ name: e.target.value })} maxLength={200} required />
        </Field>
      </div>
      <Field id={`${idPrefix}-email`} label={t("field.email")}>
        <Input id={`${idPrefix}-email`} type="email" value={values.email} onChange={(e) => set({ email: e.target.value })} maxLength={254} />
      </Field>
      <Field id={`${idPrefix}-phone`} label={t("field.phone")}>
        <Input id={`${idPrefix}-phone`} type="tel" value={values.phone} onChange={(e) => set({ phone: e.target.value })} maxLength={40} />
      </Field>
      <Field id={`${idPrefix}-tax`} label={t("field.taxNumber")}>
        <Input id={`${idPrefix}-tax`} value={values.taxNumber} onChange={(e) => set({ taxNumber: e.target.value })} maxLength={32} />
      </Field>
      <Field id={`${idPrefix}-language`} label={t("field.language")}>
        <Combobox
          id={`${idPrefix}-language`}
          label={t("field.language")}
          value={values.language || null}
          onChange={(language) => set({ language: language ?? "" })}
          options={LANGUAGES.map((language) => ({ value: language, label: t(`language.${language}`) }))}
          clearable
          placeholder={t("field.languageNone")}
        />
      </Field>
      <div className="sm:col-span-2">
        <Field id={`${idPrefix}-address`} label={t("field.addressLine")}>
          <Input id={`${idPrefix}-address`} value={values.addressLine} onChange={(e) => set({ addressLine: e.target.value })} maxLength={200} />
        </Field>
      </div>
      <Field id={`${idPrefix}-postal`} label={t("field.postalCode")}>
        <Input id={`${idPrefix}-postal`} value={values.postalCode} onChange={(e) => set({ postalCode: e.target.value })} maxLength={20} />
      </Field>
      <Field id={`${idPrefix}-city`} label={t("field.city")}>
        <Input id={`${idPrefix}-city`} value={values.city} onChange={(e) => set({ city: e.target.value })} maxLength={100} />
      </Field>
      <Field id={`${idPrefix}-country`} label={t("field.countryCode")} hint={t("field.countryHint")}>
        <Input id={`${idPrefix}-country`} value={values.countryCode} onChange={(e) => set({ countryCode: e.target.value })} maxLength={2} />
      </Field>
      {kind === "Person" && (
        <Field id={`${idPrefix}-organization`} label={t("field.organization")} hint={t("field.organizationHint")}>
          <PartyPicker
            id={`${idPrefix}-organization`}
            label={t("field.organization")}
            kind="Organization"
            value={values.organizationId}
            onChange={(party) => set({ organizationId: party?.id ?? null })}
          />
        </Field>
      )}
    </div>
  );
}
