// The list of every screen is made of these parts, so lists look and behave alike. A page decides what a row says,
// never how it looks. Sizes come from --control-h, --list-row-py and --type-row (styles.css), colours from the theme.
import { Button, Input, cn } from "@trislabcompany/framework-ui";
import { ChevronLeft, ChevronRight, Search, TriangleAlert } from "lucide-react";
import { Children, useId, useState, type ReactNode } from "react";
import { Link } from "react-router";
import { useCanOpen, usePageSize, useTexts } from "./context.js";
import { NativeSelect } from "./form.js";

export type Option = { id: string; label: string };

/** Cuts `items` into pages. The page goes back to the first when the list changes under it (`resetKey`). */
export function usePaged<T>(items: readonly T[], resetKey: string | number = items.length) {
  const size = usePageSize();
  const token = `${resetKey}|${size}`;
  const [at, setAt] = useState({ token, page: 0 });
  // Forget the old page as soon as the list changes, so that it does not come back when the list does.
  if (at.token !== token) setAt({ token, page: 0 });
  const pages = Math.max(1, Math.ceil(items.length / size));
  const page = at.token === token ? Math.min(at.page, pages - 1) : 0;
  const from = page * size;
  return {
    rows: items.slice(from, from + size),
    size,
    pager: {
      page,
      pages,
      total: items.length,
      from: items.length === 0 ? 0 : from + 1,
      to: Math.min(items.length, from + size),
      onPage: (next: number) => setAt({ token, page: next }),
    },
  };
}

/** The strip under a page of rows: which rows are shown and the two buttons. Nothing when one page holds all. */
export function Pager({ page, pages, total, from, to, onPage }: ReturnType<typeof usePaged>["pager"]) {
  const texts = useTexts();
  if (pages <= 1) return null;
  return (
    <nav aria-label={texts.pagination} className="flex items-center justify-between gap-3 pt-3">
      <p className="text-base text-muted-foreground tabular-nums" aria-live="polite">
        {texts.range(from, to, total)}
      </p>
      <div className="flex items-center gap-2">
        <Button variant="outline" aria-label={texts.previousPage} disabled={page === 0} onClick={() => onPage(page - 1)}>
          <ChevronLeft aria-hidden="true" />
          <span className="hidden sm:inline">{texts.back}</span>
        </Button>
        <Button variant="outline" aria-label={texts.nextPage} disabled={page >= pages - 1} onClick={() => onPage(page + 1)}>
          <span className="hidden sm:inline">{texts.forward}</span>
          <ChevronRight aria-hidden="true" />
        </Button>
      </div>
    </nav>
  );
}

/** One choice of a few: the filter of a list. On a phone more than three choices are a select. */
export function ChoiceBar({ value, onChange, label, options }: { value: string; onChange: (value: string) => void; label: string; options: Option[] }) {
  const id = useId();
  const asSelect = options.length > 3;
  return (
    <>
      {asSelect && (
        <div className="sm:hidden">
          <label htmlFor={id} className="sr-only">
            {label}
          </label>
          <NativeSelect id={id} value={value} onChange={(event) => onChange(event.target.value)}>
            {options.map((option) => (
              <option key={option.id} value={option.id}>
                {option.label}
              </option>
            ))}
          </NativeSelect>
        </div>
      )}
      <div role="group" aria-label={label} className={cn("flex-wrap gap-1", asSelect ? "hidden sm:flex" : "flex")}>
        {options.map((option) => (
          <button
            key={option.id}
            type="button"
            aria-pressed={value === option.id}
            onClick={() => onChange(option.id)}
            className={cn("min-h-[var(--control-h)] rounded-md px-4 text-base font-semibold", value === option.id ? "bg-foreground text-background" : "text-muted-foreground hover:bg-accent hover:text-foreground")}
          >
            {option.label}
          </button>
        ))}
      </div>
    </>
  );
}

