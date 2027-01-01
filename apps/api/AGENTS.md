# Taboor Backend Architecture & Agent Instructions

This directory houses the backend ASP.NET Core API for Taboor.
All development in `apps/api` must strictly follow the root guidelines defined in [../../AGENTS.md](../../AGENTS.md).

### Quick Summary:
* **System Level:** Traditional Monolith
* **Boundary Level:** Feature Boundaries (`Taboor_Application/Features/<FeatureName>/`)
* **Code Level:** Vertical Slice Architecture (VSA) + CQRS (MediatR)
* **Direct EF Core:** Direct `IApplicationDbContext` operations in handlers; no Generic Repositories, no UnitOfWork wrappers, no Specification Pattern.
* **Exceptions & Validation:** `GlobalExceptionHandler` (`IExceptionHandler`) + typed `AppException` + `FluentValidation` via `ValidationBehavior`.
* **Domain Encapsulation:** Rich Domain Entities with `private set;`, `Entity.Create(...)` static factories, and explicit domain methods.

### Local Launch, Verification & Lockfiles:
* **SDK pin:** `apps/api/global.json` pins .NET SDK `10.0.401` (`rollForward: latestPatch`).
* **Start API locally** (from `apps/api`):
  ```powershell
  dotnet run --project Taboor_API/Taboor_API.csproj --launch-profile http
  ```
  (Listens on `http://localhost:5236`; use `--launch-profile https` for `https://localhost:7162;http://localhost:5236`. Scalar docs are served at `/scalar`.)
* **Backend verification** (from repo root):
  ```powershell
  pwsh ./apps/api/scripts/Verify.ps1
  ```
  Runs the default verification gate without requiring Docker or SQL Server:
  1. `dotnet restore Taboor.slnx --locked-mode --force-evaluate` (NuGet.org only, fail-closed direct + transitive audit at `low` and above)
  2. `dotnet format whitespace Taboor.slnx --verify-no-changes --no-restore` (enforces `apps/api/.editorconfig` LF/indentation/braces; `EnforceCodeStyleInBuild=true` in `Directory.Build.props` enforces `IDE0005` and `IDE0161` during build; excludes EF migration files under `Taboor_Infrastructure/Migrations/` and `Taboor_Infrastructure/DB/Migrations/`)
  3. `dotnet build Taboor.slnx -c Release --no-restore` (`TreatWarningsAsErrors=true`)
  4. `dotnet test Taboor.slnx -c Release --no-build --filter 'RequiresSqlServer!=true' --verbosity minimal` (runs ordinary tests only; SQL Server Testcontainers test classes carry `[Trait("RequiresSqlServer", "true")]`)
* **Full verification including SQL Server Testcontainers tests** (opt-in, requires Docker, from repo root):
  ```powershell
  pwsh ./apps/api/scripts/Verify.ps1 -IncludeSqlServer
  ```
  Runs restore/format/build and the full unfiltered test suite (`dotnet test Taboor.slnx -c Release --no-build --verbosity minimal`). The `"SqlServerShard1"`..`"SqlServerShard4"` xUnit collection fixtures share a single SQL Server 2022 container via `Testcontainers.MsSql` (cleaned up automatically by Ryuk), running 4 parallel shards (`Taboor_Test_Shard_1`..`4`) — each with its own `WebApplicationFactory<Program>` host (background polling disabled in `Testing`), `_testseed` single-batch T-SQL seed backup/restore, `Respawn` database reset, and `IMemoryCache.Clear()`.
* **Refresh dependency lockfiles** (after changing `Directory.Packages.props` or project references):
  ```powershell
  dotnet restore apps/api/Taboor.slnx --force-evaluate
  ```
  Then re-run `pwsh ./apps/api/scripts/Verify.ps1` and commit all updated `packages.lock.json` files (one per project: `Taboor_Domain`, `Taboor_Application`, `Taboor_Infrastructure`, `Taboor_API`, `Taboor_Seeder`, `Taboor.Tests`).
* **CI workflow:** `.github/workflows/verify-api.yml` runs `./apps/api/scripts/Verify.ps1 -IncludeSqlServer` (full suite incl. 4-shard SQL Server Testcontainers) and a parallel `secret-scan` job (`gitleaks` with `.gitleaks.toml`) on pull requests and pushes to `main` using `ubuntu-latest`. Production deployment remains separate in `.github/workflows/deploy-api.yml`.
