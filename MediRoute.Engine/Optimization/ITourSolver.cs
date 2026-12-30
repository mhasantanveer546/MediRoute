namespace MediRoute.Engine.Optimization;

/// <summary>
/// Builds a closed tour over a symmetric distance matrix. Index 0 is the warehouse.
/// Returns indices in visiting order, starting at 0 (the closing return to 0 is implied).
/// </summary>
public interface ITourSolver
{
    IReadOnlyList<int> Solve(double[,] distances);
}
