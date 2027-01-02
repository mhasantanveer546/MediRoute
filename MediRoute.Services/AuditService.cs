using MediRoute.Services.Data;
using Microsoft.EntityFrameworkCore;

namespace MediRoute.Services;

/// <summary>
/// Records administrative and operational actions and exposes a bounded, searchable audit feed.
/// </summary>
public interface IAuditService
{
    Task LogAsync(string? userName, string action, string target);
    Task<IReadOnlyList<AuditEntry>> GetRecentAsync(string? search = null, int take = 200);
}

public sealed class AuditService(MediRouteDbContext db, ISimulationClock clock) : IAuditService
{
    public async Task LogAsync(string? userName, string action, string target)
    {
        db.AuditEntries.Add(new AuditEntry
        {
            At = clock.Now,
            UserName = Rules.Cut(userName ?? "system", 80),
            Action = Rules.Cut(action, 100),
            Target = Rules.Cut(target, 200)
        });
        await db.SaveChangesAsync();
    }

    public async Task<IReadOnlyList<AuditEntry>> GetRecentAsync(string? search = null, int take = 200)
    {
        take = Math.Clamp(take, 1, 500);
        var query = db.AuditEntries.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();   // lower both sides: Contains is case-sensitive in SQLite
            query = query.Where(x => x.UserName.ToLower().Contains(term) || x.Action.ToLower().Contains(term) || x.Target.ToLower().Contains(term));
        }
        return await query.OrderByDescending(x => x.At).ThenByDescending(x => x.Id).Take(take).ToListAsync();
    }
}