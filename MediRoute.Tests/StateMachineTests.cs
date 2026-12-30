using MediRoute.Engine.StateMachines;

namespace MediRoute.Tests;

public class StateMachineTests
{
    private enum S { A, B, C, D }

    [Fact]
    public void OnlyRegisteredTransitionsAreLegal()
    {
        var sm = new StateMachine<S>().Allow(S.A, S.B, S.C).Allow(S.B, S.D);
        Assert.True(sm.CanTransition(S.A, S.B));
        Assert.True(sm.CanTransition(S.B, S.D));
        Assert.False(sm.CanTransition(S.B, S.A));
        Assert.False(sm.CanTransition(S.D, S.A));
        Assert.False(sm.CanTransition(S.C, S.C));
    }

    [Fact]
    public void NextStates_AreInEnumOrder_AndEnsureThrowsWhenIllegal()
    {
        var sm = new StateMachine<S>().Allow(S.A, S.C, S.B);
        Assert.Equal(new[] { S.B, S.C }, sm.NextStates(S.A));
        Assert.Empty(sm.NextStates(S.D));
        Assert.Throws<InvalidOperationException>(() => sm.EnsureCanTransition(S.B, S.A));
    }
}
