using System.Text.RegularExpressions;
using MediRoute.Engine.Sorting;
using MediRoute.Services.Data;
using Microsoft.EntityFrameworkCore;

namespace MediRoute.Services;

public interface IInventoryService
{
    Task<IReadOnlyList<StockRow>> GetCatalogAsync(string? query, string? sortBy);   // INV-02, INV-03
    Task<Medicine?> GetMedicineAsync(int id);
    Task SaveMedicineAsync(Medicine medicine);                                       // INV-01 (add or update)
    Task DeleteMedicineAsync(int id);                                                // INV-01
    Task AddBatchAsync(int medicineId, string batchNo, DateTime expiry, int quantity);   // INV-04
    Task<IReadOnlyList<BatchRow>> GetBatchesAsync();                                 // INV-04
    Task<IReadOnlyList<RecallRow>> RecallAsync(string batchNo);                      // INV-05
    Task<IReadOnlyList<string>> SuggestAsync(string? prefix, int max = 8);           // INV-02 autocomplete
}

/// <summary>
/// INV-01..INV-05. Prefix search uses the trie, sorting uses the engine's merge sort (catalog, stable) and quick sort (batch list),
/// and recall tracing uses the batch-number hash index. The allocation itself (FEFO min-heap) is in OrderService.
/// </summary>
public sealed class InventoryService(MediRouteDbContext db, ISimulationClock clock, InventoryIndex index) : IInventoryService
{
    private async Task<List<Medicine>> EnsureTrieAsync()
    {
        var medicines = await db.Medicines.AsNoTracking().ToListAsync();
        if (!index.TrieBuilt) index.RebuildTrie(medicines);
        return medicines;
    }

    public async Task<IReadOnlyList<StockRow>> GetCatalogAsync(string? query, string? sortBy)
    {
        var medicines = await EnsureTrieAsync();
        var batchesByMedicine = (await db.Batches.AsNoTracking().ToListAsync()).ToLookup(b => b.MedicineId);
        var today = clock.Now.Date;

        IEnumerable<Medicine> filtered = medicines;
        if (!string.IsNullOrWhiteSpace(query))
        {
            var ids = (index.Search(query) ?? Array.Empty<int>()).ToHashSet();
            filtered = medicines.Where(m => ids.Contains(m.Id));
        }

        var rows = filtered.Select(m =>
        {
            var usable = batchesByMedicine[m.Id].Where(b => b.Quantity > 0 && b.Expiry >= today).ToList();
            return new StockRow(m.Id, m.Name, m.Category, m.Price, usable.Sum(b => b.Quantity),
                usable.Count > 0 ? usable.Min(b => b.Expiry) : null);
        }).ToList();

        Comparison<StockRow> byName = (a, b) =>
        {
            var c = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            return c != 0 ? c : a.MedicineId.CompareTo(b.MedicineId);
        };
        Comparison<StockRow> comparison = sortBy switch
        {
            "price" => (a, b) => { var c = a.Price.CompareTo(b.Price); return c != 0 ? c : byName(a, b); },
            "stock" => (a, b) => { var c = b.Stock.CompareTo(a.Stock); return c != 0 ? c : byName(a, b); },
            "expiry" => (a, b) =>
            {
                var c = (a.NextExpiry ?? DateTime.MaxValue).CompareTo(b.NextExpiry ?? DateTime.MaxValue);
                return c != 0 ? c : byName(a, b);
            },
            _ => byName
        };
        MergeSort.Sort(rows, comparison);
        return rows;
    }

