/**
 * A base URL or path without the slashes at its end, so a path can be joined to it: "/parties/" is "/parties".
 * A loop, not `/\/+$/`: that expression takes quadratic time on many slashes that are not at the end.
 */
export function trimTrailingSlashes(value: string): string {
  let end = value.length;
  while (end > 0 && value[end - 1] === "/") end--;
  return value.slice(0, end);
}
