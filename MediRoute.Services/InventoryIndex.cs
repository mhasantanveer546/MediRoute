using System.Text.RegularExpressions;
using MediRoute.Engine.Collections;
using MediRoute.Services.Data;

namespace MediRoute.Services;

/// <summary>
/// In-memory indexes for the inventory (singleton, thread-safe):
/// INV-02 a trie over medicine names for prefix search and autocomplete, and
/// INV-05 a hash index from batch number to the allocations (and so orders) that used it.
/// The database stays the source of truth: if an update to memory ever fails, the index is marked dirty and rebuilt from the database.
/// </summary>
public sealed class InventoryIndex
{
    // ---------------------------------------------------------------- trie (INV-02)

    private volatile Trie? _trie;

    public bool TrieBuilt => _trie is not null;

    public void RebuildTrie(IEnumerable<Medicine> medicines)
    {
        var trie = new Trie();
        foreach (var m in medicines)
        {
            trie.Insert(m.Name, m.Id);
            foreach (var token in Regex.Split(m.Name, @"[^A-Za-z0-9]+"))
                if (token.Length > 0) trie.Insert(token, m.Id);
        }
        _trie = trie;   // swap in one step: readers never see a half-built trie
    }

    public void InvalidateTrie() => _trie = null;

    /// <summary>Medicine ids whose name, or any word of it, starts with the prefix. Null when the trie has not been built yet.</summary>
    public IReadOnlyList<int>? Search(string prefix) => _trie?.SearchPrefix(prefix);

    // ---------------------------------------------------------------- recall hash index (INV-05)

    public sealed class AllocationRecord(int allocationId, int orderId, int quantity, bool released)
    {
        public int AllocationId { get; } = allocationId;
        public int OrderId { get; } = orderId;
        public int Quantity { get; } = quantity;
        public bool Released { get; set; } = released;
    }

    public readonly record struct RecallEntry(int AllocationId, int OrderId, int Quantity, bool Released);

    private readonly object _gate = new();
    private Dictionary<string, List<AllocationRecord>> _byBatch = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<int, AllocationRecord> _byAllocation = new();
    private bool _built;
    private bool _dirty;

    public bool RecallNeedsRebuild { get { lock (_gate) return !_built || _dirty; } }

    public void MarkDirty() { lock (_gate) _dirty = true; }

    public void RebuildRecall(IEnumerable<(string BatchNo, int AllocationId, int OrderId, int Quantity, bool Released)> rows)
    {
        var byBatch = new Dictionary<string, List<AllocationRecord>>(StringComparer.OrdinalIgnoreCase);
        var byAllocation = new Dictionary<int, AllocationRecord>();
        foreach (var r in rows)
        {
            var rec = new AllocationRecord(r.AllocationId, r.OrderId, r.Quantity, r.Released);
            if (!byBatch.TryGetValue(r.BatchNo, out var list)) byBatch[r.BatchNo] = list = new List<AllocationRecord>();
            list.Add(rec);
            byAllocation[r.AllocationId] = rec;
        }
        lock (_gate)
        {
            _byBatch = byBatch;
            _byAllocation = byAllocation;
            _built = true;
            _dirty = false;
        }
    }

    public void AddAllocation(string batchNo, int allocationId, int orderId, int quantity)
    {
        lock (_gate)
        {
            var rec = new AllocationRecord(allocationId, orderId, quantity, false);
            if (!_byBatch.TryGetValue(batchNo, out var list)) _byBatch[batchNo] = list = new List<AllocationRecord>();
            list.Add(rec);
            _byAllocation[allocationId] = rec;
        }
    }

    public void MarkReleased(IEnumerable<int> allocationIds)
    {
        lock (_gate)
            foreach (var id in allocationIds)
                if (_byAllocation.TryGetValue(id, out var rec)) rec.Released = true;
    }

    /// <summary>O(1) average: every allocation that used the batch number (case-insensitive).</summary>
    public IReadOnlyList<RecallEntry> Lookup(string batchNo)
    {
        lock (_gate)
            return _byBatch.TryGetValue(batchNo, out var list)
                ? list.Select(r => new RecallEntry(r.AllocationId, r.OrderId, r.Quantity, r.Released)).ToList()
                : Array.Empty<RecallEntry>();
    }
}
