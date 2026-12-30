using MediRoute.Engine.Collections;

namespace MediRoute.Tests;

public class CollectionTests
{
    [Fact]
    public void MinHeap_PopsInSortedOrder()
    {
        var rng = new Random(3);
        var values = Enumerable.Range(0, 500).Select(_ => rng.Next(1000)).ToList();
        var heap = new MinHeap<int>();
        foreach (var v in values) heap.Push(v);

        var popped = new List<int>();
        while (heap.Count > 0) popped.Add(heap.Pop());

        Assert.Equal(values.OrderBy(v => v).ToList(), popped);
    }

    [Fact]
    public void MinHeap_EmptyHeap_ThrowsOnPopButTryPopIsSafe()
    {
        var heap = new MinHeap<int>();
        Assert.Throws<InvalidOperationException>(() => heap.Pop());
        Assert.Throws<InvalidOperationException>(() => heap.Peek());
        Assert.False(heap.TryPop(out _));
    }

    [Fact]
    public void MinHeap_UsesTheGivenComparer()
    {
        var heap = new MinHeap<string>(Comparer<string>.Create((a, b) => a.Length.CompareTo(b.Length)));
        heap.Push("ccc"); heap.Push("a"); heap.Push("bb");
        Assert.Equal("a", heap.Peek());
        Assert.Equal("a", heap.Pop());
        Assert.Equal("bb", heap.Pop());
    }

    [Fact]
    public void Trie_FindsEveryWordWithThePrefix_CaseInsensitive()
    {
        var trie = new Trie();
        trie.Insert("Paracetamol 500mg", 1);
        trie.Insert("Paracetamol", 1);
        trie.Insert("Pantoprazole", 2);
        trie.Insert("Ibuprofen", 3);

        Assert.Equal(new[] { 1, 2 }, trie.SearchPrefix("PA"));
        Assert.Equal(new[] { 1 }, trie.SearchPrefix("para"));
        Assert.Empty(trie.SearchPrefix("zzz"));
        Assert.Equal(new[] { 1, 2, 3 }, trie.SearchPrefix(""));
    }

    [Fact]
    public void Trie_IgnoresBlankWords()
    {
        var trie = new Trie();
        trie.Insert("", 1);
        trie.Insert("   ", 2);
        Assert.Empty(trie.SearchPrefix("a"));
    }

    [Fact]
    public void LruCache_EvictsTheLeastRecentlyUsed()
    {
        var cache = new LruCache<string, int>(2);
        cache.Put("a", 1);
        cache.Put("b", 2);
        Assert.True(cache.TryGet("a", out _));   // a is now the most recent
        cache.Put("c", 3);                        // evicts b

        Assert.False(cache.TryGet("b", out _));
        Assert.True(cache.TryGet("a", out var a));
        Assert.Equal(1, a);
        Assert.True(cache.TryGet("c", out _));
        Assert.Equal(2, cache.Count);
    }

    [Fact]
    public void LruCache_ClearEmptiesIt_AndBadCapacityIsRejected()
    {
        var cache = new LruCache<int, int>(3);
        cache.Put(1, 1);
        cache.Clear();
        Assert.Equal(0, cache.Count);
        Assert.False(cache.TryGet(1, out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LruCache<int, int>(0));
    }

    [Fact]
    public void LruCache_PutOnExistingKeyUpdatesTheValue()
    {
        var cache = new LruCache<int, string>(2);
        cache.Put(1, "x");
        cache.Put(1, "y");
        Assert.True(cache.TryGet(1, out var v));
        Assert.Equal("y", v);
        Assert.Equal(1, cache.Count);
    }
}
