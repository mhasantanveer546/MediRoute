namespace MediRoute.Engine.StateMachines;

/// <summary>ORD-02, DISP-03, EMG-05: generic state machine that only allows registered (legal) transitions.</summary>
public sealed class StateMachine<TState> where TState : struct, Enum
{
    private readonly Dictionary<TState, HashSet<TState>> _allowed = new();

    public StateMachine<TState> Allow(TState from, params TState[] to)
    {
        if (!_allowed.TryGetValue(from, out var set))
            _allowed[from] = set = new HashSet<TState>();
        foreach (var t in to) set.Add(t);
        return this;
    }

    public bool CanTransition(TState from, TState to)
        => _allowed.TryGetValue(from, out var set) && set.Contains(to);

    /// <summary>Legal next states in enum order (stable, so buttons always appear in the same order).</summary>
    public IReadOnlyList<TState> NextStates(TState from)
        => _allowed.TryGetValue(from, out var set)
            ? set.OrderBy(s => Convert.ToInt32(s)).ToList()
            : Array.Empty<TState>();

    /// <summary>Throws InvalidOperationException with a readable message when the transition is not legal.</summary>
    public void EnsureCanTransition(TState from, TState to)
    {
        if (!CanTransition(from, to))
            throw new InvalidOperationException($"A transition from {from} to {to} is not allowed.");
    }
}
