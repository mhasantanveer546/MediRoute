using MediRoute.Services;

namespace MediRoute.Tests;

public class AuditTests
{
    [Fact]
    public async Task RecentAuditEntries_AreNewestFirst_AndSearchable()
    {
        using var h = new ServiceHarness();
        using var scope = h.NewScope();
        var audit = new AuditService(scope.Db, h.Clock);

        await audit.LogAsync("admin", "Medicine added", "Paracetamol");
        await audit.LogAsync("dispatcher", "Dispatch riders", "2 orders");

        var all = await audit.GetRecentAsync();
        Assert.Equal(2, all.Count);
        Assert.Equal("Dispatch riders", all[0].Action);

        var filtered = await audit.GetRecentAsync("para");
        Assert.Single(filtered);
        Assert.Equal("Paracetamol", filtered[0].Target);
    }

    [Fact]
    public async Task Dashboard_ReturnsSevenDailyActivityBuckets()
    {
        using var h = new ServiceHarness();
        using var scope = h.NewScope();
        var dashboard = new DashboardService(scope.Db, h.Clock);

        var result = await dashboard.GetAsync();

        Assert.Equal(7, result.WeeklyActivity.Count);
        Assert.Equal(h.Clock.Now.Date.AddDays(-6), result.WeeklyActivity[0].Date);
        Assert.Equal(h.Clock.Now.Date, result.WeeklyActivity[^1].Date);
    }

    [Fact]
    public async Task RecentAuditEntries_ClampsRequestedLimit()
    {
        using var h = new ServiceHarness();
        using var scope = h.NewScope();
        var audit = new AuditService(scope.Db, h.Clock);
        for (var i = 0; i < 3; i++) await audit.LogAsync("admin", "Test", $"Entry {i}");

        var result = await audit.GetRecentAsync(take: 1_000_000);
        Assert.Equal(3, result.Count);
    }
}
