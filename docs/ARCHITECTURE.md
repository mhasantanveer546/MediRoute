# MediRoute Architecture

## Layer responsibilities

| Project | Responsibility | Dependency rule |
|---|---|---|
| `MediRoute.Engine` | Graph, graph loading/validation, Dijkstra, A*, KD-tree, heap, trie, LRU, sorting, TSP, state machine, benchmark/reference algorithms | Must remain independent of ASP.NET Core and EF Core |
| `MediRoute.Services` | Domain entities, EF Core context, persistence, inventory/order/emergency/dispatch/delivery/road/dashboard/audit services | References Engine; does not depend on MVC views |
| `MediRoute.Web` | ASP.NET Core MVC controllers, Razor views, JSON endpoints, authentication, map UI and static assets | References Engine and Services |
| `MediRoute.Tests` | xUnit tests for algorithms, services, state transitions and invariants | References Engine and Services |

## Main flows

### Emergency dispatch

```mermaid
sequenceDiagram
    actor Guest
    participant UI as Emergency page
    participant API as EmergencyController
    participant S as EmergencyService / DispatchService
    participant G as Engine graph + Dijkstra + KD-tree
    participant DB as EF Core database
    Guest->>UI: Select map location, type and severity
    UI->>API: Submit emergency
    API->>S: Create incident
    S->>G: Snap location / find nearest available ambulance
    S->>DB: Persist incident and assignment
    S-->>UI: Ambulance, route, ETA and first-aid guide
```

### Medicine ordering and delivery

```mermaid
sequenceDiagram
    actor Customer
    participant UI as Customer page
    participant API as CustomerController
    participant S as InventoryService / OrderService
    participant DB as EF Core database
    participant D as DeliveryService
    participant E as Engine algorithms
    Customer->>UI: Search and submit order
    UI->>API: Place order
    API->>S: Validate stock and reserve batches
    S->>DB: Persist order, items and allocations
    API-->>UI: Order confirmation
    D->>DB: Load waiting orders and riders
    D->>E: Priority queue, shortest paths and tour optimization
    D->>DB: Persist rider assignment and route
```

## Algorithm inventory

- Graph representation: adjacency lists; connectivity traversal: BFS/DFS.
- Shortest path: custom binary min-heap + Dijkstra; A* uses an admissible geographic heuristic.
- Spatial search: KD-tree, nearest and k-nearest queries; brute-force reference index for tests.
- String search: Trie autocomplete.
- Caching: LRU cache built from a hash map and linked ordering structure.
- Sorting: custom merge sort and quick sort.
- Delivery tour: Nearest Neighbor, 2-opt and Held-Karp (bounded by stop count).
- Lifecycle: state machine and strategy selection for order/dispatch transitions.

## Shared state and persistence

The graph topology is loaded from immutable JSON at startup. Mutable road state and business records are stored through EF Core. In-memory singleton engine state and indexes are protected by the service-level write gate where coordinated mutation is required. Algorithms should not issue database queries in their hot path.

## Known architecture decisions / proposal deviations

1. The current map renderer is MapLibre GL JS with local PMTiles and local fonts. The proposal text names a vanilla JS HTML5 Canvas map component. The current map remains interactive and locally hosted, but this is a documented implementation deviation.
2. The checked-in graph has 4,563 nodes and 6,635 edges, larger than the proposal's 150–300 node target. Performance claims must be measured on the stated target size and the full graph separately.
3. SQLite is the default local demo provider; PostgreSQL/Npgsql and SQL Server are configured alternatives. Schema initialization currently uses `EnsureCreated()` rather than committed EF migrations.
4. UI polling is used for vehicle/incident updates; there is no SignalR or push infrastructure.
