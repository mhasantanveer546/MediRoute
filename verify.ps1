$ErrorActionPreference = "Stop"

Write-Host "Checking .NET SDK..." -ForegroundColor Cyan
dotnet --version

Write-Host "Restoring NuGet packages..." -ForegroundColor Cyan
dotnet restore .\MediRoute.sln

Write-Host "Building Release configuration..." -ForegroundColor Cyan
dotnet build .\MediRoute.sln --no-restore --configuration Release

Write-Host "Running automated tests..." -ForegroundColor Cyan
dotnet test .\MediRoute.sln --no-build --configuration Release

Write-Host "Build and automated tests completed successfully." -ForegroundColor Green
