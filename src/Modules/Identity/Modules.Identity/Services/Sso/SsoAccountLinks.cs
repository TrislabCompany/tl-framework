using Trislab.Modules.Identity.Data;
using Trislab.Modules.Identity.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Trislab.Modules.Identity.Services.Sso;

/// <summary>
/// The links between accounts and providers' subjects (the Identity <c>UserLogins</c>), the providers an account's
/// owner unlinked (<see cref="SsoLinkBlock"/>), and the ID tokens already used. Shared by the SSO sign-in and the
/// owner's own list, link and removal. Provider names are kept and compared in lower case, as
/// <see cref="Trislab.Modules.Identity.Services.SignInMethods.Sso"/> compares them.
/// </summary>
public sealed class SsoAccountLinks(IdentityDbContext db, TimeProvider timeProvider)
{
    /// <summary>
    /// The account linked to the provider's subject. Not <c>UserManager.FindByLoginAsync</c>: it finds the account by
    /// id, which only sees members of the current tenant, and a sign-in may have no tenant yet.
    /// </summary>
    public async Task<TrislabUser?> FindLinkedAccountAsync(string provider, string subject, CancellationToken ct)
    {
        provider = Normalize(provider);
        var userId = await db.UserLogins.AsNoTracking()
            .Where(l => l.LoginProvider == provider && l.ProviderKey == subject)
            .Select(l => l.UserId)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);
        return userId is null ? null : await db.FindAccountAsync(userId, ct).ConfigureAwait(false);
    }

    /// <summary>The providers linked to the account, in lower case and in order.</summary>
    public Task<List<string>> LinkedProvidersAsync(string userId, CancellationToken ct) =>
        db.UserLogins.AsNoTracking()
            .Where(l => l.UserId == userId)
            .Select(l => l.LoginProvider)
            .Distinct()
            .OrderBy(p => p)
            .ToListAsync(ct);

    /// <summary>Whether the account's owner unlinked the provider, so a sign-in with it no longer links by e-mail.</summary>
    public Task<bool> IsBlockedAsync(string userId, string provider, CancellationToken ct)
    {
        provider = Normalize(provider);
        return db.SsoLinkBlocks.AsNoTracking().AnyAsync(b => b.UserId == userId && b.Provider == provider, ct);
    }

    /// <summary>
    /// Links the provider's subject to the account and lifts a block of that provider. Only these rows are written:
    /// <c>UserManager.AddLoginAsync</c> would also save the whole account as it was read, over any change made to it
    /// since. False when another account holds the subject already (a race with a parallel first sign-in).
    /// </summary>
    public async Task<bool> TryLinkAsync(string provider, string subject, string userId, CancellationToken ct)
    {
        provider = Normalize(provider);
        var login = new IdentityUserLogin<string>
        {
            LoginProvider = provider,
            ProviderKey = subject,
            ProviderDisplayName = provider,
            UserId = userId,
        };
        db.UserLogins.Add(login);
        try
        {
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            db.Entry(login).State = EntityState.Detached;
            return false;
        }

        await db.SsoLinkBlocks.Where(b => b.UserId == userId && b.Provider == provider)
            .ExecuteDeleteAsync(ct).ConfigureAwait(false);
        return true;
    }

    /// <summary>
    /// Removes every link of the provider from the account and blocks linking it again by e-mail. False when the
    /// provider wasn't linked.
    /// </summary>
    public async Task<bool> UnlinkAsync(string userId, string provider, CancellationToken ct)
    {
        provider = Normalize(provider);
        var removed = await db.UserLogins
            .Where(l => l.UserId == userId && l.LoginProvider == provider)
            .ExecuteDeleteAsync(ct).ConfigureAwait(false);
        if (removed == 0)
        {
            return false;
        }

        if (!await IsBlockedAsync(userId, provider, ct).ConfigureAwait(false))
        {
            var block = SsoLinkBlock.Create(userId, provider, timeProvider.GetUtcNow().UtcDateTime);
            db.SsoLinkBlocks.Add(block);
            try
            {
                await db.SaveChangesAsync(ct).ConfigureAwait(false);
            }
            catch (DbUpdateException)
            {
                db.Entry(block).State = EntityState.Detached;

                // A parallel removal blocked it first: the same outcome. Any other failure stays an error.
                if (!await IsBlockedAsync(userId, provider, ct).ConfigureAwait(false))
                {
                    throw;
                }
            }
        }

        return true;
    }

    private static string Normalize(string provider) => provider.Trim().ToLowerInvariant();

    /// <summary>Records the token as used until it expires; false when it was used before.</summary>
    public async Task<bool> ConsumeAsync(SsoIdentity identity, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(identity);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        await db.UsedSsoTokens.Where(t => t.ExpiresOnUtc < now).ExecuteDeleteAsync(ct).ConfigureAwait(false);

        var used = UsedSsoToken.Create(identity.ReplayKey, identity.ExpiresOnUtc < now ? now : identity.ExpiresOnUtc);
        db.UsedSsoTokens.Add(used);
        try
        {
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateException)
        {
            db.Entry(used).State = EntityState.Detached;

            // Only the token's own row means a replay; any other failure is the database's, and stays an error.
            if (await db.UsedSsoTokens.AsNoTracking().AnyAsync(t => t.Id == identity.ReplayKey, ct).ConfigureAwait(false))
            {
                return false;
            }

            throw;
        }
    }
}
