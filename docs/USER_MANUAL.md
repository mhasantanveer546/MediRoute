# MediRoute User Manual

## 1. Purpose
MediRoute is a web application demonstrating emergency dispatch and medicine delivery over a road-network graph. The browser UI is role-based; the routing and data-structure implementations live in `MediRoute.Engine`.

## 2. Start the application

### Requirements
- Windows 10/11, macOS, or Linux
- .NET 9 SDK (the repository pins SDK 9.0.100 with `latestFeature` roll-forward)
- Internet access on first run for NuGet restore
- Visual Studio 2022 with the ASP.NET and web development workload, or VS Code with C# Dev Kit

### Run in VS Code
1. Extract the master ZIP.
2. Open the `MediRoute` folder (the folder containing `MediRoute.sln`).
3. Open Terminal → New Terminal.
4. Run `dotnet --version` and confirm it reports .NET 9.
5. Run `dotnet restore MediRoute.sln`.
6. Run `dotnet build MediRoute.sln`.
7. Run `dotnet test MediRoute.sln`.
8. Start the web app with `dotnet run --project MediRoute.Web/MediRoute.Web.csproj`.
9. Open the localhost URL printed in the terminal.

On Windows, `verify.ps1` performs restore, Release build, and tests in order:

```powershell
Set-ExecutionPolicy -Scope Process Bypass
.\verify.ps1
```

## 3. Demo roles
The development seed creates the following accounts on an empty database:

| Role | Login ID | Password |
|---|---|---|
| Admin | `admin` | `Admin@123` |
| Dispatcher | `dispatcher` | `Dispatch@123` |
| Rider | `rider1` | `Rider@123` |
| Customer | `customer` | `Customer@123` |

These are demonstration credentials only. Do not deploy them publicly. Change or remove seeded accounts before any shared or production deployment.

## 4. Guest emergency reporting
1. Open the home page without logging in.
2. Choose Emergency.
3. Select a location on the map.
4. Choose emergency type and severity, then submit.
5. Review the selected ambulance, route/ETA and first-aid information returned by the application.

## 5. Customer medicine ordering
1. Register or log in as a customer.
2. Search the medicine catalogue; autocomplete is provided by the Trie-backed inventory index.
3. Choose medicines and quantities.
4. Select the delivery point and priority.
5. Place the order and follow its status from My Orders.

## 6. Dispatcher operations
1. Log in as dispatcher.
2. Review the incident and vehicle overview.
3. Advance incident states through the available actions.
4. Dispatch waiting medicine orders to available riders.
5. Monitor the map and status updates. The browser polls the server; this is not push infrastructure.

## 7. Rider operations
1. Log in as a rider.
2. Open the rider page and start the assigned trip.
3. Follow the ordered stops.
4. Mark each stop delivered or failed and provide a failure reason when required.

## 8. Admin operations
The admin area provides medicine and batch management, batch recall lookup, road-state changes, operational dashboard, benchmark page, and audit log search.

## 9. Database configuration
SQLite is the default local demo provider. PostgreSQL/Neon and SQL Server providers are configured in `MediRoute.Web/appsettings.json` and selected with `Database:Provider`. For PostgreSQL, set `ConnectionStrings:Postgres` through .NET user-secrets or the environment variable `ConnectionStrings__Postgres`; do not commit credentials.

Example user-secrets commands (run from `MediRoute.Web`):

```powershell
dotnet user-secrets init
dotnet user-secrets set "Database:Provider" "Postgres"
dotnet user-secrets set "ConnectionStrings:Postgres" "Host=...;Database=...;Username=...;Password=...;SSL Mode=Require;Trust Server Certificate=true"
```

**Database caveat:** the current application bootstraps schema with EF Core `EnsureCreated()`. EF migrations have not yet been generated. Do not treat the current PostgreSQL option as a production migration workflow until migrations are added and validated.

## 10. Troubleshooting
- `dotnet` not found: install .NET 9 SDK, restart terminal and run `dotnet --version`.
- Restore is slow: first restore downloads NuGet dependencies. Check network/proxy access; subsequent builds should reuse the local package cache.
- SDK mismatch: inspect `global.json` and install .NET 9 SDK.
- Port is busy: run with `dotnet run --project MediRoute.Web/MediRoute.Web.csproj --urls http://localhost:5090`.
- Stale local data after changing map JSON: stop the app and remove the local `mediroute.db` only if you are willing to reset demo data; restart to seed again.
- Do not share demo credentials or expose the development app directly to the public internet.
