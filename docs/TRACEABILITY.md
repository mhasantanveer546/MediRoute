# Traceability: requirement to implementation to verification

Current source-code traceability status (automated execution still required). "Auto" = automated test in `MediRoute.Tests`; "Manual" = step in README section 3.2.

| ID | Pri | Status | Implemented in | Verified by |
|---|---|---|---|---|
| AUTH-01..03 | P0 | Built | `AccountController`, `Rules` | `RulesTests`, Manual 5 |
| MAP-01 | P0 | Built | `Engine/Graphs/Graph.cs` | Auto `GraphTests` |
| MAP-02 | P0 | Built | `GraphLoader` (repair/skip), `GraphValidator`, `Graph.ConnectedComponents` (BFS), startup log, `SeedData.FindProblems` | Auto `GraphTests` |
| MAP-03 | P0 | Built | `wwwroot/js/map.js`, `_Map.cshtml` | Manual 1, 12 |
| MAP-04 | P0 | Built | `Engine/Spatial/KdTree.cs`, `RoadSnapper`, `/api/map/snap` | Auto `SpatialTests`, Manual 1 |
| MAP-05 | P0 | Built | `Graph` edge state, `RoadService`, `Admin/Roads` view, `/api/map/edges/{id}/state` | Auto `RoutingTests`, `ServiceTests`, Manual 9 |
| MAP-06 | P0 | Built | `RoutePlayback`, `ActiveRouteStore`, `VehicleService`, `map.js trackVehicles` | Auto `PlaybackTests`, `ServiceTests`, Manual 3, 7, 8 |
| MAP-07 | P0 | Built | mask + dashed outline in `map.js`, `maxBounds` | Manual 1 |
| MAP-08 | P0 | Built | `tools/prepare_osm.py` | README section 2 |
| MAP-09 | P1 | Built | clustered GeoJSON POI source in `wwwroot/js/map.js` | Manual 13 |
| ROUTE-01 | P0 | Built | `Engine/Routing/DijkstraRouter.cs`, `Collections/MinHeap.cs` | Auto `RoutingTests` |
| ROUTE-02 | P0 | Built | `AStarRouter.cs` | Auto `RoutingTests` |
| ROUTE-03 | P0 | Built | `RouteResult`, `RouteGeometry` | Auto `RoutingTests` |
| ROUTE-04 | P0 | Built | `RoadService`, `RoutePlanning` | Auto `ServiceTests`, Manual 9 |
| ROUTE-05 | P0 | Built | all routers return `NoRoute` | Auto `RoutingTests` |
| ROUTE-06 | P1 | Built | `LruCache`, `CachedRouter` | Auto `CollectionTests`, `RoutingTests` |
| SPATIAL-01 | P0 | Built | `SpatialQueries.NearestByRoad` | Auto `SpatialTests` |
| SPATIAL-02 | P0 | Built | `KdTree.KNearestXY` (heap of size k) | Auto `SpatialTests` |
| SPATIAL-03 | P0 | Built | `KdTree.NearestFirstXY`, `DispatchService.ChooseHospitalAsync` | Auto `SpatialTests`, `ServiceTests` |
| INV-01 | P0 | Built | `InventoryService`, `AdminController` | Manual 10 |
| INV-02 | P0 | Built | `Engine/Collections/Trie.cs`, `InventoryIndex`, `/Customer/Suggest` | Auto `CollectionTests`, `ServiceTests` |
| INV-03 | P0 | Built | `MergeSort`, `QuickSort` in `InventoryService` | Auto `SortTests`, `ServiceTests` |
| INV-04 | P0 | Built | FEFO `MinHeap` in `OrderService` + conditional update | Auto `ServiceTests` |
| INV-05 | P0 | Built | `InventoryIndex` batch-number hash index | Auto `ServiceTests`, Manual 10 |
| ORD-01 | P0 | Built | `OrderService.PlaceOrderAsync` | Auto `ServiceTests` |
| ORD-02 | P0 | Built | `Transitions` (engine `StateMachine`), tracking map | Auto `ServiceTests`, `TransitionTests`, Manual 8 |
| ORD-03 | P0 | Built | `MinHeap` queue in `DeliveryService` | Auto `ServiceTests` |
| DEL-01 | P0 | Built | `DeliveryService.DispatchAsync` | Auto `ServiceTests` |
| DEL-02 | P0 | Built | `NearestNeighborTour`, `DistanceMatrix`, `TourPlanner` | Auto `TourTests` |
| DEL-03 | P0 | Built | `RiderController`, `Rider/Index` | Manual 7 |
| DEL-04 | P0 | Built | `TwoOptImprover` | Auto `TourTests` |
| DEL-05 | P1 | Built | `HeldKarpSolver` (up to 12 stops) | Auto `TourTests` |
| EMG-01..05 | P0 | Built | `EmergencyController`, `EmergencyService`, `Emergency/Index` | Auto `ServiceTests`, Manual 1, 2 |
| AID-01 | P1 | Built | first-aid guide in `Emergency/Index.cshtml` (cited source, disclaimer) | Manual 1 |
| DISP-01 | P0 | Built | `MinHeap` queue in `DispatchService` | Manual 3 |
| DISP-02 | P0 | Built | `DijkstraRouter.FindNearest` | Auto `ServiceTests`, `RoutingTests` |
| DISP-03 | P0 | Built | `DispatchService.AdvanceAsync` | Auto `ServiceTests` |
| DISP-04 | P0 | Built | `ChooseHospitalAsync`, warning when all full | Auto `ServiceTests` |
| DASH-01 | P0 | Built | `DashboardService`, `Admin/Index`, `Dispatcher/Index`, seven-day activity chart | Auto `AuditTests`, Manual 3 |
| DASH-02 | P0 | Built | `Engine/Benchmarks`, `BenchmarkService`, `Admin/Benchmarks` | Auto `BenchmarkTests`, Manual 11 |
| DATA-01 | P0 | Built | EF Core, SQLite or SQL Server | Auto `ServiceTests` |
| DATA-02 | P0 | Built | `Rules`, anti-forgery, rate limits, error pages | `RulesTests` |
| DATA-03 | P0 | Built | `SeedData`, `DemoDataService`, Admin reset | Auto `ServiceTests` |
| DATA-04 | P0 | Built | `AuditService`, `StatusHistory`, `Admin/Audit` | Auto `AuditTests`, Manual 14 |
| DATA-05 | P0 | Built | `MediRouteDbContext` constraints | Auto `ServiceTests` |
| UI-01..03, DEP-01 | P0 | Built | views, `site.css`, README section 4 | Manual 12 |

Still outstanding: survey/evidence documents, UML set and user manual (documentation deliverables of PRD section 15).
