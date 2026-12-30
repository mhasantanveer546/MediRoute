using MediRoute.Engine.Graphs;
using MediRoute.Engine.Routing;
using MediRoute.Services;
using MediRoute.Services.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using IRouter = MediRoute.Engine.Routing.IRouter;

namespace MediRoute.Tests;

/// <summary>
/// Integration-test fixture: a real SQLite file in a temp folder, the real demo map, and the real services wired the way Program.cs wires them.
/// Singletons (graph, indexes, clock) are shared; <see cref="NewScope"/> gives a fresh DbContext and services, like one web request.
/// </summary>
public sealed class ServiceHarness : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mediroute-tests-" + Guid.NewGuid().ToString("N"));
    private readonly DbContextOptions<MediRouteDbContext> _options;

    public EngineState Engine { get; }
    public SpatialContext Spatial { get; }
    public InventoryIndex Index { get; } = new();
    public ISimulationClock Clock { get; } = new SimulationClock();
    public SimulationSettings Settings { get; } = new(8.0, 5, "Auto");
    public IRouter Router { get; }
    public DijkstraRouter Finder { get; }

    public ServiceHarness()
    {
        Directory.CreateDirectory(_dir);
        var data = Path.Combine(AppContext.BaseDirectory, "Data");
        Engine = new EngineState(GraphLoader.LoadFromFiles(Path.Combine(data, "nodes.json"), Path.Combine(data, "edges.json")));
        Spatial = new SpatialContext(Engine.Graph);
        Router = new CachedRouter(new AStarRouter(Settings.VehicleSpeedMetersPerSecond), 256);
        Finder = new DijkstraRouter(Settings.VehicleSpeedMetersPerSecond);

        _options = new DbContextOptionsBuilder<MediRouteDbContext>().UseSqlite("Data Source=" + Path.Combine(_dir, "test.db")).Options;
        using var db = new MediRouteDbContext(_options);
        db.Database.EnsureCreated();
        SeedData.Run(db, Engine.Graph, Settings.RiderCapacity);
    }

    public Scope NewScope() => new(this, new MediRouteDbContext(_options));

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_dir, true); } catch (IOException) { /* temp folder: the OS cleans it up */ }
    }

    public sealed class Scope : IDisposable
    {
        public MediRouteDbContext Db { get; }
        public IActiveRouteStore Routes { get; }
        public IOrderService Orders { get; }
        public IInventoryService Inventory { get; }
        public IDispatchService Dispatch { get; }
        public IEmergencyService Emergency { get; }
        public IDeliveryService Delivery { get; }
        public IRoadService Roads { get; }
        public IDemoDataService Demo { get; }
        public IVehicleService Vehicles { get; }

        public Scope(ServiceHarness h, MediRouteDbContext db)
        {
            Db = db;
            var audit = new AuditService(db, h.Clock);
            Routes = new ActiveRouteStore(db, h.Engine, h.Clock, h.Settings);
            Orders = new OrderService(db, h.Engine, h.Clock, h.Index, Routes, NullLogger<OrderService>.Instance);
            Inventory = new InventoryService(db, h.Clock, h.Index);
            Dispatch = new DispatchService(db, h.Engine, h.Router, h.Finder, h.Clock, h.Spatial, Routes, NullLogger<DispatchService>.Instance);
            Emergency = new EmergencyService(db, h.Engine, Dispatch, h.Clock, NullLogger<EmergencyService>.Instance);
            Delivery = new DeliveryService(db, h.Engine, h.Router, h.Finder, Orders, h.Clock, Routes, h.Settings, NullLogger<DeliveryService>.Instance);
            Roads = new RoadService(db, h.Engine, h.Router, Routes, audit, NullLogger<RoadService>.Instance);
            Demo = new DemoDataService(db, h.Engine, h.Index, h.Clock, h.Settings, audit, NullLogger<DemoDataService>.Instance);
            Vehicles = new VehicleService(db, Routes, h.Clock, h.Engine);
        }

        public void Dispose() => Db.Dispose();
    }

    // ---- helpers shared by the tests ----

    public int CustomerId() { using var s = NewScope(); return s.Db.Users.First(u => u.Role == Roles.Customer).Id; }
    /// <summary>Extra customer accounts, because one customer may have at most 5 active orders.</summary>
    public List<int> CreateCustomers(int count)
    {
        using var s = NewScope();
        var users = Enumerable.Range(0, count).Select(i => new User
        {
            Name = "Test Customer " + i, Phone = $"0399{i:D7}", Role = Roles.Customer, PasswordHash = "x", IsActive = true
        }).ToList();
        s.Db.Users.AddRange(users);
        s.Db.SaveChanges();
        return users.Select(u => u.Id).ToList();
    }

    public int RiderUserId() { using var s = NewScope(); return s.Db.Users.First(u => u.Role == Roles.Rider).Id; }

    /// <summary>A junction node that is not a hospital, station or warehouse, so it is a valid delivery point and incident location.</summary>
    public int Junction(int skip = 0) => Engine.Graph.Nodes.Where(n => n.Type == NodeType.Junction).OrderBy(n => n.Id).Skip(skip).First().Id;
}
