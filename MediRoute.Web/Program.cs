using System.Threading.RateLimiting;
using MediRoute.Engine.Graphs;
using MediRoute.Engine.Reference;
using MediRoute.Engine.Routing;
using MediRoute.Engine.Spatial;
using MediRoute.Services;
using MediRoute.Services.Data;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using IRouter = MediRoute.Engine.Routing.IRouter;   // the web framework also has an IRouter
using INearestFinder = MediRoute.Engine.Routing.INearestFinder;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();
builder.Services.AddProblemDetails();

// AUTH-01 / AUTH-02: cookie authentication, role-based access, sensible cookie settings.
builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.LoginPath = "/Account/Login";
        o.AccessDeniedPath = "/Account/Denied";
        o.Cookie.Name = "MediRoute.Auth";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Lax;
        o.ExpireTimeSpan = TimeSpan.FromHours(8);
        o.SlidingExpiration = true;
    });
builder.Services.AddAuthorization();
builder.Services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();

// DATA-02: rate limits per client address (stops spam on the anonymous emergency endpoint and password guessing).
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("emergency", http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 6, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    o.AddPolicy("login", http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});

// DATA-01: EF Core. SQLite is the zero-setup local demo provider; PostgreSQL/Neon is supported for the proposal deployment.
var databaseProvider = (builder.Configuration["Database:Provider"] ?? "Sqlite").Trim();
var connectionName = databaseProvider.ToLowerInvariant() switch
{
    "sqlite" => "Sqlite",
    "sqlserver" => "SqlServer",
    "postgres" or "postgresql" or "npgsql" => "Postgres",
    _ => throw new InvalidOperationException($"Unsupported Database:Provider '{databaseProvider}'. Use Sqlite, SqlServer or Postgres.")
};
var connectionString = builder.Configuration.GetConnectionString(connectionName)
    ?? throw new InvalidOperationException($"Missing ConnectionStrings:{connectionName} for the selected database provider.");
if (connectionName == "Sqlite")
{
    // Keep the SQLite file next to the web project instead of wherever the process was started.
    var sb = new SqliteConnectionStringBuilder(connectionString);
    sb.DataSource = Path.GetFullPath(sb.DataSource, builder.Environment.ContentRootPath);
    connectionString = sb.ToString();
}
builder.Services.AddDbContext<MediRouteDbContext>(o =>
{
    switch (connectionName)
    {
        case "SqlServer": o.UseSqlServer(connectionString); break;
        case "Postgres": o.UseNpgsql(connectionString); break;
        default: o.UseSqlite(connectionString); break;
    }
});

// A1 / A5: the graph is loaded once at startup and kept in memory (topology is immutable).
// Data/*.json is copied next to the binaries by the project file. Bad rows are repaired or skipped and reported, never fatal.
GraphLoadReport? loadReport = null;
builder.Services.AddSingleton(_ =>
{
    var dir = Path.Combine(AppContext.BaseDirectory, "Data");
    var (graph, report) = GraphLoader.LoadFilesWithReport(Path.Combine(dir, "nodes.json"), Path.Combine(dir, "edges.json"));
    loadReport = report;
    return new EngineState(graph);
});
builder.Services.AddSingleton<ISimulationClock, SimulationClock>();

var vehicleSpeed = builder.Configuration.GetValue("Simulation:VehicleSpeedMetersPerSecond", 8.0);
var simulation = new SimulationSettings(
    vehicleSpeed,
    builder.Configuration.GetValue("Simulation:RiderCapacity", 5),
    builder.Configuration["Simulation:TourStrategy"]);
builder.Services.AddSingleton(simulation);
builder.Services.AddSingleton(sp => new SpatialContext(sp.GetRequiredService<EngineState>().Graph));
builder.Services.AddSingleton<InventoryIndex>();

// Algorithms (A-6, A-16). The team's own implementations are the default. If one ever misbehaves on demo day, set
// "Algorithms:UseReference": true in appsettings.json and restart: the temporary reference versions take over, same results.
var useReference = builder.Configuration.GetValue("Algorithms:UseReference", false);
if (useReference)
{
    builder.Services.AddSingleton(new ReferenceRouter(vehicleSpeed));
    builder.Services.AddSingleton<IRouter>(sp => sp.GetRequiredService<ReferenceRouter>());
    builder.Services.AddSingleton<INearestFinder>(sp => sp.GetRequiredService<ReferenceRouter>());
}
else
{
    builder.Services.AddSingleton(new DijkstraRouter(vehicleSpeed));
    builder.Services.AddSingleton<INearestFinder>(sp => sp.GetRequiredService<DijkstraRouter>());
    builder.Services.AddSingleton<IRouter>(_ => new CachedRouter(new AStarRouter(vehicleSpeed), 1024));   // ROUTE-06: LRU route cache over A*
}
builder.Services.AddSingleton<ISpatialIndex>(sp => sp.GetRequiredService<SpatialContext>().All);

