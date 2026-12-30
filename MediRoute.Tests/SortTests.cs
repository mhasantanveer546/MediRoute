using MediRoute.Engine.Sorting;

namespace MediRoute.Tests;

/// <summary>INV-03 (Appendix C): sorts equal the reference.</summary>
public class SortTests
{
    private static List<int> Random(int n, int seed, int range = int.MaxValue)
    {
        var rng = new Random(seed);
        return Enumerable.Range(0, n).Select(_ => rng.Next(range)).ToList();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(17)]
    [InlineData(1000)]
    [InlineData(20000)]
    public void MergeAndQuick_EqualTheBuiltInSort(int n)
    {
        var data = Random(n, n + 1);
        var expected = data.OrderBy(x => x).ToList();

        var m = data.ToList(); MergeSort.Sort(m, (a, b) => a.CompareTo(b));
        var q = data.ToList(); QuickSort.Sort(q, (a, b) => a.CompareTo(b));

        Assert.Equal(expected, m);
        Assert.Equal(expected, q);
    }

    [Fact]
    public void Sorts_HandleManyDuplicatesAndPresortedInput()
    {
        var dup = Random(5000, 9, 5);
        var asc = Enumerable.Range(0, 5000).ToList();
        var desc = Enumerable.Range(0, 5000).Reverse().ToList();
        foreach (var data in new[] { dup, asc, desc })
        {
            var expected = data.OrderBy(x => x).ToList();
            var q = data.ToList(); QuickSort.Sort(q, (a, b) => a.CompareTo(b));
            var m = data.ToList(); MergeSort.Sort(m, (a, b) => a.CompareTo(b));
            Assert.Equal(expected, q);
            Assert.Equal(expected, m);
        }
    }

    [Fact]
    public void MergeSort_IsStable()
    {
        var items = new List<(int Key, int Order)>();
        for (var i = 0; i < 300; i++) items.Add((i % 5, i));
        MergeSort.Sort(items, (a, b) => a.Key.CompareTo(b.Key));
        for (var i = 1; i < items.Count; i++)
            if (items[i - 1].Key == items[i].Key) Assert.True(items[i - 1].Order < items[i].Order);
    }

    [Fact]
    public void Sort_NullArguments_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => MergeSort.Sort<int>(null!, (a, b) => 0));
        Assert.Throws<ArgumentNullException>(() => QuickSort.Sort(new List<int>(), null!));
    }
}
