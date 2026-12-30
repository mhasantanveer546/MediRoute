using System.Text.Json;
using MediRoute.Engine.Benchmarks;
using Microsoft.Extensions.Logging;

namespace MediRoute.Services;

/// <summary>DASH-02: runs the benchmark and impact comparison on the loaded map and keeps the last result (also saved to a file, so it survives a restart).</summary>
public interface IBenchmarkService
{
    BenchmarkReport? Last { get; }
    bool IsRunning { get; }
    Task<BenchmarkReport> RunAsync(int seed);
}

public sealed class BenchmarkService : IBenchmarkService
{
    private readonly EngineState _engine;
    private readonly SimulationSettings _settings;
    private readonly ILogger<BenchmarkService> _log;
    private readonly string _file;
    private readonly SemaphoreSlim _running = new(1, 1);
    private volatile BenchmarkReport? _last;

    public BenchmarkService(EngineState engine, SimulationSettings settings, string dataDirectory, ILogger<BenchmarkService> log)
    {
        _engine = engine;
        _settings = settings;
        _log = log;
        _file = Path.Combine(dataDirectory, "benchmark-results.json");
        try
        {
            if (File.Exists(_file)) _last = JsonSerializer.Deserialize<BenchmarkReport>(File.ReadAllText(_file));
        }
        catch (Exception ex) { _log.LogWarning(ex, "Ignoring an unreadable saved benchmark result."); }
    }

    public BenchmarkReport? Last => _last;
    public bool IsRunning => _running.CurrentCount == 0;

    public async Task<BenchmarkReport> RunAsync(int seed)
    {
        if (!await _running.WaitAsync(0)) throw new InvalidOperationException("A benchmark run is already in progress. Wait for it to finish.");
        try
        {
            var options = new BenchmarkSuite.Options(Seed: seed, SpeedMetersPerSecond: _settings.VehicleSpeedMetersPerSecond);
            // the algorithms only read the graph, so this is safe while the site is in use; it runs off the request thread
            var report = await Task.Run(() => BenchmarkSuite.Run(_engine.Graph, options));
            _last = report;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
                await File.WriteAllTextAsync(_file, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception ex) { _log.LogWarning(ex, "Could not save the benchmark result to {File}.", _file); }
            return report;
        }
        finally { _running.Release(); }
    }
}
