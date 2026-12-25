// The small parts every mocked route is made of: the answer shapes and the type of a route.

export type Handler = (request: { url: URL; body: unknown; headers: Headers }) => Response | Promise<Response>;
export type Route = { method: string; pattern: RegExp; handle: Handler };

export const json = (body: unknown, init: ResponseInit = {}) => {
  const headers = new Headers(init.headers);
  if (!headers.has("Content-Type")) headers.set("Content-Type", "application/json");
  return new Response(JSON.stringify(body), { status: 200, ...init, headers });
};

export const noContent = () => new Response(null, { status: 204 });

export const problem = (status: number, detail: string) =>
  new Response(JSON.stringify({ type: `https://httpstatuses.io/${status}`, title: "Not in the prototype", status, detail }), {
    status,
    headers: { "Content-Type": "application/problem+json" },
  });

export interface Page<T> {
  items: T[];
  pageNumber: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
  hasNext: boolean;
  hasPrevious: boolean;
}

/** A page of a list, in the shape of the API's paged answers (`PageNumber` and `PageSize` of the address). */
export function paged<T>(items: T[], url: URL): Page<T> {
  const count = (name: string, fallback: number) => {
    const value = Number(url.searchParams.get(name) ?? fallback);
    return Number.isFinite(value) ? Math.max(1, Math.floor(value)) : fallback;
  };
  const pageSize = count("PageSize", 20);
  const pageNumber = count("PageNumber", 1);
  const totalPages = Math.max(1, Math.ceil(items.length / pageSize));
  return {
    items: items.slice((pageNumber - 1) * pageSize, pageNumber * pageSize),
    pageNumber,
    pageSize,
    totalCount: items.length,
    totalPages,
    hasNext: pageNumber < totalPages,
    hasPrevious: pageNumber > 1,
  };
}

/** The part of a path by its position from the end (`/users/abc/roles` is 1 for "abc"). */
export const idAt = (url: URL, fromEnd: number) => {
  const part = url.pathname.split("/").at(-1 - fromEnd) ?? "";
  try {
    return decodeURIComponent(part);
  } catch {
    return part;
  }
};
