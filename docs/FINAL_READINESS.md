# MediRoute final readiness notes

## Changes completed in this refinement

- Added MapLibre POI clustering. Cluster markers expand on click; individual POIs show their name and type.
- Completed the admin audit-log viewer with bounded recent results and search by user, action, or target.
- Added a seven-day order/incident activity chart to the operations dashboard.
- Added an optional PostgreSQL/Npgsql provider so the data layer can connect to PostgreSQL/Neon. SQLite remains the default for a zero-setup local demonstration; SQL Server remains supported.
- Added audit/dashboard regression tests and a Windows `verify.ps1` script for restore, Release build, and automated tests.
- Updated the README and requirement traceability table.

## Proposal alignment items to be aware of

- The bundled road graph currently contains 4,563 nodes and 6,635 edges. The proposal describes a target graph of 150–300 nodes. The larger graph is retained because it is the current real-road dataset; performance should be demonstrated with the benchmark page and the graph-size deviation should be disclosed during review.
- The current browser map is implemented with MapLibre GL JS and local PMTiles. This differs from the proposal's vanilla JavaScript HTML5 Canvas wording. MapLibre is used for map rendering only; routing and spatial algorithms remain the team's own engine implementations.
- PostgreSQL/Neon connectivity is now configured as an option, but the project still initializes the schema with `EnsureCreated()`. EF migrations have not yet been generated or applied. Do not use this as a persistent production database until migrations and deployment configuration are completed.

## Verification status

Static checks completed in the preparation environment:

- JavaScript syntax check passed for `wwwroot/js/map.js`.
- `appsettings.json` parsed as valid JSON.
- All project files parsed as valid XML.
- Bundled graph data has 4,563 unique node IDs and 6,635 edges; all edge endpoints exist and all edge distances are positive finite values.
- Local PMTiles asset is present.

A .NET SDK/runtime was not available in the preparation environment, so `dotnet restore`, `dotnet build`, `dotnet test`, and live browser smoke tests could not be run here. Run `./verify.ps1` from the project root on a Windows machine with .NET SDK 9 before treating this package as build-verified. No software project can be guaranteed bug-free without running it in its target environment.
