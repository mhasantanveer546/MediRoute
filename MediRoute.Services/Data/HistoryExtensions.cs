namespace MediRoute.Services.Data;

public static class HistoryExtensions
{
    /// <summary>Writes one StatusHistory row. Call it every time an order or incident changes status (feeds future KPI reports).</summary>
    public static void RecordStatus(this MediRouteDbContext db, string entityType, int entityId, string from, string to, DateTime at)
        => db.StatusHistory.Add(new StatusHistory
        {
            EntityType = entityType,
            EntityId = entityId,
            OldStatus = from,
            NewStatus = to,
            At = at
        });
}