var dataDirectory = Path.Combine(builder.Environment.ContentRootPath, "App_Data");
builder.Services.AddSingleton<IBenchmarkService>(sp => new BenchmarkService(
    sp.GetRequiredService<EngineState>(), simulation, dataDirectory, sp.GetRequiredService<ILogger<BenchmarkService>>()));

builder.Services.AddScoped<IAuditService, AuditService>();
builder.Services.AddScoped<IActiveRouteStore, ActiveRouteStore>();
builder.Services.AddScoped<IVehicleService, VehicleService>();
builder.Services.AddScoped<IRoadService, RoadService>();
builder.Services.AddScoped<IDemoDataService, DemoDataService>();
builder.Services.AddScoped<IEmergencyService, EmergencyService>();
builder.Services.AddScoped<IDispatchService, DispatchService>();
builder.Services.AddScoped<IInventoryService, InventoryService>();
builder.Services.AddScoped<IOrderService, OrderService>();
builder.Services.AddScoped<IDeliveryService, DeliveryService>();
builder.Services.AddScoped<IDashboardService, DashboardService>();

var app = builder.Build();

if (connectionName == "Sqlite")
    app.Logger.LogInformation("Database provider: SQLite, file {File}", new SqliteConnectionStringBuilder(connectionString).DataSource);
else
    app.Logger.LogInformation("Database provider: {Provider}", connectionName);

// Startup: creates the database/tables if missing, seeds demo data, checks the map (MAP-02) and restores saved road state (MAP-05).
// (EF migrations can replace EnsureCreated later; see the README.)
using (var scope = app.Services.CreateScope())
{
    try
    {
        var db = scope.ServiceProvider.GetRequiredService<MediRouteDbContext>();
        var graph = scope.ServiceProvider.GetRequiredService<EngineState>().Graph;

        if (loadReport is not null)
            foreach (var w in loadReport.Warnings.Take(20)) app.Logger.LogWarning("Map: {Warning}", w);
        var validation = GraphValidator.Validate(graph);
        app.Logger.LogInformation("Map loaded: {Nodes} nodes, {Edges} edges, {Components} connected part(s).",
            validation.NodeCount, validation.EdgeCount, validation.ComponentCount);
        if (validation.IsolatedNodeIds.Count > 0)
            app.Logger.LogWarning("{Count} node(s) are not connected to the main road network (first ids: {Ids}).",
                validation.IsolatedNodeIds.Count, string.Join(", ", validation.IsolatedNodeIds.Take(10)));

        db.Database.EnsureCreated();
        SeedData.Run(db, graph, simulation.RiderCapacity);
        await scope.ServiceProvider.GetRequiredService<IRoadService>().LoadFromDatabaseAsync();

        var problems = SeedData.FindProblems(db, graph);
        if (problems.Count > 0)
            app.Logger.LogWarning(
                "The database refers to map locations that are not in the loaded map ({Problems}). The map was probably replaced. " +
                "Delete the database (SQLite: mediroute.db) and restart.", string.Join(", ", problems));
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "Could not create or seed the database. Check Database:Provider and the connection string in appsettings.json.");
        throw;
    }
}

// Basic security headers.
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    context.Response.Headers["Referrer-Policy"] = "same-origin";
    await next();
});

// DATA-02: unhandled errors show a friendly page (or ProblemDetails for /api), never a stack trace.
app.UseExceptionHandler("/Home/Error");
app.UseStatusCodePagesWithReExecute("/Home/Status", "?code={0}");

// Offline map files: .pmtiles (tiles) and .pbf (font glyphs) are unknown types for the static file middleware.
var contentTypes = new FileExtensionContentTypeProvider();
contentTypes.Mappings[".pmtiles"] = "application/octet-stream";
contentTypes.Mappings[".pbf"] = "application/x-protobuf";
app.UseStaticFiles(new StaticFileOptions { ContentTypeProvider = contentTypes });

app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
