# MediRoute (.NET 9)

Pharmaceutical delivery and emergency-response routing on one self-implemented routing engine.
This is the **first complete system**: every P0 requirement of PRD v6.0 works end to end with the team's own algorithms,
plus the optional P1 map pin clustering and audit-log viewer. New features are added one at a time on top of it (see "Adding the next feature").

- Self-implemented in `MediRoute.Engine`: graph, min-heap, Dijkstra, A*, KD-tree, trie, LRU cache, merge sort, quick sort,
  state machines, nearest-neighbour, 2-opt and Held-Karp tours, vehicle playback, benchmark suite.
- Every algorithm has a temporary **reference** implementation (`Engine/Reference`) used as the test oracle.
  If an algorithm ever misbehaves on demo day, set `"Algorithms": { "UseReference": true }` in `appsettings.json` and restart.
- Requirement-by-requirement status: [`docs/TRACEABILITY.md`](docs/TRACEABILITY.md).

---

## 1. Set up on a new device

You need: **.NET SDK 9** and the project folder. The default database is SQLite for a zero-setup local demo. PostgreSQL (including Neon) and SQL Server are also supported.

### 1.1 Install the .NET SDK

| System | How |
|---|---|
| Windows | Download "SDK 9.0.x" from https://dotnet.microsoft.com/download/dotnet/9.0 and run the installer. |
| macOS | Same page (installer), or `brew install --cask dotnet-sdk`. |
| Ubuntu / Debian | `sudo apt-get update && sudo apt-get install -y dotnet-sdk-9.0` (on older releases use Microsoft's package feed, see the download page). |

Check it: open a new terminal and run `dotnet --version`. It must print `9.x.x` (or a newer SDK; `global.json` accepts it).

### 1.2 Get the project and run it

```bash
# unzip MediRoute.zip (or `git clone` your repository), then:
cd MediRoute
dotnet restore          # first time only; needs internet once to download the NuGet packages
dotnet build
dotnet test             # runs all automated tests (see section 3)
cd MediRoute.Web
dotnet run              # open http://localhost:5080
```

Always run the web app from inside `MediRoute.Web`. On the first start it creates `mediroute.db`, seeds the demo data, and logs the map summary.
The first start logs the actual loaded graph size (the bundled data currently contains 4,563 nodes and 6,635 edges); the number of connected components is reported at startup.

Demo logins (username / password):

| Role | Username | Password |
|---|---|---|
| Admin | `admin` | `Admin@123` |
| Dispatcher | `dispatcher` | `Dispatch@123` |
| Rider | `rider1` | `Rider@123` |
| Customer | `customer` | `Customer@123` |

Guests need no login (Emergency button). Customers can also register (11-digit number starting with `03`). **Change the demo passwords before any outside demo.**

### 1.3 Reset to a clean state

- **In the app (recommended before every rehearsal):** log in as admin, Admin dashboard, "Demo data" section: type `RESET`, press the button.
  Orders, incidents, stock, fleet, hospital beds, blocked roads and vehicle routes go back to the seeded state. Accounts are kept.
- **Hard reset:** stop the app, delete `MediRoute.Web/mediroute.db`, start again. Do this after changing the database model or replacing the map files.

---

## 2. Use the real 8 km map (optional, needs internet once)

The repository ships a ready-to-run road graph (4,563 nodes and 6,635 edges) so the system runs immediately, with a plain background when offline tiles are unavailable. For the real offline map of your area
(about 12,000 nodes, real street names), do this once on any device with internet and then copy the three result files into the repository:

1. Python 3.10+ and `pip install osmnx`.
2. Choose the centre (right-click it in any map app to copy the latitude and longitude). An 8 km square is `--dist 4000`; it must contain at least 3 hospitals:
   ```bash
   python tools/prepare_osm.py --lat <LAT> --lon <LON> --dist 4000
   ```
   This writes `MediRoute.Web/Data/nodes.json` and `edges.json` and prints the exact tile command for the area.
3. Download the `pmtiles` command-line tool from https://github.com/protomaps/go-pmtiles/releases and run the printed command, for example:
   ```bash
   pmtiles extract https://build.protomaps.com/<YYYYMMDD>.pmtiles MediRoute.Web/wwwroot/map/area.pmtiles --bbox=<W>,<S>,<E>,<N>
   ```
   Pick a recent build date at https://maps.protomaps.com/builds/.
4. Delete `mediroute.db`, start the app again. Commit `nodes.json`, `edges.json` and `area.pmtiles` so every teammate and every device gets the same map.

If `area.pmtiles` is missing the app still works: plain background, roads from the graph, and a notice on screen.
After the real map is loaded, run Admin menu > Benchmarks to get the numbers on the 12,000-node graph.

---

## 3. Testing the project

### 3.1 Automated tests

```bash
dotnet test                                   # everything
dotnet test --filter "FullyQualifiedName~RoutingTests"   # one class
```

| Test class | What it proves |
|---|---|
| `RoutingTests` | Dijkstra equals Bellman-Ford and the reference; A* cost equals Dijkstra; blocked roads never used in either direction; congestion x3; unreachable / unknown / same node never crash; LRU route cache; multi-stop paths |
| `SpatialTests` | KD-tree nearest and k-nearest equal brute force; ties go to the lower id; lazy best-first search; taps over 600 m from a road are rejected; nearest hospital by road equals exhaustive search, also on a damaged map |
| `TourTests` | Valid tours; 2-opt never longer than nearest neighbour; Held-Karp never longer than 2-opt and equals brute force on 8 stops or fewer; unreachable stops never give NaN |
| `SortTests`, `CollectionTests`, `StateMachineTests` | Merge and quick sort equal the built-in sort (stable merge sort), min-heap order, trie prefix search, LRU eviction, legal transitions only |
| `GraphTests` | Loader repairs short edges and skips bad rows, validation, BFS connectivity, edge state, route geometry |
| `PlaybackTests` | Vehicle position along a route (curves, finished, bad input) |
| `BenchmarkTests` | The DASH-02 suite runs on a seeded map and every correctness check passes; same seed, same numbers |
| `AuditTests`, `RulesTests`, `TransitionTests` | Audit feed ordering/search, seven-day dashboard activity buckets, input rules and order/incident lifecycles |
| `ServiceTests` | **Integration** on a real SQLite file: seed and reset, FEFO and expired stock, stock never negative with 25 concurrent orders, cancel returns stock, recall tracing, priority batching, emergency assignment equals exhaustive search, waiting incidents, beds decrement and restore, road blocking re-routes vehicles and survives a restart |

### 3.2 Manual smoke test (10 minutes, one device)

Use two browser windows (or one normal and one private window) so two roles are logged in at once. Reset the demo data first (section 1.3).

| # | Do this | You should see |
|---|---|---|
| 1 | Open `/`, press **Emergency** (no login). Tap the map near a road, then tap **Cardiac / severity 3**. | Within a second: ambulance name, ETA and a route on the map; a first-aid guide appears; "Cancel (15 s)" works. Tapping far outside the area shows "more than 600 m from any mapped road". |
| 2 | Report two more emergencies until all ambulances are used, then one more. | The last shows "Waiting for unit". |
| 3 | Log in as `dispatcher`. Open the dashboard. | Incident queue ordered by severity then waiting time; vehicles (AMB) on the map; switch **1x / 5x / 10x** and watch them speed up. |
| 4 | Advance an incident: En route, On scene, Transporting, At hospital, Closed. | Hospital beds go down at pickup and are restored on close; closing an incident gives its unit to a waiting incident. |
| 5 | Log in as `customer`. Search `para` (autocomplete suggests names). Sort by price/expiry. Order two medicines, tap a delivery point, choose Urgent, place the order. | "My Orders" shows status Placed. |
| 6 | As `dispatcher` press **Dispatch waiting orders to a rider**. | Order becomes Assigned to the rider. |
| 7 | Log in as `rider1`. Open the rider page, **Start trip**. | Stops numbered in tour order, route drawn, a blue **R** vehicle moves. Mark a stop **Delivered** and another **Failed** (choose a reason). |
| 8 | As `customer`, My Orders while the trip runs. | Map with the rider moving, "about N min away"; status changes to Delivered/Failed. A failed or cancelled order returns its stock. |
| 9 | Log in as `admin`. Admin menu > **Roads**: click a road that an ambulance or the rider is using, press **Block**. | The road turns red and dashed; "N vehicle(s) re-routed"; the vehicle's route changes. Press **Open this road** to restore it. Restart the app: blocked roads are still blocked. |
| 10 | Admin menu > **Recall**: enter a batch number used by your order. | Lists the order, customer, status and whether stock was released. |
| 11 | Admin menu > **Benchmarks** > Run. | Five result sections, each with a green "passed" check. The same seed always gives the same scenarios. |
| 12 | Switch your device's Wi-Fi off and reload any page. | Everything including the map still loads (offline requirement). |
| 13 | Zoom the map out until several POIs are close together, then click a cluster. | A numbered cluster appears and expands when clicked; individual POIs show their names and types. |
| 14 | As admin, open **Audit log**, search for an action or user. | Recent actions are listed newest-first and the search filters user, action and target. |

### 3.3 What "never crash" means here

Unknown nodes, unreachable destinations, an empty or disconnected map, blocked roads, bad JSON rows, stale database rows that point at removed map nodes,
database errors during an order, failed vehicle-route updates and stock races are all handled without an unhandled exception.
Errors are shown as friendly messages; API errors are JSON problem details; no stack traces are shown. Unexpected server errors are logged and shown as a friendly 500 page.

---

## 4. Demo on several devices (phones, other laptops)

The laptop runs the server; other devices join over the same Wi-Fi or a phone hotspot. No internet is needed.

1. Find the laptop's address: Windows `ipconfig` (IPv4 Address), macOS/Linux `ip addr` or `ifconfig`, for example `192.168.1.20`.
2. Start the server listening on all addresses:
   ```bash
   cd MediRoute.Web
   dotnet run --urls "http://0.0.0.0:5080"
   ```
3. Allow it through the firewall (Windows: allow `dotnet` on private networks, or run PowerShell as admin:
   `New-NetFirewallRule -DisplayName MediRoute -Direction Inbound -Protocol TCP -LocalPort 5080 -Action Allow`).
4. On the phone open `http://192.168.1.20:5080`. A guest reports an emergency on the phone; the dispatcher sees it on the laptop within 10 seconds.

If a device cannot connect: check both are on the same network, "client isolation" is off on the router, and the IP did not change.
The cookie is only sent over HTTP on a private network; for anything public put the app behind HTTPS.

---

## 5. Configuration (`MediRoute.Web/appsettings.json`)

| Setting | Meaning |
|---|---|
| `Database:Provider` | `Sqlite` (default), `Postgres` (uses `ConnectionStrings:Postgres`; recommended for Neon), or `SqlServer` (uses `ConnectionStrings:SqlServer`). |
| `Simulation:VehicleSpeedMetersPerSecond` | Speed used for ETA and vehicle movement (default 8, about 29 km/h). |
| `Simulation:RiderCapacity` | Stops per rider trip for new riders (1 to 12; 12 is the Held-Karp limit). |
| `Simulation:TourStrategy` | `Auto` (nearest neighbour, then 2-opt, exact Held-Karp up to 12 stops), `AsReceived`, `NearestNeighbor`, `TwoOpt`, `HeldKarp`. |
| `Algorithms:UseReference` | `true` swaps in the temporary reference router (same answers). Emergency switch. |

For Neon, set `Database:Provider` to `Postgres` and supply `ConnectionStrings:Postgres` through user-secrets or the `ConnectionStrings__Postgres` environment variable. Keep credentials out of committed JSON. SQLite remains the default for offline local demonstrations.

---

## 6. How it fits together

```
MediRoute.Engine    no web, no database: graph, heaps, routing, KD-tree, trie, sorts, tours, playback, benchmarks, reference oracles
MediRoute.Services  EF Core entities, services (orders, inventory, delivery, dispatch, emergency, roads, vehicles), seed and reset
MediRoute.Web       ASP.NET Core MVC (Razor) + JSON APIs + MapLibre map (wwwroot)
MediRoute.Tests     xUnit: engine tests, rules, service integration tests
tools/prepare_osm.py  one-time map preparation
```

Important rules the code follows (PRD assumptions):

- **One gate (A5, A11):** operations that must not interleave (ambulance assignment, stock allocation, dispatch, road changes) take `EngineState.WriteGate`.
  Order of writes: validate in memory, commit the database transaction, then update memory; if memory update fails it is rebuilt from the database. The gate is **not re-entrant**: never call a gated method while holding it.
- **Server clock (A9):** vehicle positions are computed on the server from the simulation clock and the saved route (`active_routes`). The browser only animates between polls.
- **Edge state (A10):** blocked and congested apply to both directions at once; congestion multiplies the length by 3, blocking removes the road.
- **Distance rule (A3):** edge length is never shorter than the straight line, so A* and the KD-tree stopping rule are exact. The loader repairs short edges and logs it.
- **Database is the source of truth.** Algorithms never query it.

### Adding the next feature

1. Pick an outstanding requirement or verification item from `docs/TRACEABILITY.md`.
2. Create a branch named after the ID. Write the test first (engine logic goes in `MediRoute.Engine` with a test beside it).
3. Add the service method behind the existing interface, the controller action, the view. Run `dotnet test`.
4. Update the status in `docs/TRACEABILITY.md`.

## 7. Known limits and decisions

- POI pin clustering (MAP-09, P1) is implemented with MapLibre clustered GeoJSON layers. It is an optional enhancement and does not change the proposal's 43-feature baseline.
- The admin audit-log viewer (DATA-04) displays recent events and supports searching by user, action and target.
- The 600 m tap rule measures the distance to the real road shape using the nearest junctions' roads, not to every road in the map: exact in practice, an approximation for very long edges.
- A vehicle caught on a road that is blocked, with no alternative path, keeps its old route and the road change reports "no alternative" (tell the dispatcher).
- Re-routing starts from the last junction the vehicle passed (the server-computed current node).
- The animation uses constant speed along the road; congestion affects route choice and ETA.
- The reset keeps user accounts, so customers' own orders are deleted but their logins stay.
- EF migrations are not used yet: tables are created with `EnsureCreated`. Delete the local SQLite database when the model changes. Before a persistent/shared PostgreSQL deployment, create and commit EF migrations, then replace `EnsureCreated()` with `db.Database.Migrate()` in `Program.cs`.
- Licences for bundled files: `wwwroot/lib/maplibre/LICENSE.txt` and `wwwroot/map/fonts/OFL.txt`. Map data: OpenStreetMap contributors (ODbL), tiles by Protomaps.

## 8. Troubleshooting

| Problem | Fix |
|---|---|
| `dotnet` is not recognised | Close and reopen the terminal after installing the SDK. |
| `dotnet restore` fails | It needs internet once for NuGet packages. Check the proxy/firewall, then retry. |
| "No SDK found for net9" | Install SDK 9 (section 1.1). |
| Port 5080 in use | `dotnet run --urls "http://localhost:5090"`. |
| Page says the map files are missing | `MediRoute.Web/Data/nodes.json` and `edges.json` must exist (they are in the repository). |
| Plain background instead of streets | `wwwroot/map/area.pmtiles` is missing: section 2. |
| Strange data after replacing the map | Delete `mediroute.db` (the app logs a warning about nodes missing from the map). |
| Login says account locked | Five wrong passwords lock an account for 5 minutes. |
| An algorithm looks wrong on demo day | Set `Algorithms:UseReference` to `true`, restart, report the bug. |
| Phone cannot open the page | Section 4 (listen on `0.0.0.0`, firewall, same network). |
