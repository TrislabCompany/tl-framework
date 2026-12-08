import { useQuery } from "@tanstack/react-query";
import { Input, cn } from "@trislabcompany/framework-ui";
import { useEffect, useId, useState } from "react";
import { useTranslation } from "react-i18next";
import { getParty, searchParties } from "../api/parties";
import type { PartyDto, PartyKind } from "../api/types";

export interface PartyPickerProps {
  /** The chosen party's id (its `PartyId`), or null for none. */
  value: string | null;
  onChange: (party: PartyDto | null) => void;
  /** Only parties of this kind: legal persons for an "employer" field, for example. */
  kind?: PartyKind;
  /** The accessible name of the field. */
  label: string;
  placeholder?: string;
  disabled?: boolean;
  id?: string;
  className?: string;
}

/**
 * Chooses one party by searching the register (name, e-mail or legal person). A module's own form uses it
 * and keeps only the `PartyId`; it needs the `Permissions.Parties.Parties.View` permission and must sit inside
 * `PartiesProvider`, with the `parties` namespace loaded.
 */
export function PartyPicker({ value, onChange, kind, label, placeholder, disabled, id, className }: PartyPickerProps) {
  const { t } = useTranslation("parties");
  const generated = useId();
  const inputId = id ?? generated;
  const listId = `${inputId}-list`;
  const [text, setText] = useState("");
  const [debounced, setDebounced] = useState("");
  const [open, setOpen] = useState(false);

  useEffect(() => {
    const handle = setTimeout(() => setDebounced(text.trim()), 250);
    return () => clearTimeout(handle);
  }, [text]);

  const chosen = useQuery({
    queryKey: ["parties", "party", value],
    queryFn: () => getParty(value as string),
    enabled: value !== null,
  });
  const results = useQuery({
    queryKey: ["parties", "picker", { search: debounced, kind }],
    queryFn: () => searchParties({ search: debounced, kind, pageSize: 8 }),
    enabled: open && debounced.length > 0,
  });

  const shown = open ? text : (value !== null ? (chosen.data?.name ?? "") : "");
  const items = results.data?.items ?? [];

  return (
    <div className={cn("relative", className)}>
      <Input
        id={inputId}
        role="combobox"
        aria-label={label}
        aria-expanded={open && debounced.length > 0}
        aria-controls={listId}
        aria-autocomplete="list"
        autoComplete="off"
        disabled={disabled}
        placeholder={placeholder ?? t("picker.placeholder")}
        value={shown}
        onFocus={() => setOpen(true)}
        onBlur={() => setTimeout(() => setOpen(false), 150)}
        onChange={(e) => {
          setText(e.target.value);
          setOpen(true);
        }}
      />
      {open && debounced.length > 0 && (
        <ul
          id={listId}
          role="listbox"
          aria-label={label}
          className="absolute z-20 mt-1 max-h-64 w-full overflow-auto rounded-lg border border-[var(--color-border)] bg-[var(--color-card)] p-1 shadow-lg"
        >
          {results.isLoading && <li className="px-3 py-2 text-[13px] text-[var(--color-muted-foreground)]">{t("picker.searching")}</li>}
          {!results.isLoading && items.length === 0 && (
            <li className="px-3 py-2 text-[13px] text-[var(--color-muted-foreground)]">{t("picker.none")}</li>
          )}
          {items.map((party) => (
            <li key={party.id} role="option" aria-selected={party.id === value}>
              <button
                type="button"
                className="flex w-full flex-col rounded-md px-3 py-2 text-left hover:bg-[var(--color-muted)]"
                onMouseDown={(e) => e.preventDefault()}
                onClick={() => {
                  onChange(party);
                  setText("");
                  setDebounced("");
                  setOpen(false);
                }}
              >
                <span className="text-[14px] font-medium text-[var(--color-foreground)]">{party.name}</span>
                <span className="text-[12px] text-[var(--color-muted-foreground)]">
                  {[party.email, party.organizationName].filter(Boolean).join(" · ") || t(`kind.${party.kind}`)}
                </span>
              </button>
            </li>
          ))}
        </ul>
      )}
      {value !== null && !open && (
        <button
          type="button"
          className="mt-1 text-[12px] text-[var(--color-primary-text)] underline"
          disabled={disabled}
          onClick={() => onChange(null)}
        >
          {t("picker.clear")}
        </button>
      )}
    </div>
  );
}
