using MediRoute.Engine.Optimization;

namespace MediRoute.Services;

/// <summary>Values from appsettings.json "Simulation", sanitised so a typo in the file can never break routing.</summary>
public sealed class SimulationSettings
{
    public SimulationSettings(double vehicleSpeedMetersPerSecond, int riderCapacity, string? tourStrategy)
    {
        VehicleSpeedMetersPerSecond = double.IsFinite(vehicleSpeedMetersPerSecond) && vehicleSpeedMetersPerSecond > 0 ? vehicleSpeedMetersPerSecond : 8.0;
        RiderCapacity = Math.Clamp(riderCapacity, 1, Rules.MaxStopsPerBatch);
        TourStrategy = Enum.TryParse<TourStrategy>(tourStrategy, true, out var s) ? s : MediRoute.Engine.Optimization.TourStrategy.Auto;
    }

    public double VehicleSpeedMetersPerSecond { get; }

    /// <summary>Stops per rider trip (A-8: never more than 12).</summary>
    public int RiderCapacity { get; }

    public TourStrategy TourStrategy { get; }
}
