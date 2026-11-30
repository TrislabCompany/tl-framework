using System.Runtime.CompilerServices;
using Trislab.Framework.Web.Modules;

// 150: after Identity (100). The order doesn't matter to the overrides: the module replaces the default
// ITranslationOverrides whenever it is registered.
[assembly: TrislabModule(typeof(Trislab.Modules.Translations.TranslationsModule), 150)]
[assembly: InternalsVisibleTo("Integration.Tests")]
