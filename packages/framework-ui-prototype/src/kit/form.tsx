// The parts of every form. A form is a page of its own (a route such as /crm/customers/new), not a dialog: on a phone it
// has the whole screen, the Back link and the Save bar stay where the thumb is, and the address can be shared. Written
// phone first. Sizes come from the variables --control-h and --type-row (styles.css), colours from the theme.
import { Button, Input, cn } from "@trislabcompany/framework-ui";
import { ArrowLeft, Check, ChevronRight, CircleAlert } from "lucide-react";
import { forwardRef, useEffect, useId, useRef, useState, type FormEvent, type ReactNode, type SelectHTMLAttributes, type TextareaHTMLAttributes } from "react";
import { Link } from "react-router";
import { useTexts } from "./context.js";

const field =
  "w-full min-h-[var(--control-h)] rounded-md border border-input bg-background px-3 text-base text-foreground placeholder:text-muted-foreground disabled:cursor-not-allowed disabled:opacity-60";

export const NativeSelect = forwardRef<HTMLSelectElement, SelectHTMLAttributes<HTMLSelectElement>>(function NativeSelect({ className, ...props }, ref) {
  return <select ref={ref} className={cn(field, className)} {...props} />;
});

export const Textarea = forwardRef<HTMLTextAreaElement, TextareaHTMLAttributes<HTMLTextAreaElement>>(function Textarea({ className, ...props }, ref) {
  return <textarea ref={ref} className={cn(field, "min-h-28 py-2.5", className)} {...props} />;
});

/** The way back at the top of a page. */
export function BackLink({ to, children }: { to: string; children: ReactNode }) {
  return (
    <Link to={to} className="-ml-1 inline-flex min-h-[var(--control-h)] items-center gap-2 px-1 text-base font-semibold text-muted-foreground hover:text-foreground">
      <ArrowLeft className="size-5 shrink-0" aria-hidden="true" />
      {children}
    </Link>
  );
}

/** One step of a trail; the last one, without `to`, is the page the person is on. */
export type Crumb = { label: string; to?: string };

/** Where the page is, each step above it a link. */
export function Crumbs({ items }: { items: Crumb[] }) {
  const texts = useTexts();
  return (
    <nav aria-label={texts.breadcrumb}>
      <ol className="-ml-1 flex flex-wrap items-center gap-x-1 text-base font-semibold text-muted-foreground">
        {items.map((crumb, index) => (
          <li key={`${index}-${crumb.label}`} className="flex min-w-0 items-center gap-1">
            {index > 0 && <ChevronRight className="size-4 shrink-0" aria-hidden="true" />}
            {crumb.to ? (
              <Link to={crumb.to} className="inline-flex min-h-11 min-w-11 items-center px-1 underline underline-offset-4 [overflow-wrap:anywhere] hover:text-foreground">
                {crumb.label}
              </Link>
            ) : (
              <span aria-current="page" className="px-1 py-2 text-foreground [overflow-wrap:anywhere]">
                {crumb.label}
              </span>
            )}
          </li>
        ))}
      </ol>
    </nav>
  );
}

