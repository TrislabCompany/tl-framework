using Microsoft.EntityFrameworkCore;
using Trislab.Modules.Parties.Domain;

namespace Trislab.Modules.Parties.Services;

internal static class PartyQueryExtensions
{
    /// <summary>
    /// Parties whose name or e-mail contains <paramref name="search"/>, or whose legal person's name does
    /// (case ignored). LIKE wildcards typed by the user are escaped.
    /// </summary>
    public static IQueryable<Party> Search(this IQueryable<Party> parties, string search)
    {
        var escaped = search.Trim().Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);
        var pattern = $"%{escaped}%";
        return parties.Where(p =>
            EF.Functions.ILike(p.Name, pattern)
            || (p.Email != null && EF.Functions.ILike(p.Email, pattern))
            || (p.OrganizationId != null && parties.Any(o => o.Id == p.OrganizationId && EF.Functions.ILike(o.Name, pattern))));
    }
}
