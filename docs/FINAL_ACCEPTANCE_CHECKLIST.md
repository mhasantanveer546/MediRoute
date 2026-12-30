# Final Acceptance Checklist

This checklist distinguishes source presence from verified runtime behaviour. Mark an item complete only after running it on the target Windows machine.

## Build and test
- [ ] .NET 9 SDK installed (`dotnet --version`).
- [ ] `dotnet restore MediRoute.sln` succeeds.
- [ ] `dotnet build MediRoute.sln -c Release` succeeds with no errors.
- [ ] `dotnet test MediRoute.sln -c Release` passes.
- [ ] Web application starts and home page loads.
- [ ] Login, logout, role checks and customer registration work.

## Proposal functional coverage
- [ ] Authentication & Users (3 features).
- [ ] Emergency Reporting (4 features).
- [ ] Map & Road Network (6 features).
- [ ] First Aid (1 feature).
- [ ] Routing Engine (6 features).
- [ ] Emergency Dispatch (4 features).
- [ ] Spatial Search (3 features).
- [ ] Dashboard (2 features).
- [ ] Catalog & Inventory (3 features).
- [ ] Data & Utilities (3 features).
- [ ] Orders (3 features).
- [ ] Delivery & Riders (5 features).

## DSA verification
- [ ] Adjacency-list graph and BFS/DFS connectivity checks.
- [ ] Dijkstra route correctness and no-route handling.
- [ ] A* route cost equals Dijkstra on tested graphs.
- [ ] KD-tree nearest/k-nearest results match brute force.
- [ ] Custom min-heap ordering and edge cases.
- [ ] Trie autocomplete and empty-prefix behaviour.
- [ ] LRU eviction order and capacity edge cases.
- [ ] Merge sort and quick sort correctness.
- [ ] Held-Karp tour cost is no worse than 2-opt, and 2-opt no worse than NN, on the test fixtures.
- [ ] Benchmark page executes and reports measurements on target hardware.

## UI / integration
- [ ] Map loads with local assets and supports location selection.
- [ ] UI works at desktop width and phone width.
- [ ] Emergency flow is usable without login.
- [ ] Customer order and stock reservation work end-to-end.
- [ ] Dispatcher assignment and rider trip work end-to-end.
- [ ] Road blocking triggers route recalculation.
- [ ] Dashboard and audit viewer show persisted data.

## Deployment/security caveats
- [ ] Replace demo credentials before any public deployment.
- [ ] Store database secrets outside committed files.
- [ ] Add and apply EF Core migrations before using a persistent PostgreSQL deployment.
- [ ] Configure HTTPS and secure cookie policy before public deployment.
- [ ] Document measured performance and actual test results; do not report unmeasured targets as passed.

## Current preparation-environment limitation
The preparation environment used to package this master copy does not have the .NET SDK installed. Therefore, no new `dotnet restore`, `dotnet build`, `dotnet test`, or live browser run was possible during this packaging step. The existing xUnit source tests are included, but they must be executed on a machine with .NET 9 before submission.
