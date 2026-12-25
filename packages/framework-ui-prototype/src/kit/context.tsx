// What the form and list kits ask the product: their few texts in any language, whether the signed-in person may open
// a page, and how many rows a list shows. Without a <PrototypeKit> the kits work with the defaults.
import { createContext, useContext, useSyncExternalStore, type ReactNode } from "react";
import { useTranslation } from "react-i18next";

export interface PrototypeTexts {
  cancel: string;
  optional: string;
  breadcrumb: string;
  pagination: string;
  previousPage: string;
  nextPage: string;
  back: string;
  forward: string;
  range: (from: number, to: number, total: number) => string;
}

/** The texts that ship with the kits. A product adds any other language through `<PrototypeKit texts>`. */
export const PROTOTYPE_TEXTS: Record<string, PrototypeTexts> = {
  "en-US": {
    cancel: "Cancel",
    optional: "optional",
    breadcrumb: "Breadcrumb",
    pagination: "Pages",
    previousPage: "Previous page",
    nextPage: "Next page",
    back: "Back",
    forward: "Next",
    range: (from, to, total) => `${from} to ${to} of ${total}`,
  },
  "sl-SI": {
    cancel: "Prekliči",
    optional: "neobvezno",
    breadcrumb: "Pot do strani",
    pagination: "Strani",
    previousPage: "Prejšnja stran",
    nextPage: "Naslednja stran",
    back: "Nazaj",
    forward: "Naprej",
    range: (from, to, total) => `${from} do ${to} od ${total}`,
  },
};

export type PageSizes = { desktop: number; phone: number };

export interface PrototypeKitProps {
  /** Texts by language tag, added to and over the built-in ones. */
  texts?: Record<string, Partial<PrototypeTexts>>;
  /** True when the signed-in person may open the page: a row or link to a closed page is drawn as plain text. */
  canOpen?: (path: string) => boolean;
  /** Rows per page on a wide and a narrow screen. Default 10 and 5. */
  pageSizes?: PageSizes;
  children: ReactNode;
}

type Settings = Required<Omit<PrototypeKitProps, "children">>;

const DEFAULTS: Settings = { texts: {}, canOpen: () => true, pageSizes: { desktop: 10, phone: 5 } };
const Context = createContext<Settings>(DEFAULTS);

export function PrototypeKit({ children, ...props }: PrototypeKitProps) {
  return <Context.Provider value={{ ...DEFAULTS, ...props }}>{children}</Context.Provider>;
}

export const useCanOpen = () => useContext(Context).canOpen;

export function useTexts(): PrototypeTexts {
  const { texts } = useContext(Context);
  const { i18n } = useTranslation();
  const language = i18n?.resolvedLanguage ?? i18n?.language ?? "en-US";
  return { ...PROTOTYPE_TEXTS["en-US"]!, ...PROTOTYPE_TEXTS[language], ...texts[language] };
}

const PHONE = "(max-width: 639px)";
const subscribePhone = (listener: () => void) => {
  const query = window.matchMedia?.(PHONE);
  query?.addEventListener("change", listener);
  return () => query?.removeEventListener("change", listener);
};
const isPhone = () => window.matchMedia?.(PHONE).matches ?? false;

/** The rows per page on this screen. */
export function usePageSize(): number {
  const { pageSizes } = useContext(Context);
  return useSyncExternalStore(subscribePhone, isPhone, () => false) ? pageSizes.phone : pageSizes.desktop;
}