/** The search box and the filter above a list, with room for the page's own controls (sort, import, export). */
export function ListToolbar({
  search,
  filter,
  children,
}: {
  search: { value: string; onChange: (value: string) => void; label: string; placeholder: string };
  filter?: { value: string; onChange: (value: string) => void; label: string; options: Option[] };
  children?: ReactNode;
}) {
  return (
    <div className="space-y-3">
      <div className="flex flex-wrap items-center gap-3">
        <div className="relative min-w-[min(15rem,100%)] max-w-xl flex-1">
          <Search className="pointer-events-none absolute left-3.5 top-1/2 size-5 -translate-y-1/2 text-muted-foreground" aria-hidden="true" />
          <Input
            type="search"
            enterKeyHint="search"
            value={search.value}
            onChange={(event) => search.onChange(event.target.value)}
            aria-label={search.label}
            placeholder={search.placeholder}
            className="min-h-[var(--control-h)] pl-11 text-base"
          />
        </div>
        {children}
      </div>
      {filter && <ChoiceBar {...filter} />}
    </div>
  );
}

/** The list itself: rows between hairlines, a page of them at a time. `all` shows every row. */
export function DataList({ children, all }: { children: ReactNode; all?: boolean }) {
  const rows = Children.toArray(children);
  const { rows: page, pager } = usePaged(rows);
  return (
    <div>
      <ul className="divide-y divide-border border-y border-border">{all ? rows : page}</ul>
      {!all && <Pager {...pager} />}
    </div>
  );
}

/**
 * One row. `to` makes the whole row a link; without it the row is plain and its `actions` sit at the end. `body` is the
 * free part under the title, `aside` the figure at the end. `marked` puts a warning sign before the title, `mark` a
 * sign of the product's own; the row's words always say why.
 */
export function DataRow({
  to,
  title,
  badge,
  meta,
  aside,
  actions,
  body,
  marked,
  mark,
}: {
  to?: string;
  title: ReactNode;
  badge?: ReactNode;
  meta?: ReactNode;
  aside?: ReactNode;
  actions?: ReactNode;
  body?: ReactNode;
  marked?: boolean;
  mark?: ReactNode;
}) {
  // A row that leads to a page the person may not open is a plain row: no link, no chevron.
  const canOpen = useCanOpen();
  const linked = to !== undefined && canOpen(to);
  const sign = mark ?? (marked ? <TriangleAlert className="mt-0.5 size-5 shrink-0 text-warning-text" aria-hidden="true" /> : null);
  const content = (
    <div className="flex min-w-0 flex-1 flex-col gap-x-6 gap-y-1.5 [overflow-wrap:anywhere] sm:flex-row sm:items-center">
      <div className="min-w-0 flex-1 space-y-1">
        <div className="flex flex-wrap items-center gap-x-4 gap-y-1">
          <span className="flex min-w-0 items-start gap-2 text-[length:var(--type-row)] font-bold leading-snug">
            {sign}
            <span className="min-w-0">{title}</span>
          </span>
          {badge}
        </div>
        {meta && <p className="text-sm text-muted-foreground">{meta}</p>}
        {body}
      </div>
      {aside && <div className="shrink-0 text-base font-semibold tabular-nums sm:text-right">{aside}</div>}
    </div>
  );
  const rowClass = "flex items-center gap-3 py-[var(--list-row-py)]";

  return (
    <li>
      {linked ? (
        <Link to={to} className={cn(rowClass, "group focus-visible:-outline-offset-2")}>
          {content}
          <ChevronRight className="size-5 shrink-0 text-muted-foreground group-hover:text-foreground" aria-hidden="true" />
        </Link>
      ) : (
        <div className={rowClass}>
          {content}
          {actions && <div className="flex max-w-[50%] shrink-0 flex-wrap justify-end [&>button]:shrink [&>button]:whitespace-normal">{actions}</div>}
        </div>
      )}
    </li>
  );
}

/** The empty list and the list with nothing left after a search: what happened, and the one thing to do. */
export function EmptyState({ title, hint, action }: { title: string; hint: string; action?: ReactNode }) {
  return (
    <div className="border-y border-border py-10">
      <h2 className="font-display text-xl font-bold">{title}</h2>
      <p className="mt-1 max-w-prose text-base text-muted-foreground">{hint}</p>
      {action && <div className="mt-5">{action}</div>}
    </div>
  );
}

/** An icon button at the end of a row (edit, delete): the same size on every list. */
export function RowAction({ label, onClick, children }: { label: string; onClick: () => void; children: ReactNode }) {
  return (
    <Button variant="ghost" size="icon" aria-label={label} title={label} onClick={onClick}>
      {children}
    </Button>
  );
}
