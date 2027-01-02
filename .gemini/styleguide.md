# Taboor (طابور) Code Review Style Guide

This guide defines the review standards for **Taboor**, a multi-tenant SaaS platform (`apps/api` ASP.NET Core .NET 10, `apps/dashboard` React/TanStack Start, `apps/mobile` Flutter).

## 1. Backend Architecture (`apps/api`)
- **Layer boundaries:**
  - `Taboor_Domain` must not depend on `Taboor_Application`, `Taboor_Infrastructure`, `Taboor_API`, `MediatR`, `Microsoft.EntityFrameworkCore`, or `Microsoft.AspNetCore.Mvc`.
  - `Taboor_Application` must not depend on `Taboor_Infrastructure` or `Taboor_API`. Use `IApplicationDbContext`, never concrete `ApplicationDbContext`.
  - `Taboor_Infrastructure` must not depend on `Taboor_API`.
- **Thin controllers:** Controllers in `Taboor_API` must inherit `ControllerBase`, carry `[ApiController]`, and inject `ISender` only—never `IApplicationDbContext`, `ApplicationDbContext`, or infrastructure services.
- **Forbidden anti-patterns:** Flag any new `Repository`, `UnitOfWork`, `Specification`, God services (multi-method feature services), manual `try-catch` blocks, or `ModelState.IsValid` checks in controllers/handlers. Errors must flow through `AppException`, `ValidationBehavior`, and `GlobalExceptionHandler`.
- **Vertical Slice + CQRS:**
  - Commands and Queries should be immutable `record`s implementing `IRequest` / `IRequest<T>`.
  - Handlers must live in `Taboor_Application/Features/<Feature>/`.
  - Write commands that accept user input should have a FluentValidation `*Validator`.
  - Read queries must use `.AsNoTracking()` and project directly to DTOs with `.Select(...)`.

## 2. Domain Entity Encapsulation
- Entities in `Taboor_Domain/Entities/` must use `private set;` properties, `private`/`protected` parameterless constructors, named static factory methods (`Create(...)`), and explicit domain methods for state transitions (excluding legacy Identity types `ApplicationUser`, `ApplicationRole`, `RefreshToken`, `OtpCode`).

## 3. Data Integrity, Concurrency, and Packages
- **Async & Cancellation:** Forward `CancellationToken` (`ct`) through all async EF Core, HTTP, and service calls.
- **Time:** Always use `DateTime.UtcNow`, never `DateTime.Now` (except explicit timezone conversions via `Africa/Cairo`).
- **Concurrency & Atomicity:** Watch for missing `ConcurrencyStamp` checks on sensitive updates and non-atomic mutations where state changes and `AuditLog` writes could drift apart (especially in Billing, Subscriptions, Roles, Users, and Tenants).
- **Central Package Management (CPM):** NuGet package versions must be declared only in `apps/api/Directory.Packages.props`—never as `Version="..."` on `<PackageReference>` inside `.csproj` files. Remind authors to refresh `packages.lock.json` when dependencies change.
- **Migrations:** Flag entity/model changes that lack an EF Core migration. Do not leave nitpick comments on generated migration files under `Migrations/` or `DB/Migrations/`.

## 4. Security & Multi-Tenancy
- Verify tenant isolation (`TenantId` scoping) and RBAC permission checks (`Permissions.*`) on every new or modified endpoint and handler.
- Flag raw unparameterized SQL, hardcoded credentials/tokens/API keys (especially Paymob live keys, JWT secrets, and SQL passwords), or machine-specific hardcoded file paths.

## 5. Simplicity & Frontend (`apps/dashboard`)
- Prefer plain, direct, readable code. Avoid unnecessary abstractions, duplicate 1-to-1 pass-through DTOs/wrappers, or premature memoization/caching.
- For UI changes, verify EN/AR localization keys stay in sync and layouts respect RTL/LTR direction.

## 6. Review Tone & Priorities
- Focus on correctness, security, concurrency, multi-tenancy, and architecture violations over style nitpicks (formatting and `IDE0005`/`IDE0161` are already enforced by CI).
- Be concise and actionable: explain why an issue matters and suggest a minimal fix.
