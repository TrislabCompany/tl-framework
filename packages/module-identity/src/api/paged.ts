import { apiFetch } from "./http";

// The paged list every list endpoint answers with. A module owns its own api file; this type is shared.
export type PagedResponse<T> = {
  items: T[];
  pageNumber: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
  hasNext: boolean;
  hasPrevious: boolean;
};

/** The largest page the API serves (PaginationExtensions.MaxPageSize). */
export const MAX_PAGE_SIZE = 100;

/** At most this many pages are read by `fetchAllPages`, so a runaway list cannot loop for ever. */
const MAX_PAGES = 20;

/**
 * Every item of a paged list endpoint, read page by page at the largest page size. `path` is under /api/v1 and may
 * carry its own query (`/identity/groups?Search=x`); `PageNumber` and `PageSize` are added to it.
 */
export async function fetchAllPages<T>(path: string): Promise<T[]> {
  const items: T[] = [];
  const joiner = path.includes("?") ? "&" : "?";
  for (let pageNumber = 1; pageNumber <= MAX_PAGES; pageNumber++) {
    const page = await apiFetch<PagedResponse<T>>(
      `${path}${joiner}PageNumber=${pageNumber}&PageSize=${MAX_PAGE_SIZE}`,
    );
    items.push(...page.items);
    if (!page.hasNext) return items;
  }
  console.warn(`fetchAllPages: stopped at the ${MAX_PAGES}-page cap for ${path.split("?")[0]}; the list is longer.`);
  return items;
}

/** A paged answer holding `items` on one page, for tests and previews. */
export function pagedOf<T>(items: T[]): PagedResponse<T> {
  return {
    items,
    pageNumber: 1,
    pageSize: MAX_PAGE_SIZE,
    totalCount: items.length,
    totalPages: 1,
    hasNext: false,
    hasPrevious: false,
  };
}
