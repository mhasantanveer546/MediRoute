using MediRoute.Services.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MediRoute.Services;

/// <summary>DATA-03: one-click reset of the demo to a known state (same seed, same data).</summary>
public interface IDemoDataService
{
    Task ResetAsync(string? userName);
}

public sealed class DemoDataService(
    MediRouteDbContext db, EngineState engine, InventoryIndex index, ISimulationClock clock,
    SimulationSettings settings, IAuditService audit, ILogger<DemoDataService> log) : IDemoDataService
{
    /// <summary>
    /// Removes orders, incidents, stock, fleet, road state and vehicle routes, then seeds them again. User accounts are kept
    /// (so the person pressing the button stays logged in). Everything happens in one transaction: it either all works or nothing changes.
    /// </summary>
    public async Task ResetAsync(string? userName)
    {
        await engine.WriteGate.WaitAsync();
        try
        {
            await using (var tx = await db.Database.BeginTransactionAsync())
            {
                db.ChangeTracker.Clear();
                await db.Allocations.ExecuteDeleteAsync();       // children first: foreign keys never cascade
                await db.OrderItems.ExecuteDeleteAsync();
                await db.StatusHistory.ExecuteDeleteAsync();
                await db.ActiveRoutes.ExecuteDeleteAsync();
                await db.EdgeStates.ExecuteDeleteAsync();
                await db.Orders.ExecuteDeleteAsync();
                await db.Incidents.ExecuteDeleteAsync();
                await db.Batches.ExecuteDeleteAsync();
                await db.Medicines.ExecuteDeleteAsync();
                await db.Riders.ExecuteDeleteAsync();
                await db.Ambulances.ExecuteDeleteAsync();
                await db.Hospitals.ExecuteDeleteAsync();

                SeedData.SeedOperational(db, engine.Graph, settings.RiderCapacity, SeedData.DefaultSeed);
                await tx.CommitAsync();
            }

            // memory follows the database (A-11)
            engine.Graph.ReplaceEdgeStates(Array.Empty<KeyValuePair<int, MediRoute.Engine.Graphs.EdgeStatus>>());
            index.RebuildTrie(await db.Medicines.AsNoTracking().ToListAsync());
            index.MarkDirty();
            clock.SetSpeed(1);
            await audit.LogAsync(userName, "Demo data reset", "all operational data");
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Demo data reset failed; the transaction was rolled back.");
            db.ChangeTracker.Clear();
            throw new InvalidOperationException("The reset could not be completed and nothing was changed. See the server log.");
        }
        finally
        {
            engine.WriteGate.Release();
        }
    }
}
