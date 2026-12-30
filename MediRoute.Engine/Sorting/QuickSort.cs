namespace MediRoute.Engine.Sorting;

/// <summary>
/// INV-03: quick sort with median-of-three pivot, three-way partitioning (fast with many equal keys) and insertion sort
/// for tiny ranges. Not stable. To be safe against adversarial input it recurses into the smaller side only (stack depth
/// is O(log n)) and falls back to merge sort on a range if partitioning keeps being unbalanced, so the worst case is O(n log n).
/// </summary>
public static class QuickSort
{
    public static void Sort<T>(IList<T> items, Comparison<T> comparison)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(comparison);
        var n = items.Count;
        if (n < 2) return;

        var a = new T[n];
        items.CopyTo(a, 0);
        var depthLimit = 2 * (int)Math.Ceiling(Math.Log2(n) + 1);
        Sort(a, 0, n - 1, comparison, depthLimit);
        for (var i = 0; i < n; i++) items[i] = a[i];
    }

    private static void Sort<T>(T[] a, int lo, int hi, Comparison<T> cmp, int depthLimit)
    {
        while (lo < hi)
        {
            if (hi - lo < 16) { MergeSort.InsertionSort(a, lo, hi + 1, cmp); return; }
            if (depthLimit-- == 0) { FallbackSort(a, lo, hi, cmp); return; }

            var pivot = MedianOfThree(a, lo, hi, cmp);
            int lt = lo, i = lo, gt = hi;   // a[lo..lt) < pivot, a[lt..i) == pivot, a(gt..hi] > pivot
            while (i <= gt)
            {
                var c = cmp(a[i], pivot);
                if (c < 0) Swap(a, lt++, i++);
                else if (c > 0) Swap(a, i, gt--);
                else i++;
            }

            // recurse into the smaller part, loop on the larger one
            if (lt - lo < hi - gt) { Sort(a, lo, lt - 1, cmp, depthLimit); lo = gt + 1; }
            else { Sort(a, gt + 1, hi, cmp, depthLimit); hi = lt - 1; }
        }
    }

    private static T MedianOfThree<T>(T[] a, int lo, int hi, Comparison<T> cmp)
    {
        var mid = lo + (hi - lo) / 2;
        var x = a[lo]; var y = a[mid]; var z = a[hi];
        if (cmp(x, y) < 0)
            return cmp(y, z) < 0 ? y : (cmp(x, z) < 0 ? z : x);
        return cmp(x, z) < 0 ? x : (cmp(y, z) < 0 ? z : y);
    }

    private static void FallbackSort<T>(T[] a, int lo, int hi, Comparison<T> cmp)
    {
        var part = new T[hi - lo + 1];
        Array.Copy(a, lo, part, 0, part.Length);
        MergeSort.Sort(part, cmp);
        Array.Copy(part, 0, a, lo, part.Length);
    }

    private static void Swap<T>(T[] a, int i, int j)
    {
        if (i == j) return;
        (a[i], a[j]) = (a[j], a[i]);
    }
}
