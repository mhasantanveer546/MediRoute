namespace MediRoute.Engine.Collections;

/// <summary>
/// INV-02: autocomplete and prefix search. Lookup is O(L) for a prefix of length L, plus the size of the answer.
/// Case-insensitive. The same id can be inserted under several words (for example every word of a medicine name).
/// Not thread-safe for writes: build it, then share it read-only (the service swaps in a fresh trie on change).
/// </summary>
public sealed class Trie
{
    private sealed class TrieNode
    {
        public readonly Dictionary<char, TrieNode> Children = new();
        public List<int>? Ids;
    }

    private readonly TrieNode _root = new();

    public int WordCount { get; private set; }

    public void Insert(string word, int id)
    {
        if (string.IsNullOrWhiteSpace(word)) return;
        var node = _root;
        foreach (var raw in word.Trim())
        {
            var c = char.ToLowerInvariant(raw);
            if (!node.Children.TryGetValue(c, out var next))
            {
                next = new TrieNode();
                node.Children[c] = next;
            }
            node = next;
        }
        node.Ids ??= new List<int>();
        if (!node.Ids.Contains(id))
        {
            node.Ids.Add(id);
            WordCount++;
        }
    }

    /// <summary>Distinct ids of every word that starts with the prefix, in ascending id order. Empty prefix returns everything.</summary>
    public IReadOnlyList<int> SearchPrefix(string prefix)
    {
        var node = _root;
        foreach (var raw in (prefix ?? "").Trim())
        {
            if (!node.Children.TryGetValue(char.ToLowerInvariant(raw), out var next)) return Array.Empty<int>();
            node = next;
        }

        var found = new HashSet<int>();
        var stack = new Stack<TrieNode>();   // iterative: no stack overflow on long words
        stack.Push(node);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (current.Ids is not null) foreach (var id in current.Ids) found.Add(id);
            foreach (var child in current.Children.Values) stack.Push(child);
        }
        var result = found.ToList();
        result.Sort();
        return result;
    }
}
