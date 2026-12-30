namespace MediRoute.Engine.Sorting;

/// <summary>INV-03: stable top-down merge sort, O(n log n) always, O(n) extra space. Sorts the list in place.</summary>
public static class MergeSort
{
    public static void Sort<T>(IList<T> items, Comparison<T> comparison)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(comparison);
        var n = items.Count;
        if (n < 2) return;

        var source = new T[n];
        items.CopyTo(source, 0);
        var buffer = new T[n];
        Sort(source, buffer, 0, n, comparison);
        for (var i = 0; i < n; i++) items[i] = source[i];
    }

    // Sorts a[lo..hi). Recursion depth is log2(n), so it cannot overflow the stack.
    private static void Sort<T>(T[] a, T[] buffer, int lo, int hi, Comparison<T> cmp)
    {
        if (hi - lo < 2) return;
        if (hi - lo <= 8) { InsertionSort(a, lo, hi, cmp); return; }
        var mid = lo + (hi - lo) / 2;
        Sort(a, buffer, lo, mid, cmp);
        Sort(a, buffer, mid, hi, cmp);
        if (cmp(a[mid - 1], a[mid]) <= 0) return;   // already in order
        Merge(a, buffer, lo, mid, hi, cmp);
    }

    internal static void InsertionSort<T>(T[] a, int lo, int hi, Comparison<T> cmp)
    {
        for (var i = lo + 1; i < hi; i++)
        {
            var x = a[i];
            var j = i - 1;
            while (j >= lo && cmp(a[j], x) > 0) { a[j + 1] = a[j]; j--; }
            a[j + 1] = x;
        }
    }

    private static void Merge<T>(T[] a, T[] buffer, int lo, int mid, int hi, Comparison<T> cmp)
    {
        Array.Copy(a, lo, buffer, lo, hi - lo);
        int i = lo, j = mid, k = lo;
        while (i < mid && j < hi)
            a[k++] = cmp(buffer[j], buffer[i]) < 0 ? buffer[j++] : buffer[i++];   // take left on ties: stable
        while (i < mid) a[k++] = buffer[i++];
        while (j < hi) a[k++] = buffer[j++];
    }
}
