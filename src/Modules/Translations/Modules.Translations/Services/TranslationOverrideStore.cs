using System.Collections.Frozen;
using System.ComponentModel;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Trislab.Framework.Caching;
using Trislab.Framework.Core.Localization;
using Trislab.Framework.Shared.Multitenancy;
using Trislab.Modules.Translations.Data;

namespace Trislab.Modules.Translations.Services;

/// <summary>
/// The product's translation overrides, cached. Every override of every language is one HybridCache
/// entry (<see cref="CacheKeys.TranslationOverrides"/>, tag <see cref="CacheKeys.Tags.Translations"/>):
/// the in-memory level answers almost every request, Redis the rest, and the database is read only
/// after a change cleared the tag or the entry expired. <see cref="LoadAsync"/> runs once per request
/// (<c>UseTrislabLocalization</c>) and keeps the last snapshot for the synchronous <see cref="Find"/>;
/// a snapshot is rebuilt only when the cached content changed.
/// </summary>
public sealed class TranslationOverrideStore(HybridCache cache, IServiceScopeFactory scopes, ITenantAccessor tenants)
    : ITranslationOverrides
{
    private volatile OverrideSnapshot _current = OverrideSnapshot.Empty;

    public async ValueTask LoadAsync(CancellationToken cancellationToken = default) =>
        await GetAsync(cancellationToken).ConfigureAwait(false);

    public string? Find(string culture, string catalog, string key) => _current.Find(culture, catalog, key);

    /// <summary>The current overrides, from the cache, and the snapshot <see cref="Find"/> answers from.</summary>
    public async ValueTask<OverrideSnapshot> GetAsync(CancellationToken cancellationToken = default)
    {
        var set = await cache.GetOrCreateAsync(
            CacheKeys.TranslationOverrides,
            (Scopes: scopes, Tenants: tenants),
            static (state, ct) => ReadAsync(state.Scopes, state.Tenants, ct),
            tags: [CacheKeys.Tags.Translations],
            cancellationToken: cancellationToken).ConfigureAwait(false);

        var current = _current;
        if (string.Equals(current.Version, set.Version, StringComparison.Ordinal)) return current;

        var next = OverrideSnapshot.From(set);
        _current = next;
        return next;
    }

    /// <summary>Clears the cached overrides after a change, on this node at once and on the others within the in-memory expiry.</summary>
    public ValueTask InvalidateAsync(CancellationToken cancellationToken = default) =>
        cache.RemoveByTagAsync(CacheKeys.Tags.Translations, cancellationToken);

    private static async ValueTask<OverrideSet> ReadAsync(IServiceScopeFactory scopes, ITenantAccessor tenants, CancellationToken ct)
    {
        // The overrides are global: read them from the product's own database even inside a request of a
        // tenant with a database of its own. A context captures the tenant when it is created.
        using var noTenant = tenants.Use(null);
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TranslationsDbContext>();
        var entries = await db.Overrides.AsNoTracking()
            .OrderBy(o => o.Culture).ThenBy(o => o.Namespace).ThenBy(o => o.Key)
            .Select(o => new OverrideEntry(o.Culture, o.Namespace, o.Key, o.Value))
            .ToListAsync(ct).ConfigureAwait(false);
        return new OverrideSet(Hash(JsonSerializer.SerializeToUtf8Bytes(entries)), entries);
    }

    internal static string Hash(byte[] content) =>
        Convert.ToHexStringLower(SHA256.HashData(content).AsSpan(0, 16));
}

/// <summary>One override as cached.</summary>
internal sealed record OverrideEntry(string Culture, string Namespace, string Key, string Value);

/// <summary>
/// Every override, with a hash of its content as its version. Immutable, so HybridCache hands out the
/// same instance from its in-memory level instead of a copy per request.
/// </summary>
[ImmutableObject(true)]
internal sealed record OverrideSet(string Version, IReadOnlyList<OverrideEntry> Entries);

/// <summary>The overrides indexed for lookups, with one ETag per language and namespace.</summary>
public sealed class OverrideSnapshot
{
    internal static readonly OverrideSnapshot Empty = From(new OverrideSet(string.Empty, []));

    private readonly FrozenDictionary<(string Culture, string Namespace), OverrideSlice> _slices;
    private readonly OverrideSlice _empty;

    private OverrideSnapshot(string version, FrozenDictionary<(string, string), OverrideSlice> slices)
    {
        Version = version;
        _slices = slices;
        _empty = OverrideSlice.Of(FrozenDictionary<string, string>.Empty);
    }

    public string Version { get; }

    internal static OverrideSnapshot From(OverrideSet set) =>
        new(set.Version, set.Entries
            .GroupBy(e => (e.Culture, e.Namespace))
            .ToFrozenDictionary(
                g => g.Key,
                g => OverrideSlice.Of(g.ToFrozenDictionary(e => e.Key, e => e.Value, StringComparer.Ordinal))));

    public string? Find(string culture, string @namespace, string key) =>
        _slices.TryGetValue((culture, @namespace), out var slice) && slice.Entries.TryGetValue(key, out var value) ? value : null;

    /// <summary>The overrides of one language and namespace; empty, with the ETag of an empty object, when there are none.</summary>
    public OverrideSlice Slice(string culture, string @namespace) =>
        _slices.TryGetValue((culture, @namespace), out var slice) ? slice : _empty;
}

/// <summary>The overrides of one language and namespace and the strong ETag of exactly that content.</summary>
public sealed record OverrideSlice(FrozenDictionary<string, string> Entries, string ETag)
{
    internal static OverrideSlice Of(FrozenDictionary<string, string> entries)
    {
        var ordered = new SortedDictionary<string, string>(entries, StringComparer.Ordinal);
        var hash = TranslationOverrideStore.Hash(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(ordered)));
        return new OverrideSlice(entries, $"\"{hash}\"");
    }
}
