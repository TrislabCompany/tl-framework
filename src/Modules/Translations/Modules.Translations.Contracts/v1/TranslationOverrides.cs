using System.Collections.ObjectModel;
using Mediator;

namespace Trislab.Modules.Translations.Contracts.v1;

/// <summary>
/// One text the product changed: in <see cref="Culture"/>, the key <see cref="Key"/> of the namespace
/// <see cref="Namespace"/> reads <see cref="Value"/> instead of what the catalog file says. A namespace
/// is a back-end catalog (<c>IdentityResources</c>) or a front-end namespace (<c>common</c>,
/// <c>dashboard.settings</c>).
/// </summary>
public sealed record TranslationOverrideDto(Guid Id, string Culture, string Namespace, string Key, string Value, DateTime UpdatedAtUtc);

/// <summary>
/// The overrides of one language and namespace, as a flat object of key and text, with the ETag of
/// that content. Anonymous: a front end loads them with the namespace's catalog file.
/// </summary>
public sealed record GetTranslationOverridesQuery(string Culture, string Namespace) : IQuery<TranslationOverridesResult>;

/// <summary>The overrides of one language and namespace, and a strong ETag of exactly this content.</summary>
public sealed record TranslationOverridesResult(IReadOnlyDictionary<string, string> Entries, string ETag);

/// <summary>Every override, optionally of one language and namespace, ordered by language, namespace and key. Root-only.</summary>
public sealed record ListTranslationOverridesQuery(string? Culture = null, string? Namespace = null)
    : IQuery<ReadOnlyCollection<TranslationOverrideDto>>;

/// <summary>Sets the text of one key in one language and namespace, creating or replacing its override. Root-only.</summary>
public sealed record SetTranslationOverrideCommand(string Culture, string Namespace, string Key, string Value)
    : ICommand<TranslationOverrideDto>;

/// <summary>Removes one override, so the key reads its catalog text again. Root-only.</summary>
public sealed record DeleteTranslationOverrideCommand(Guid Id) : ICommand<Unit>;
