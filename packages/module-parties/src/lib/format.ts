import { ApiError } from "@trislabcompany/framework-ui";
import { useTranslation } from "react-i18next";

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

/** `Dec 02, 2026`, or a dash without a date, in the language on screen. */
export function useFormatDate(): (iso: string | null | undefined) => string {
  const { i18n } = useTranslation();
  const language = i18n.resolvedLanguage ?? i18n.language ?? "en-US";
  return (iso) => (iso ? new Intl.DateTimeFormat(language, { month: "short", day: "2-digit", year: "numeric" }).format(new Date(iso)) : "—");
}
