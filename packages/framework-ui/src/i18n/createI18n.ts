import i18next, { type i18n as I18n } from "i18next";
import LanguageDetector from "i18next-browser-languagedetector";
import { initReactI18next } from "react-i18next";
import {
  DEFAULT_LANGUAGE,
  SUPPORTED_LANGUAGES,
  type Language,
  fallbackChain,
  missingKeyFallback,
  toCanonical,
} from "./languages";

export type Catalog = { [key: string]: string | Catalog };

export type CatalogModule = { default: Catalog };
export type CatalogLoader = () => Promise<CatalogModule>;
/** Every supported language but en-US, which ships with the app. */
type TranslatedLanguage = Exclude<Language, "en-US">;

/**
 * Where the product's translation overrides come from: the framework's Translations module,
 * `GET {url}?lng=sl-SI&ns=common`. The browser keeps each response and revalidates it with its ETag
 * (`cache: "no-cache"`), so an unchanged set costs a 304 and no body.
 */
export interface TranslationOverridesOptions {
  /** The endpoint, such as `/api/v1/translations/overrides`. */
  url: string;
  /**
   * The namespace the server knows a front-end namespace by. Two apps of one product that share a
   * namespace name (`common`) prefix it here, such as `(ns) => \`dashboard.${ns}\``. Default: the same name.
   */
  namespace?: (namespace: string) => string;
  /** The fetch to use; the global one by default. */
  fetch?: typeof fetch;
  /** How long the first screen waits for the overrides before it shows the catalog's own texts. Default 3000 ms. */
  timeoutMs?: number;
}

export interface FrameworkI18nOptions<Lazy extends string> {
  /**
   * The app's key for the choice it keeps in localStorage, such as `my-product.web`. Two apps on
   * one origin need different keys, or one would switch the other's language.
   */
  storageKey: string;
  /** en-US catalogs the app shell needs on its first paint, by namespace. */
  eager: Record<string, Catalog>;
  /** en-US catalogs only some routes need, loaded with them through `loadNamespaces`. */
  lazy?: Record<Lazy, CatalogLoader>;
  /**
   * Every other language, one lazy loader per namespace, so a route loads only its own texts. A Vite
   * app writes it with `namespacesFromGlob(import.meta.glob("./sl-SI/*.json"))`; each file becomes a
   * small chunk with a content hash in its name, which the web server lets the browser cache for a year.
   */
  languages?: Partial<Record<TranslatedLanguage, Partial<Record<string, CatalogLoader>>>>;
  /** The product's translation overrides, applied over each namespace once it has loaded. */
  overrides?: TranslationOverridesOptions;
  /** The namespace `t()` uses without a prefix. Default `common`. */
  defaultNamespace?: string;
  /** Called for a missing key in development, e.g. to warn. */
  onMissingKey?: (key: string) => void;
}

export interface FrameworkI18n<Lazy extends string> {
  i18n: I18n;
  /** Starts i18next. Call once, after the runtime config is read, with the deployment's default language. */
  init: (deploymentDefault?: string) => Promise<void>;
  /**
   * Switches the language after the texts of every namespace in use have loaded in it, so the UI never
   * re-renders in a language whose text isn't there. Resolves false when a later switch landed first;
   * rejects when a catalog fails to load, and then the language doesn't change.
   */
  changeLanguage: (language: string) => Promise<boolean>;
  /**
   * Loads route namespaces in en-US and in the language on screen, in parallel with the route's chunk.
   * Rejects only when en-US fails: a translation that fails to load shows the route in English.
   */
  loadNamespaces: (namespaces: readonly Lazy[]) => Promise<void>;
  namespaces: string[];
}

/**
 * Turns the modules of `import.meta.glob("./sl-SI/*.json")` into loaders by namespace: the file
 * `./sl-SI/settings.json` becomes `settings`.
 */
export function namespacesFromGlob(modules: Record<string, () => Promise<unknown>>): Record<string, CatalogLoader> {
  const loaders: Record<string, CatalogLoader> = {};
  for (const [path, load] of Object.entries(modules)) {
    const file = path.split("/").pop() ?? path;
    loaders[file.replace(/\.json$/, "")] = load as CatalogLoader;
  }
  return loaders;
}

/**
 * One i18next instance set up the way every framework app runs it: en-US as the terminal fallback,
 * every namespace of every other language loaded only when it is used, the product's overrides
 * applied over each, the choice kept per app in localStorage, `?culture=` honoured, variants mapped
 * onto the supported tags, and the document's `lang` kept in step with the language on screen.
 */