    public async Task<IReadOnlyList<string>> SuggestAsync(string? prefix, int max = 8)
    {
        if (string.IsNullOrWhiteSpace(prefix)) return Array.Empty<string>();
        var medicines = await EnsureTrieAsync();
        var ids = (index.Search(prefix) ?? Array.Empty<int>()).ToHashSet();
        return medicines.Where(m => ids.Contains(m.Id)).Select(m => m.Name)
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase).Take(Math.Clamp(max, 1, 20)).ToList();
    }

    private async Task RefreshTrieAsync()
    {
        try { index.RebuildTrie(await db.Medicines.AsNoTracking().ToListAsync()); }
        catch (Exception) { index.InvalidateTrie(); }   // rebuilt from the database on the next search
    }

    public async Task<Medicine?> GetMedicineAsync(int id) => await db.Medicines.FindAsync(id);

    public async Task SaveMedicineAsync(Medicine medicine)
    {
        var name = Regex.Replace((medicine.Name ?? "").Trim(), @"\s+", " ");
        var category = Regex.Replace((medicine.Category ?? "").Trim(), @"\s+", " ");
        if (name.Length is < 2 or > 100) throw new InvalidOperationException("Name must be 2 to 100 characters.");
        if (category.Length > 50) throw new InvalidOperationException("Category can be at most 50 characters.");
        var price = Math.Round(medicine.Price, 2);
        if (price < 0.01m || price > Rules.MaxPrice)
            throw new InvalidOperationException($"Price must be between 0.01 and {Rules.MaxPrice:0}.");

        var all = await db.Medicines.ToListAsync();   // small table: allows a case-insensitive duplicate check
        if (all.Any(m => m.Id != medicine.Id && m.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("A medicine with this name already exists.");

        if (medicine.Id == 0)
            db.Medicines.Add(new Medicine { Name = name, Category = category, Price = price });
        else
        {
            var existing = all.FirstOrDefault(m => m.Id == medicine.Id)
                           ?? throw new InvalidOperationException("Medicine not found.");
            existing.Name = name;
            existing.Category = category;
            existing.Price = price;
        }
        await db.SaveChangesAsync();
        await RefreshTrieAsync();
    }

    public async Task DeleteMedicineAsync(int id)
    {
        if (await db.OrderItems.AnyAsync(i => i.MedicineId == id))
            throw new InvalidOperationException("This medicine appears in orders and cannot be deleted.");
        var batches = await db.Batches.Where(b => b.MedicineId == id).ToListAsync();
        db.Batches.RemoveRange(batches);
        var medicine = await db.Medicines.FindAsync(id);
        if (medicine is not null) db.Medicines.Remove(medicine);
        await db.SaveChangesAsync();
        await RefreshTrieAsync();
    }

    public async Task AddBatchAsync(int medicineId, string batchNo, DateTime expiry, int quantity)
    {
        var batch = (batchNo ?? "").Trim();
        if (batch.Length is < 3 or > 32 || !Regex.IsMatch(batch, Rules.BatchPattern))
            throw new InvalidOperationException("Batch number must be 3 to 32 characters: letters, digits, hyphen, underscore or slash.");
        if (quantity is < 1 or > Rules.MaxBatchQuantity)
            throw new InvalidOperationException($"Quantity must be between 1 and {Rules.MaxBatchQuantity}.");
        var today = clock.Now.Date;
        if (expiry.Date <= today) throw new InvalidOperationException("The expiry date must be in the future.");
        if (expiry.Date > today.AddYears(10)) throw new InvalidOperationException("The expiry date is too far away (maximum 10 years).");
        if (await db.Medicines.FindAsync(medicineId) is null) throw new InvalidOperationException("Medicine not found.");
        if (await db.Batches.AnyAsync(x => x.MedicineId == medicineId && x.BatchNo == batch))
            throw new InvalidOperationException("This batch number already exists for this medicine.");

        db.Batches.Add(new Batch { MedicineId = medicineId, BatchNo = batch, Expiry = expiry.Date, Quantity = quantity });
        await db.SaveChangesAsync();
    }

    public async Task<IReadOnlyList<BatchRow>> GetBatchesAsync()
    {
        var names = await db.Medicines.AsNoTracking().ToDictionaryAsync(m => m.Id, m => m.Name);
        var today = clock.Now.Date;
        var rows = (await db.Batches.AsNoTracking().ToListAsync())
            .Select(b => new BatchRow(b.Id, b.MedicineId, names.GetValueOrDefault(b.MedicineId, "?"), b.BatchNo, b.Expiry,
                b.Quantity, b.Expiry >= today && b.Expiry <= today.AddDays(30), b.Expiry < today))
            .ToList();
        QuickSort.Sort(rows, (a, b) =>
        {
            var c = a.Expiry.CompareTo(b.Expiry);
            return c != 0 ? c : a.Id.CompareTo(b.Id);   // quick sort is not stable, so the tie-break keeps the order fixed
        });
        return rows;
    }

    private async Task EnsureRecallIndexAsync()
    {
        if (!index.RecallNeedsRebuild) return;
        var rows = await db.Allocations.AsNoTracking()
            .Join(db.Batches.AsNoTracking(), a => a.BatchId, b => b.Id,
                (a, b) => new { b.BatchNo, a.Id, a.OrderId, a.Quantity, a.Released })
            .ToListAsync();
        index.RebuildRecall(rows.Select(r => (r.BatchNo, r.Id, r.OrderId, r.Quantity, r.Released)));
    }

    public async Task<IReadOnlyList<RecallRow>> RecallAsync(string batchNo)
    {
        var wanted = (batchNo ?? "").Trim();
        if (wanted.Length == 0) return Array.Empty<RecallRow>();

        await EnsureRecallIndexAsync();
        var entries = index.Lookup(wanted);
        if (entries.Count == 0) return Array.Empty<RecallRow>();

        var orderIds = entries.Select(e => e.OrderId).Distinct().ToList();
        var orders = await db.Orders.AsNoTracking().Where(o => orderIds.Contains(o.Id)).ToDictionaryAsync(o => o.Id);
        var users = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.Name);

        return entries
            .Where(e => orders.ContainsKey(e.OrderId))
            .Select(e =>
            {
                var o = orders[e.OrderId];
                return new RecallRow(o.Id, o.CustomerId, users.GetValueOrDefault(o.CustomerId, "?"), o.Status.ToString(), e.Quantity, e.Released);
            })
            .OrderBy(r => r.OrderId)
            .ToList();
    }
}