/** The page of a form: the way back, the title, the fields, and a bar with Cancel and Save at the foot. */
export function FormPage({
  title,
  description,
  backTo,
  backLabel,
  trail,
  submitLabel,
  onSubmit,
  children,
  extra,
}: {
  title: string;
  description?: string;
  backTo: string;
  backLabel: string;
  /** The steps above this page, shown in place of the one "back" link. */
  trail?: Crumb[];
  submitLabel: string;
  /** Returns false when a field is missing: the form stays and shows what is needed. */
  onSubmit: () => boolean | void;
  children: ReactNode;
  /** Buttons beside Save, for example Delete. */
  extra?: ReactNode;
}) {
  const texts = useTexts();
  const form = useRef<HTMLFormElement>(null);
  // A number field hands over its value when it loses focus or on Enter; the submit waits one tick so it sees that value.
  const latest = useRef(onSubmit);
  useEffect(() => {
    latest.current = onSubmit;
  });
  return (
    <form
      ref={form}
      data-form-page
      noValidate
      onSubmit={(event: FormEvent) => {
        event.preventDefault();
        setTimeout(() => {
          if (latest.current() !== false) return;
          // The first field with a mistake may be far above the button: take the person to it, and a screen reader too.
          setTimeout(() => form.current?.querySelector<HTMLElement>("[aria-invalid='true']")?.focus(), 0);
        }, 0);
      }}
      className="w-full max-w-2xl space-y-6 pb-20 lg:pb-0"
    >
      <div className="space-y-1">
        {trail ? <Crumbs items={trail} /> : <BackLink to={backTo}>{backLabel}</BackLink>}
        <h1 className="font-display text-3xl font-bold">{title}</h1>
        {description && <p className="max-w-prose text-base text-muted-foreground">{description}</p>}
      </div>
      <div className="space-y-6">{children}</div>
      {/* In the page Save comes after the fields for the keyboard too; on a phone the bar is fixed at the thumb. */}
      <div className="fixed inset-x-0 bottom-0 z-10 flex gap-3 border-t border-border bg-background px-4 pb-[calc(0.75rem+env(safe-area-inset-bottom))] pt-3 lg:static lg:flex-row-reverse lg:justify-end lg:border-0 lg:p-0">
        <Button asChild variant="outline" className="flex-1 lg:order-last lg:flex-none">
          <Link to={backTo}>{texts.cancel}</Link>
        </Button>
        {extra}
        <Button type="submit" className="flex-[2] lg:order-first lg:flex-none">
          {submitLabel}
        </Button>
      </div>
    </form>
  );
}

/** The fields of one block of a form, under a heading and set apart by a line. */
export function FormSection({ title, children }: { title: string; children: ReactNode }) {
  return (
    <fieldset className="space-y-5 border-t border-border pt-5 first:border-0 first:pt-0">
      <legend className="float-left mb-1 w-full font-display text-xl font-bold">{title}</legend>
      {/* `float` takes the legend out of the border; the first field clears it. */}
      <div className="clear-both space-y-5 pt-3">{children}</div>
    </fieldset>
  );
}

/** The state of a form that checks what is missing only after the person tried to save. */
export function useTried() {
  const [tried, setTried] = useState(false);
  return { tried, attempt: () => setTried(true) };
}

type Common = { label: string; hint?: string; required?: boolean; error?: string | false };

/** What is wrong with a field: a sign and the words, never the colour alone. */
export function FieldError({ id, children }: { id?: string; children: ReactNode }) {
  return (
    <p id={id} className="flex items-start gap-2 text-sm font-semibold text-destructive">
      <CircleAlert className="mt-0.5 size-4 shrink-0" aria-hidden="true" />
      {children}
    </p>
  );
}

/** The label, the help under it (read before the field is filled), the field and its mistake. An optional field says so in words. */
function Wrapped({ label, hint, required, error, children, id }: Common & { children: ReactNode; id: string }) {
  const texts = useTexts();
  return (
    <div className="space-y-1.5">
      <label htmlFor={id} className="block text-base font-semibold">
        {label}
        {!required && <span className="font-normal text-muted-foreground"> ({texts.optional})</span>}
      </label>
      {hint && (
        <p id={`${id}-hint`} className="text-sm text-muted-foreground">
          {hint}
        </p>
      )}
      {children}
      {error && <FieldError id={`${id}-error`}>{error}</FieldError>}
    </div>
  );
}

const describedBy = (id: string, hint?: string, error?: string | false) => [hint && `${id}-hint`, error && `${id}-error`].filter(Boolean).join(" ") || undefined;

