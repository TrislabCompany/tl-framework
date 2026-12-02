import { ApiError } from "@trislabcompany/framework-ui";
import { useTranslation } from "react-i18next";

// Dates and numbers in the language on screen. Formatters are kept per language: building an
// Intl formatter costs far more than using one, and a list formats a date on every row.
const dateByLanguage = new Map<string, Intl.DateTimeFormat>();
const timeByLanguage = new Map<string, Intl.DateTimeFormat>();

function dateFormat(language: string): Intl.DateTimeFormat {
  let format = dateByLanguage.get(language);
  if (!format) {
    format = new Intl.DateTimeFormat(language, { month: "short", day: "2-digit", year: "numeric" });
    dateByLanguage.set(language, format);
  }
  return format;
}

function timeFormat(language: string): Intl.DateTimeFormat {
  let format = timeByLanguage.get(language);
  if (!format) {
    format = new Intl.DateTimeFormat(language, { hour: "numeric", minute: "2-digit" });
    timeByLanguage.set(language, format);
  }
  return format;
}

/** `Dec 02, 2026`, or a dash without a date. */
export function formatDate(iso: string | null | undefined, language: string): string {
  if (!iso) return "—";
  return dateFormat(language).format(new Date(iso));
}

/** `DEC 02 2026`: the upper-case date of the mono columns. */
export function formatDateMono(iso: string | null | undefined, language: string): string {
  if (!iso) return "—";
  return dateFormat(language).format(new Date(iso)).toUpperCase().replace(",", "");
}

/** `DEC 02 2026 · 12:31`. */
export function formatDateTimeMono(iso: string | null | undefined, language: string): string {
  if (!iso) return "—";
  return `${formatDateMono(iso, language)} · ${timeFormat(language).format(new Date(iso))}`;
}

export function formatNumber(value: number, language: string): string {
  return new Intl.NumberFormat(language).format(value);
}

const STEPS: [Intl.RelativeTimeFormatUnit, number][] = [
  ["second", 60],
  ["minute", 60],
  ["hour", 24],
  ["day", 30],
  ["month", 12],
  ["year", Number.POSITIVE_INFINITY],
];

/** `5 minutes ago`, in the language; empty for no date or one in the future. */
export function formatRelative(iso: string | null | undefined, language: string, now = Date.now()): string {
  if (!iso) return "";
  const diff = Math.floor((now - new Date(iso).getTime()) / 1000);
  if (Number.isNaN(diff) || diff < 0) return "";
  const format = new Intl.RelativeTimeFormat(language, { numeric: "auto" });
  let value = diff;
  for (const [unit, size] of STEPS) {
    if (value < size) return format.format(-value, unit);
    value = Math.floor(value / size);
  }
  return "";
}

/** The formatters bound to the language on screen. */
export function useFormat() {
  const { i18n } = useTranslation();
  const language = i18n.resolvedLanguage ?? i18n.language ?? "en-US";
  return {
    language,
    formatDate: (iso: string | null | undefined) => formatDate(iso, language),
    formatDateMono: (iso: string | null | undefined) => formatDateMono(iso, language),
    formatDateTimeMono: (iso: string | null | undefined) => formatDateTimeMono(iso, language),
    formatNumber: (value: number) => formatNumber(value, language),
    formatRelative: (iso: string | null | undefined) => formatRelative(iso, language),
  };
}

/**
 * What to show for a failed call: the validation messages when there are any, otherwise the
 * problem's detail or title, in the language the API answered in.
 */
export function describe(error: unknown): string {
  if (error instanceof ApiError) {
    const messages = [...(error.details.errors ?? []), ...Object.values(error.details.fieldErrors ?? {}).flat()];
    if (messages.length > 0) return messages.join(" ");
    return error.display;
  }
  if (error instanceof Error) return error.message;
  return String(error);
}

/** The shortest password the invitation and password forms accept (the server checks its own rule too). */
export const MIN_PASSWORD_LENGTH = 8;

/** Whether a new password and its confirmation match and are long enough to submit. */
export function isNewPasswordReady(password: string, confirm: string): boolean {
  return password.length >= MIN_PASSWORD_LENGTH && password === confirm;
}
