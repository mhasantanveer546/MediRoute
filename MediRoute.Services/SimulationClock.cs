namespace MediRoute.Services;

/// <summary>A-9: one global server-side simulation clock with a 1x / 5x / 10x speed.</summary>
public interface ISimulationClock
{
    DateTime Now { get; }
    double Speed { get; }
    void SetSpeed(double speed);
}

public sealed class SimulationClock : ISimulationClock
{
    private readonly object _gate = new();
    private DateTime _anchorReal = DateTime.UtcNow;
    private DateTime _anchorSim = DateTime.UtcNow;
    private double _speed = 1.0;

    public double Speed { get { lock (_gate) return _speed; } }

    public DateTime Now
    {
        get
        {
            lock (_gate)
                return _anchorSim + TimeSpan.FromTicks((long)((DateTime.UtcNow - _anchorReal).Ticks * _speed));
        }
    }

    public void SetSpeed(double speed)
    {
        lock (_gate)
        {
            var now = _anchorSim + TimeSpan.FromTicks((long)((DateTime.UtcNow - _anchorReal).Ticks * _speed));
            _anchorSim = now;
            _anchorReal = DateTime.UtcNow;
            _speed = speed;
        }
    }
}