export function TextField({
  label,
  hint,
  required,
  error,
  value,
  onChange,
  type = "text",
  inputMode,
  autoFocus,
}: Common & { value: string; onChange: (value: string) => void; type?: string; inputMode?: "numeric" | "decimal" | "tel" | "email"; autoFocus?: boolean }) {
  const id = useId();
  // A date that comes filled in is not a question the person may skip, so it is not called optional.
  const [given] = useState(() => (type === "date" || type === "time") && value !== "");
  return (
    <Wrapped id={id} label={label} hint={hint} required={required || given} error={error}>
      <Input
        id={id}
        type={type}
        inputMode={inputMode}
        value={value}
        autoFocus={autoFocus}
        aria-required={required}
        aria-invalid={Boolean(error)}
        aria-describedby={describedBy(id, hint, error)}
        onChange={(e) => onChange(e.target.value)}
        className={cn("min-h-[var(--control-h)] text-base", type === "date" && "sm:max-w-60")}
      />
    </Wrapped>
  );
}

export function TextAreaField({ label, hint, required, error, value, onChange }: Common & { value: string; onChange: (value: string) => void }) {
  const id = useId();
  return (
    <Wrapped id={id} label={label} hint={hint} required={required} error={error}>
      <Textarea id={id} value={value} aria-required={required} aria-invalid={Boolean(error)} aria-describedby={describedBy(id, hint, error)} onChange={(e) => onChange(e.target.value)} />
    </Wrapped>
  );
}

export function SelectField({
  label,
  hint,
  required,
  error,
  value,
  onChange,
  options,
  placeholder,
}: Common & { value: string; onChange: (value: string) => void; options: { id: string; label: string }[]; placeholder?: string }) {
  const id = useId();
  return (
    // A select without an empty choice always has an answer: to call it optional would be noise.
    <Wrapped id={id} label={label} hint={hint} required={required || (placeholder === undefined && !options.some((o) => o.id === ""))} error={error}>
      <NativeSelect id={id} value={value} aria-required={required} aria-invalid={Boolean(error)} aria-describedby={describedBy(id, hint, error)} onChange={(e) => onChange(e.target.value)}>
        {placeholder !== undefined && <option value="">{placeholder}</option>}
        {options.map((o) => (
          <option key={o.id} value={o.id}>
            {o.label}
          </option>
        ))}
      </NativeSelect>
    </Wrapped>
  );
}

/** One toggle of a group: a tick and the dark fill both say it is chosen. */
export function Chip({ chosen, onClick, children }: { chosen: boolean; onClick: () => void; children: ReactNode }) {
  return (
    <button
      type="button"
      aria-pressed={chosen}
      onClick={onClick}
      className={cn("inline-flex min-h-[var(--control-h)] items-center gap-2 rounded-md border px-4 text-base font-semibold", chosen ? "border-foreground bg-foreground text-background" : "border-input text-foreground hover:bg-accent")}
    >
      {chosen && <Check className="size-5 shrink-0" aria-hidden="true" />}
      {children}
    </button>
  );
}

/** Choose several of a short list: big toggles, not a drop-down. */
export function ChipPicker({
  label,
  hint,
  options,
  value,
  onChange,
  empty,
}: {
  label: string;
  hint?: string;
  options: { id: string; label: string }[];
  value: string[];
  onChange: (value: string[]) => void;
  empty?: string;
}) {
  const id = useId();
  const toggle = (optionId: string) => onChange(value.includes(optionId) ? value.filter((v) => v !== optionId) : [...value, optionId]);
  return (
    <div role="group" aria-labelledby={id} className="space-y-2">
      <p id={id} className="text-base font-semibold">
        {label}
      </p>
      {hint && <p className="text-sm text-muted-foreground">{hint}</p>}
      {options.length === 0 && empty ? (
        <p className="text-base text-muted-foreground">{empty}</p>
      ) : (
        <div className="flex flex-wrap gap-2">
          {options.map((o) => (
            <Chip key={o.id} chosen={value.includes(o.id)} onClick={() => toggle(o.id)}>
              {o.label}
            </Chip>
          ))}
        </div>
      )}
    </div>
  );
}

/** A small figure with its name, as a block of an overview. */
export function Fact({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="min-w-0">
      <dt className="text-sm text-muted-foreground">{label}</dt>
      <dd className="text-base font-semibold [overflow-wrap:anywhere]">{children}</dd>
    </div>
  );
}