export function createFrameworkI18n<Lazy extends string = never>(
  options: FrameworkI18nOptions<Lazy>,
): FrameworkI18n<Lazy> {
  const instance = i18next.createInstance();
  const lazy = (options.lazy ?? {}) as Record<string, CatalogLoader>;
  const namespaces = [...Object.keys(options.eager), ...Object.keys(lazy)];
  // The namespaces on screen so far: a language switch loads these in the new language.
  const inUse = new Set<string>(Object.keys(options.eager));
  const pending = new Map<string, Promise<void>>();
  let latestSwitch = 0;
  // The language a switch in flight is loading, so a route opened meanwhile loads its texts in it too.
  let switchingTo: string | undefined;

  async function applyOverrides(language: string, namespace: string) {
    const overrides = options.overrides;
    if (!overrides) return;
    const name = overrides.namespace?.(namespace) ?? namespace;
    const url = `${overrides.url}?lng=${encodeURIComponent(language)}&ns=${encodeURIComponent(name)}`;
    try {
      const response = await (overrides.fetch ?? fetch)(url, {
        cache: "no-cache",
        credentials: "omit",
        headers: { Accept: "application/json" },
        signal: AbortSignal.timeout(overrides.timeoutMs ?? 3000),
      });
      if (!response.ok) return;
      const entries = (await response.json()) as Record<string, string> | null;
      // addResources sets each key by its path, so `nested.save` replaces the nested text.
      if (entries && Object.keys(entries).length > 0) instance.addResources(language, namespace, entries);
    } catch {
      // Overrides are optional: without them the catalog's own texts show.
    }
  }

  /** Loads one namespace in one language, then its overrides; once per pair, again after a failure. */
  function load(language: string, namespace: string): Promise<void> {
    const key = `${language}|${namespace}`;
    let promise = pending.get(key);
    if (promise) return promise;

    const loader =
      language === DEFAULT_LANGUAGE
        ? lazy[namespace]
        : options.languages?.[language as TranslatedLanguage]?.[namespace];
    promise = (async () => {
      if (loader) {
        const { default: catalog } = await loader();
        instance.addResourceBundle(language, namespace, catalog, true, true);
      }
      await applyOverrides(language, namespace);
    })();
    promise.catch(() => pending.delete(key));
    pending.set(key, promise);
    return promise;
  }

  /** The namespaces in en-US, the terminal fallback, and in the language (when it is another). */
  function loadIn(language: string, requested: Iterable<string>): Promise<void> {
    const languages = language === DEFAULT_LANGUAGE ? [DEFAULT_LANGUAGE] : [DEFAULT_LANGUAGE, language];
    const loads: Promise<void>[] = [];
    for (const namespace of requested) {
      for (const lng of languages) loads.push(load(lng, namespace));
    }
    return Promise.all(loads).then(() => undefined);
  }

  async function changeLanguage(language: string): Promise<boolean> {
    const thisSwitch = ++latestSwitch;
    switchingTo = language;
    try {
      await loadIn(language, inUse);
    } catch (error) {
      if (thisSwitch !== latestSwitch) return false;
      switchingTo = undefined;
      throw error;
    }
    if (thisSwitch !== latestSwitch) return false;
    switchingTo = undefined;
    await instance.changeLanguage(language);
    return true;
  }

  function loadNamespaces(requested: readonly Lazy[]): Promise<void> {
    for (const namespace of requested) inUse.add(namespace);
    // en-US is the terminal fallback: without it the route has no text, so its failure is the route's.
    const loads = [loadIn(DEFAULT_LANGUAGE, requested)];
    // The language on screen is the resolved one. `language` is the detected or requested one, which a
    // failed start leaves on sl-SI while the screen shows English.
    const translated = new Set([instance.resolvedLanguage, switchingTo]);
    translated.delete(DEFAULT_LANGUAGE);
    translated.delete(undefined);
    for (const language of translated) {
      // A translation that fails to load leaves the route's texts in English through the fallback
      // chain, never the route broken; the next route or switch tries it again.
      loads.push(loadIn(language as string, requested).catch(() => undefined));
    }
    return Promise.all(loads).then(() => undefined);
  }

  if (typeof document !== "undefined") {
    instance.on("languageChanged", (language) => {
      document.documentElement.lang = instance.resolvedLanguage ?? language;
    });
  }

  async function init(deploymentDefault: string = DEFAULT_LANGUAGE) {
    await instance
      .use(LanguageDetector)
      .use(initReactI18next)
      .init({
        resources: { [DEFAULT_LANGUAGE]: options.eager },
        fallbackLng: fallbackChain(deploymentDefault),
        supportedLngs: [...SUPPORTED_LANGUAGES],
        ns: namespaces,
        defaultNS: options.defaultNamespace ?? "common",
        interpolation: { escapeValue: false },
        parseMissingKeyHandler: (key: string, defaultValue?: string | null) => {
          options.onMissingKey?.(key);
          return missingKeyFallback(key, defaultValue);
        },
        detection: {
          order: ["querystring", "localStorage", "navigator"],
          caches: ["localStorage"],
          lookupLocalStorage: `${options.storageKey}.lng`,
          lookupQuerystring: "culture",
          convertDetectedLanguage: toCanonical,
        },
      });

    // Fetch the shell's namespaces in a lazy detected language before the first render, so a sl-SI
    // user never sees English first. If they fail, the app still starts, in English through the
    // fallback chain.
    try {
      await changeLanguage(instance.language);
    } catch {
      // resolvedLanguage stays en-US; the detector keeps the user's choice for the next start.
    }
  }

  return { i18n: instance, init, changeLanguage, loadNamespaces, namespaces };
}
