import { Button } from "@trislabcompany/framework-ui";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import type { PartyDto } from "../api/types";
import { usePartiesPath } from "../PartiesProvider";

/**
 * The warning before a save: other parties already have this e-mail or tax number. The user opens the existing
 * one, or saves anyway.
 */
export function DuplicateWarning({
  duplicates,
  onSaveAnyway,
  busy,
}: {
  duplicates: readonly PartyDto[];
  onSaveAnyway: () => void;
  busy: boolean;
}) {
  const { t } = useTranslation("parties");
  const partiesPath = usePartiesPath();
  return (
    <div role="alert" className="space-y-2 rounded-lg border border-[var(--color-border)] bg-[var(--color-muted)] px-4 py-3">
      <p className="text-[13px] font-semibold text-[var(--color-foreground)]">{t("duplicates.title")}</p>
      <p className="text-[12.5px] text-[var(--color-muted-foreground)]">{t("duplicates.body")}</p>
      <ul className="space-y-1">
        {duplicates.map((party) => (
          <li key={party.id} className="text-[13px]">
            <Link to={partiesPath(party.id)} className="font-medium text-[var(--color-primary-text)] underline">
              {party.name}
            </Link>
            {party.email ? <span className="text-[var(--color-muted-foreground)]"> · {party.email}</span> : null}
          </li>
        ))}
      </ul>
      <Button type="button" variant="outline" size="sm" disabled={busy} onClick={onSaveAnyway}>
        {t("duplicates.saveAnyway")}
      </Button>
    </div>
  );
}
