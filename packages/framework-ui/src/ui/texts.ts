import { useTranslation } from "react-i18next";

/** The texts of the UI kit (lists, fields, the error band). Both languages ship with it. */
export interface KitTexts {
  search: string;
  clear: string;
  clearSearch: string;
  clearFilter: string;
  noMatches: string;
  loading: string;
  pageOf: (page: number, total: string) => string;
  prevPage: string;
  nextPage: string;
  required: string;
  failure: string;
  close: string;
  /** A filter with no value chosen. */
  all: string;
  /** A select's placeholder. */
  choose: (label: string) => string;
}

export const KIT_TEXTS: Record<"en-US" | "sl-SI", KitTexts> = {
  "en-US": {
    search: "Search",
    clear: "Clear",
    clearSearch: "Clear search",
    clearFilter: "Clear filter",
    noMatches: "No matches.",
    loading: "Loading…",
    pageOf: (page, total) => `Page ${page} of ${total}`,
    prevPage: "Previous page",
    nextPage: "Next page",
    required: "required",
    failure: "Failure",
    close: "Close",
    all: "All",
    choose: (label) => `Select ${label.toLowerCase()}…`,
  },
  "sl-SI": {
    search: "Iskanje",
    clear: "Počisti",
    clearSearch: "Počisti iskanje",
    clearFilter: "Počisti filter",
    noMatches: "Ni zadetkov.",
    loading: "Nalaganje …",
    pageOf: (page, total) => `Stran ${page} od ${total}`,
    prevPage: "Prejšnja stran",
    nextPage: "Naslednja stran",
    required: "obvezno",
    failure: "Napaka",
    close: "Zapri",
    all: "Vse",
    choose: (label) => `${label}: izberite …`,
  },
};

/** The kit's texts in the language on screen, and that language for formatting numbers. */
export function useKitTexts(): { texts: KitTexts; language: string } {
  const { i18n } = useTranslation();
  const language = i18n.resolvedLanguage ?? i18n.language ?? "en-US";
  return { texts: language === "sl-SI" ? KIT_TEXTS["sl-SI"] : KIT_TEXTS["en-US"], language };
}
