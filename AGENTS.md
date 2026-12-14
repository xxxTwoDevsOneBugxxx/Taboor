# Taboor (طابور) — Architecture & Development Guidelines (`AGENTS.md`)

This document serves as the single source of truth for architectural standards, design patterns, coding conventions, and best practices for the **Taboor** repository. All developers and AI agents working on this codebase **MUST** adhere to these rules.

---

## 1. Project & Domain Overview

**Taboor (طابور)** is a multi-tenant SaaS platform for **Smart Queue & Appointment Management** serving service-oriented businesses (clinics, beauty salons, auto repair workshops, offices, government/customer centers).

### Monorepo Structure
* **`apps/api`**: Backend Web API built with **ASP.NET Core (.NET 10)** (`Taboor.slnx` includes `Taboor_API`, `Taboor_Application`, `Taboor_Domain`, `Taboor_Infrastructure`, `Taboor_Seeder`, and `Taboor.Tests`).
* **`apps/dashboard`**: Web Management Portal built with **React / TanStack Start / TanStack Router** and Tailwind CSS.
* **`apps/mobile`**: Cross-platform Mobile application built with **Flutter (iOS & Android)**.

### Backend Package Management & Verification (`apps/api`)
* **Central Package Management (CPM)**: All NuGet package versions for the backend are managed centrally in `apps/api/Directory.Packages.props` (`<ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>`). Individual `.csproj` files must **never** declare `Version` attributes on `<PackageReference>` items—this prevents version drift and duplicate transitive vulnerabilities across layers.
* **Adding a new package**: Add `<PackageVersion Include="<Id>" Version="<Version>" />` to `apps/api/Directory.Packages.props`, then add `<PackageReference Include="<Id>" />` (without `Version`) only to the specific `.csproj` that directly uses it.
* **Updating an existing package**: Update the single `<PackageVersion>` entry in `apps/api/Directory.Packages.props`, then run restore, build, test, and audit.
* **Solution-wide build, test & vulnerability scan** (run from `apps/api`):
  ```powershell
  dotnet build Taboor.slnx
  dotnet test Taboor.slnx --no-build
  dotnet list Taboor.slnx package --vulnerable --include-transitive
  ```

---

### Core Workflow & Agent Behavior Rules
* ⚠️ **NO AUTONOMOUS COMMITS**: AI agents must **NEVER** execute `git commit` or `git push`. The developer reviews changes and commits manually via **JetBrains Rider**.
* 🛡️ **NO CODE REMOVAL BEFORE FULL REPLACEMENT**: Legacy code, services, or files must never be deleted until 100% of their functionality has been verified as implemented and compiling in the new vertical slices.
* 🚀 **CI/CD DEPLOYMENT**: Production releases are automated via GitHub Actions (`deploy-api.yml`) deploying to RunASP.net IIS via WebDeploy upon merging into the `main` branch.

---

## 2. Architectural Blueprint

The backend architecture is structured around three precise levels:

```
┌────────────────────────────────────────────────────────┐
│ 1. SYSTEM LEVEL: Traditional Monolithic               │
│    Single deployable unit, single database, in-process  │
└────────────────────────────────────────────────────────┘
                           │
                           ▼
┌────────────────────────────────────────────────────────┐
│ 2. BOUNDARY LEVEL: Feature Boundaries (Package-by-Feature)
│    Features partitioned by business domains, isolated  │
└────────────────────────────────────────────────────────┘
                           │
                           ▼
┌────────────────────────────────────────────────────────┐
│ 3. CODE LEVEL: Vertical Slice Architecture + CQRS      │
│    Self-contained Use Cases via MediatR & EF Core      │
└────────────────────────────────────────────────────────┘
```

| Level | Strategy | Implementation |
| :--- | :--- | :--- |
| **System Level** | **Traditional Monolithic** | Single process runtime, single unified database, single CI/CD deployment unit. Avoids premature microservice or multi-process operational overhead. |
| **Boundary Level** | **Feature Boundaries** | Grouped by business domain (`Auth`, `Plans`, `Queues`, `Tenants`, `Appointments`). Features do not leak or depend on each other's private internals. |
| **Code Level** | **Vertical Slice + CQRS** | Each Use Case is an isolated slice (Command or Query) executed via MediatR with direct EF Core operations through `IApplicationDbContext`. |

---

## 3. Strict Prohibitions & Deprecations (Anti-Patterns to Avoid)

The following patterns are **STRICTLY DEPRECATED / FORBIDDEN** in this codebase:

* ❌ **NO Generic Repositories** (`IRepository<T>`, `Repository<T>`): EF Core's `DbSet<T>` already serves as a repository. Wrapping it introduces leaky abstractions and cripples LINQ capabilities.
* ❌ **NO Custom Unit of Work Wrapper** (`IUnitOfWork`, `UnitOfWork`): EF Core's `DbContext` is already a Unit of Work. Use `context.SaveChangesAsync()` directly.
* ❌ **NO Specification Pattern** (`BaseSpecification`, `ISpecification`, `SpecificationEvaluator`): Replaced by native C# LINQ `.Where()`, `.Include()`, and `.Select()` projections.
* ❌ **NO "God Services" / Multi-Method Services** (e.g. `PlanService.cs` with 20 methods): Do NOT put all operations into a single service class. Each operation must be a standalone Use Case handler.
* ❌ **NO Business Logic in Controllers**: Controllers are thin driving adapters. They inject only `ISender` and dispatch commands/queries.
* ❌ **NO Manual `try-catch` or `ModelState.IsValid` in Controllers/Handlers**: Flow control and error responses are handled automatically by `ValidationBehavior` and `GlobalExceptionHandler`.
* ❌ **NO Public Entity Setters or Parameterized Constructors**: Entities must be rich domain models with `private set;`, `private ParameterlessConstructor() { }`, and Named Static Factory Methods (`Entity.Create(...)`).

---

## 4. Vertical Slice & CQRS Standards

### Folder Structure
All application business logic lives in `Taboor_Application/Features/`:

```text
Taboor_Application/
└── Features/
    └── <FeatureName>/               # e.g., Plans, Queues, Auth
        ├── Commands/
        │   └── <ActionName>/        # e.g., CreatePlan, UpdatePlan, ActivatePlan
        │       ├── <ActionName>Command.cs
        │       ├── <ActionName>CommandHandler.cs
        │       └── <ActionName>Validator.cs (for write operations)
        │
        ├── Queries/
        │   └── <QueryName>/         # e.g., GetAllPlans, GetPlanById
        │       ├── <QueryName>Query.cs
        │       └── <QueryName>QueryHandler.cs
        │
        └── DTOs/                    # Feature-shared DTOs
            └── <FeatureName>Dto.cs  # e.g., PlanDto.cs (immutable record)
```

---

### Database Abstraction Port (`IApplicationDbContext`)
To maintain Clean Architecture and prevent circular dependencies between `Taboor_Application` and `Taboor_Infrastructure`:
* `IApplicationDbContext` is defined in `Taboor_Application/Common/Interfaces/IApplicationDbContext.cs`.
* Implemented by `ApplicationDbContext` in `Taboor_Infrastructure`.
* Registered in `InfrastructureContainer.cs` via Service Forwarding:
  ```csharp
  services.AddDbContext<ApplicationDbContext>(...);
  services.AddScoped<IApplicationDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
  ```
* All Command and Query handlers inject **`IApplicationDbContext`**, never concrete `ApplicationDbContext`.

---

### Conventions for Commands (Write Operations)
* Commands represent **an intent to change state**.
* Defined as immutable **`record`**:
  ```csharp
  public record CreatePlanCommand(
      string Name,
      string? Description,
      decimal Price,
      BillingCycle BillingCycle,
      int MaxBranches,
      int MaxServices,
      int MaxServicesPerBranch
  ) : IRequest<PlanDto>;
  ```
* Input validation **MUST** use **FluentValidation** in `<ActionName>Validator.cs`:
  ```csharp
  public class CreatePlanValidator : AbstractValidator<CreatePlanCommand>
  {
      public CreatePlanValidator()
      {
          RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
          RuleFor(x => x.Price).GreaterThanOrEqualTo(0);
          RuleFor(x => x.BillingCycle).IsInEnum();
      }
  }
  ```
* Handler accesses `IApplicationDbContext` directly, enforces business rules via `AppException`, and uses the Domain Entity's Static Factory Method:
  ```csharp
  public class CreatePlanCommandHandler(IApplicationDbContext context) 
      : IRequestHandler<CreatePlanCommand, PlanDto>
  {
      public async Task<PlanDto> Handle(CreatePlanCommand request, CancellationToken ct)
      {
          var normalizedName = request.Name.Trim().ToLower();
          if (await context.Plans.AnyAsync(p => p.Name.ToLower() == normalizedName, ct))
          {
              throw AppException.Conflict("A plan with this name already exists.");
          }

          var plan = Plan.Create(
              request.Name,
              request.Description,
              request.Price,
              request.BillingCycle,
              request.MaxBranches,
              request.MaxServices,
              request.MaxServicesPerBranch);

          context.Plans.Add(plan);
          await context.SaveChangesAsync(ct);

          return new PlanDto(
              plan.Id,
              plan.Name,
              plan.Description,
              plan.Price,
              plan.BillingCycle,
              plan.MaxBranches,
              plan.MaxServices,
              plan.MaxServicesPerBranch,
              plan.IsActive,
              plan.CreatedAt,
              plan.UpdatedAt);
      }
  }
  ```

---

### Conventions for Queries (Read Operations)
* Queries represent **data retrieval** and **MUST NOT** modify database state.
* Defined as immutable **`record`**:
  ```csharp
  public record GetAllPlansQuery(bool OnlyActivated = false) : IRequest<IReadOnlyList<PlanDto>>;
  ```
* Handlers **MUST** use `.AsNoTracking()` and `.Select()` projections directly to DTOs for maximum performance (no AutoMapper on read path):
  ```csharp
  public class GetAllPlansQueryHandler(IApplicationDbContext context) 
      : IRequestHandler<GetAllPlansQuery, IReadOnlyList<PlanDto>>
  {
      public async Task<IReadOnlyList<PlanDto>> Handle(GetAllPlansQuery request, CancellationToken ct)
      {
          var query = context.Plans.AsNoTracking();

          if (request.OnlyActivated)
          {
              query = query.Where(p => p.IsActive);
          }

          return await query
              .OrderBy(p => p.Price)
              .Select(p => new PlanDto(
                  p.Id,
                  p.Name,
                  p.Description,
                  p.Price,
                  p.BillingCycle,
                  p.MaxBranches,
                  p.MaxServices,
                  p.MaxServicesPerBranch,
                  p.IsActive,
                  p.CreatedAt,
                  p.UpdatedAt))
              .ToListAsync(ct);
      }
  }
  ```

---

## 5. Error Handling & Validation Pipeline

We employ a unified, zero-boilerplate exception architecture:

```
Incoming HTTP Request
       │
       ▼
[MediatR Pipeline: ValidationBehavior]
       │   ├── Input Invalid? ➔ throw AppException.Validation(errors)
       ▼   └── Input Valid?   ➔ Proceed to Handler
[Use Case Handler]
       │   ├── Entity Not Found?  ➔ throw AppException.NotFound(msg)
       │   ├── Business Conflict? ➔ throw AppException.Conflict(msg)
       │   ├── Unauthorized?      ➔ throw AppException.Unauthorized(msg)
       │   └── Operation Succeeded ➔ Return DTO
       ▼
[GlobalExceptionHandler (IExceptionHandler)]
       └── Catches AppException ➔ Formats RFC 7807 ProblemDetails + ApiResponse HTTP 400/404/409
       └── Catches Unhandled Ex ➔ Logs trace + returns HTTP 500
```

1. **Input Validation**: Executed automatically by `ValidationBehavior<TRequest, TResponse>` using FluentValidation validators.
2. **Business Failures**: Handlers throw typed `AppException` factory methods:
   * `AppException.NotFound("Resource not found.")` ➔ HTTP 404
   * `AppException.Conflict("Resource already exists.")` ➔ HTTP 409
   * `AppException.Validation(failures)` ➔ HTTP 400
   * `AppException.Forbidden("Forbidden.")` ➔ HTTP 403
   * `AppException.Unauthorized("Unauthorized.")` ➔ HTTP 401
3. **Response Envelope**: All successful responses are wrapped in `ApiResponse<T>.SuccessResponse(data, message, statusCode)` for consistency with frontend and mobile clients.

---

## 6. Controller Standards

Controllers in `Taboor_API` are thin HTTP facades:
* Inject **only `ISender`** via C# 12 Primary Constructor.
* No `DbContext`, repositories, or business services.
* No manual `try-catch` blocks or `ModelState` checks.
* Action methods delegate directly to MediatR via `await sender.Send(...)`:

```csharp
[Route("api/[controller]")]
[ApiController]
[Authorize(Roles = $"{SD.PlatformAdmin},Admin,PlatformAdmin")]
public class PlansController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] bool onlyActivated = false, CancellationToken ct = default)
    {
        var plans = await sender.Send(new GetAllPlansQuery(onlyActivated), ct);
        return Ok(ApiResponse<IReadOnlyList<PlanDto>>.SuccessResponse(plans));
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById([FromRoute] int id, CancellationToken ct = default)
    {
        var plan = await sender.Send(new GetPlanByIdQuery(id), ct);
        return Ok(ApiResponse<PlanDto>.SuccessResponse(plan));
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreatePlanCommand command, CancellationToken ct = default)
    {
        var plan = await sender.Send(command, ct);
        return CreatedAtAction(nameof(GetById), new { id = plan.Id }, 
            ApiResponse<PlanDto>.SuccessResponse(plan, "Plan created successfully.", HttpStatusCode.Created));
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update([FromRoute] int id, [FromBody] UpdatePlanRequest request, CancellationToken ct = default)
    {
        var command = new UpdatePlanCommand(
            id, request.Name, request.Description, request.Price, 
            request.BillingCycle, request.MaxBranches, request.MaxServices, request.MaxServicesPerBranch);

        var plan = await sender.Send(command, ct);
        return Ok(ApiResponse<PlanDto>.SuccessResponse(plan, "Plan updated successfully."));
    }

    [HttpPatch("{id:int}/activate")]
    public async Task<IActionResult> Activate([FromRoute] int id, CancellationToken ct = default)
    {
        await sender.Send(new ActivatePlanCommand(id), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "Plan activated successfully."));
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete([FromRoute] int id, CancellationToken ct = default)
    {
        await sender.Send(new DeletePlanCommand(id), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "Plan deleted successfully."));
    }
}
```

---

## 7. Domain Entity Encapsulation Guidelines

Domain entities in `Taboor_Domain/Entities/` must strictly enforce encapsulation:
* **Properties**: All properties must have `private set;` (or `init;` where appropriate).
* **Constructors**: Parameterless constructor must be `private Entity() { }` (reserved for EF Core reflection).
* **Factory Method**: New entities must be created via Named Static Factory Methods (`Entity.Create(...)`) initializing properties internally.
* **Domain Behaviors**: State transitions must be explicit domain methods (e.g. `entity.Activate()`, `entity.Deactivate()`, `entity.Update(...)`). Avoid generic or blind state mutators.

```csharp
public class Plan
{
    public int Id { get; private set; }
    public string Name { get; private set; } = null!;
    public bool IsActive { get; private set; } = true;
    public DateTime CreatedAt { get; private set; }
    public DateTime? UpdatedAt { get; private set; }

    private Plan() { }

    public static Plan Create(string name, decimal price, ...)
    {
        return new Plan
        {
            Name = name.Trim(),
            Price = price,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
    }

    public void Update(string name, decimal price, ...)
    {
        Name = name.Trim();
        Price = price;
        UpdatedAt = DateTime.UtcNow;
    }

    public void Activate()
    {
        IsActive = true;
        UpdatedAt = DateTime.UtcNow;
    }

    public void Deactivate()
    {
        IsActive = false;
        UpdatedAt = DateTime.UtcNow;
    }
}
```

---

## 8. Summary Checklist for Any New Feature (Agent Blueprint)

When creating or refactoring any feature, follow this exact workflow:
1. **Domain Entity**: Check/encapsulate the entity in `Taboor_Domain/Entities/` (`private set;`, `Entity.Create(...)`, domain methods).
2. **Database Context Port**: Ensure entity `DbSet<T>` is exposed on `IApplicationDbContext`.
3. **Vertical Slice Folder**: Create `Taboor_Application/Features/<FeatureName>/` with `Commands/`, `Queries/`, and `DTOs/`.
4. **DTOs**: Define immutable records in `DTOs/<FeatureName>Dto.cs`.
5. **Commands & Validators**:
   - Create `<Action>Command.cs` as immutable record implementing `IRequest<TResponse>`.
   - Create `<Action>Validator.cs` inheriting from `AbstractValidator<<Action>Command>`.
   - Create `<Action>CommandHandler.cs` injecting `IApplicationDbContext`.
6. **Queries**:
   - Create `<Query>Query.cs` as record implementing `IRequest<TResponse>`.
   - Create `<Query>QueryHandler.cs` using `.AsNoTracking()` and `.Select()` direct projection.
7. **Controller**:
   - Expose via thin controller in `Taboor_API/Controllers/` injecting only `ISender`.
   - Dispatch requests via `await sender.Send(...)` and wrap results in `ApiResponse<T>.SuccessResponse(...)`.
8. **Verification**: Run `dotnet build apps/api/Taboor.slnx` to guarantee 0 warnings/errors.

---

## 9. Feature Roadmap & Current Status

| Business Domain | Status | Architecture Style | Description |
| :--- | :--- | :--- | :--- |
| **`Auth`** | ✅ **Completed** | Vertical Slice (VSA) + MediatR | Dual-client auth (Cookies + JWTs), OTP email verify, `/set-password` & `/reset-password` flows (shadcn `InputOTP`), Google & Facebook OAuth2, multipart plain-text + accessible OTP emails. |
| **`Platform Roles & Permissions`** | ✅ **Completed** | Vertical Slice (VSA) + MediatR | `ApplicationRole` + `RolePermission` + `Permissions` registry, `PlatformPermissionAuthorizationHandler` + `IPlatformPermissionService`, `GET /api/platform/roles/summary`, shared `SummaryCards`, Hybrid Expandable Role Dialogs, `ResponsiveRowActions`, EN/AR localization, and comprehensive unit/integration/UI tests. |
| **`Platform Users Management`** | ✅ **Completed** | Vertical Slice (VSA) + MediatR | Centralized `/users` management (All/Deleted views, `GET /api/platform/users/summary`, shared `SummaryCards`, server-side search/filter/sort/paging), single-use `UserInvitation` + public `/accept-invitation`, secure `PendingEmailChange` + `/verify-email-change` (atomic `ExecuteUpdateAsync` claims), temporary/indefinite blocking with immediate `sid` session revocation (`ISessionValidationService`), soft-delete/restore/eligibility-checked transactional permanent delete (`Serializable`), tenant memberships, shared `AuditLog` (`IAuditLogService` with redaction), 18 `Platform.Users.*` permissions, and EN/AR RTL/LTR UI. |
| **`Plans`** | ✅ **Completed** | Vertical Slice (VSA) + MediatR | Phase 3 Complete: `Plan` + `PlanPrice` (Monthly/Yearly `EGP` pricing) + `TenantSubscription` commercial snapshots & `TenantSubscriptionTermHistory` (`RenewalMode.KeepExistingTerms` vs `ApplyCurrentPlanTerms`), 9 nullable resource limits (`null` = unlimited, `0` = disabled), 10 `Platform.Plans.*` permissions with field-level RBAC & subscriber privacy, optimistic `ConcurrencyStamp` + transactional delete eligibility, `IAuditLogService` integration, and `/plans` Dashboard (SummaryCards, `@container/toolbar`, Grid/Table switcher, 3-tab `PlanFormDialog`, 4-tab `PlanDetailDialog`, EN/AR RTL/LTR). |
| **`Platform History & Audit Logs`** | ✅ **Completed** | Vertical Slice (VSA) + MediatR | Phase 4 Complete: Centralized immutable `AuditLog` + `HistoryScope` (`Unknown`/`Platform`/`Tenant`), `HistoryEventRegistry` + `IHistoryLocalizer` (`HistoryResources(.ar).resx`), `HistoryRetentionCleanupService` (`sp_getapplock` + bounded batches, 90d views / indefinite mutations), `Platform.History.View` & `Platform.History.ViewSensitiveData`, Roles/Users/Plans/Tenants/Subscriptions integration, `POST /api/platform/history/views` (`InteractionId` idempotency), `/history` consolidated UI (`SummaryCards`, `@container/toolbar`, `HistoryTable`, `HistoryDetailDialog`, `HistoryChangeList`), and `RoleDetailDialog` Activity tab. |
| **`Tenants & Subscriptions (Phase 5)`** | ✅ **Completed** | Vertical Slice (VSA) + MediatR | Phase 5 Complete: Extended `Tenant` (`BusinessCategory`, `TenantCreationSource`, `Pending`/`Active`/`Suspended` lifecycle, soft delete + restore + preflight-checked permanent delete, optimistic `ConcurrencyStamp`), Egypt-first `TenantDefaults` (`EG`/`ar`/`Africa/Cairo`/`EGP`), slug reservation (`TenantSlugHelper`) & secure logo upload (`TenantLogoStorage`), 3-step onboarding (`CreateTenant` reusing `UserInvitation` + optional subscription), privacy-safe `TenantDetailDto` (no internal Branch/Service catalogs exposed to Platform Admins), atomic ownership transfer & last-effective-owner + pending-invitation `MaxStaff` capacity guards (`TenantMembershipRules`), `MaxServicesPerBranch` tx locks, 14 `Platform.Tenants.*` + 4 `Platform.Subscriptions.*` permissions, `AddTenantsManagementPhase5` migration, and `/tenants` Dashboard (`TenantsSummaryCards`, `@container/toolbar`, 9-column `TenantsTable`, 3-step `CreateTenantWizardDialog`, 5-tab `TenantDetailDialog`, `TenantMembersDialog`, `TransferOwnershipDialog`, `TenantSubscriptionDialog`, `TenantLifecycleDialogs`, EN/AR RTL/LTR). |
| **`Subscriptions Management (Phase 6)`** | ✅ **Completed** | Vertical Slice (VSA) + MediatR | Phase 6 Complete: Centralized `/api/platform/subscriptions` VSA endpoints (`GetSubscriptions`, `GetSummary`, `GetById`, `GetTermHistory`, `GetUsage`, `GetActivity`, `GetPlanChangeEligibility`, `Create`, `Renew`, `ChangePlan`, `ExtendTrial`, `ConvertTrial`, `ScheduleCancellation`, `UndoCancellation`), `SubscriptionAccessPolicy` (`Normal`/`Restricted`/`Denied` via `ITenantContext`), scheduled end-of-period cancellation + undo, one-initial-trial enforcement + trial extension (`1..90d`) & conversion, immediate upgrades/downgrades with structured tenant-wide & branch-level quota violations (`SubscriptionPlanChangeEvaluator`), immutable `TenantSubscriptionTermHistory` across all period transitions, `SubscriptionLifecycleBackgroundService` (`sp_getapplock` + bounded batches), 11 `Platform.Subscriptions.*` permissions, `AddSubscriptionsManagementPhase6` migration, and `/subscriptions` Dashboard (6 clickable SummaryCards, `@container/toolbar`, 9-column table, 4-tab `SubscriptionDetailDialog`, 7 reusable action dialogs, EN/AR RTL/LTR). |
| **`Feature Flags & Entitlements (Phase 7)`** | ✅ **Completed** | Vertical Slice (VSA) + MediatR | Phase 7 Complete: Developer-controlled `FeatureRegistry` (4 `Available` + 8 `Planned` features, cycle/dependency/scope validation), 4 configuration levels (`GlobalFeatureFlag`, `PlanFeatureEntitlement`, `TenantSubscriptionFeatureEntitlement` & `TenantSubscriptionTermFeatureEntitlement` immutable snapshots, `FeatureOverride` for Tenant & Branch scopes), authoritative `FeatureResolutionService` with DB-versioned `FeatureCacheService` (`FeatureConfigVersions` + `IMemoryCache`), `FeatureExpirationBackgroundService` (`sp_getapplock` + idempotent sweeps), `Branches`/`Services` handler enforcement (`IFeatureResolutionService.EnsureFeatureAccessAsync`), `GET /api/tenants/me/features` business contract, 7 `Platform.Features.*` permissions, `AddFeatureFlagsAndEntitlementsPhase7` migration with conservative backfill, and `/features` Dashboard + Plans/Tenants/Subscriptions integrations (EN/AR RTL/LTR). |
| **`Platform Reports & Centralized Exports (Phase 8)`** | ✅ **Completed** | Vertical Slice (VSA) + MediatR | Phase 8 Complete: Redesigned Platform Reports landing (`/platform-reports`) + 6 independent report modules (`/tenants`, `/subscriptions`, `/plans`, `/users`, `/features`, `/commercial`) + 4 collapsible sidebar groups, Cairo DST-safe `ReportDateRangeResolver`, period comparison, interactive chart drill-down, `UserDailyActivities`/`FeatureDailyUsages`/`AnalyticsCoverageStates` instrumentation, 8 `Platform.Reports.*` + 7 `Platform.*.Export` permissions, synchronous direct-download export engine (`POST /api/exports/download`) supporting `ClosedXML` (`0.105.0`, MIT), `DocumentFormat.OpenXml` (`3.3.0`, MIT), `SkiaSharp` + `SkiaSharp.HarfBuzz` (`3.119.0`, MIT), and CSV UTF-8 BOM + formula-injection sanitization, `<ExportDialog />` across all 6 report pages and 7 existing admin modules, `AddReportsAndExportsPhase8` + `RemoveExportJobsDirectDownload` migrations, and EN/AR RTL/LTR UI. |

### Phase 9 Support Tickets & Real-Time Customer Support Rules
- **Multi-Source Tickets & Strict Internal Note Isolation**: Supports `MobileApp`, `BusinessDashboard`, and `PlatformAdmin` tickets with 24 `Platform.Support.*` permissions and 21 `HistoryEventKeys.Support*` audit events. Internal notes (`TicketMessageType.InternalNote`) and `@mention` notifications must NEVER be serialized to customer/business endpoints or broadcast to `TicketPublic` SignalR groups.
- **SLA Business Hours & Concurrency**: `SupportSlaCalculator` evaluates due dates in `Africa/Cairo` using configured working days, hours, and holidays, automatically pausing and shifting resolution due dates while `WaitingForCustomer`. State transitions, claims, assignments, escalations, merges, and settings updates enforce optimistic `ConcurrencyStamp` checks.
- **Attachments & Notifications**: Uploaded files are validated by extension, MIME signature, and size, and stored privately outside `wwwroot` under `App_Data/SupportAttachments/`. `PlatformNotification` delivers in-app + SignalR real-time alerts with `NotificationPreference` and retention cleanup via `SupportScheduledOperationsService` (`sp_getapplock`).

### Phase 8 Platform Reports & Centralized Direct-Download Export Rules
- **Cairo DST-Safe Period Resolution (`ReportDateRangeResolver`)**: All reporting periods resolve in `Africa/Cairo` using safe boundary conversion (`while (tz.IsInvalidTime(local)) local = local.AddMinutes(30)`) so Egypt's spring-forward midnight transition never throws `ArgumentException`.
- **Honest Instrumentation & Commercial Boundaries**: Engagement (`DAU`/`WAU`/`MAU`, return rate) and Feature Usage (`FeatureDailyUsages`) report `Unavailable` / `hasFullPeriodCoverage = false` with `instrumentationStartedAtUtc` prior to deployment rather than fabricating historical metrics. Commercial MRR/ARR reports contractual recurring equivalents in `EGP` (excluding trials) and must never be labeled as collected cash revenue or invoices.
- **Centralized Direct-Download Export Engine & Permissive Licenses**: Reusable `IExportDatasetProvider` (13 providers) + `IExportFileGenerator` architecture executed synchronously via `POST /api/exports/download` (`DownloadExportCommand`), supporting `.xlsx` (`ClosedXML 0.105.0`, MIT), `.docx` (`DocumentFormat.OpenXml 3.3.0`, MIT), `.pdf` (`SkiaSharp 3.119.0` + `SkiaSharp.HarfBuzz 3.119.0`, MIT, with `Tajawal` Arabic shaping), and `.csv` (UTF-8 BOM + `SpreadsheetSanitizer`). Generated files stream directly to the browser without server-side persistence or background queues.
- **Format-Specific Synchronous Limits & Hosting Boundaries**: To protect shared IIS hosting (`runasp.net`) memory and HTTP request timeouts, synchronous exports enforce strict row limits without silent truncation: **PDF (`2,000` rows)**, **Word (`2,000` rows)**, **Excel (`25,000` rows)**, and **CSV (`50,000` rows)**. Requests exceeding a format limit return a localized validation error advising the administrator to narrow filters or select Current Table Page.
- **Migration Command**: `dotnet ef database update --project apps/api/Taboor_Infrastructure --startup-project apps/api/Taboor_API` (or `Update-Database -Project Taboor_Infrastructure -StartupProject Taboor_API` in PMC; applies `AddReportsAndExportsPhase8` and `RemoveExportJobsDirectDownload` locally; never run against hosted production DB without explicit approval).

### Phase 7 Feature Flags & Entitlements Architecture & Developer Rules
- **Independent Concepts**: Permissions (RBAC), Feature Flags (operational availability), Entitlements (subscription contract), Quotas (numeric limits), and Subscription Access Mode (`Normal`/`Restricted`/`Denied`) are strictly independent. Enabling a feature never bypasses user permissions, subscription restrictions, or quotas.
- **Resolution Precedence (`FeatureResolutionService`)**: `1. Feature Lifecycle` (`Planned`/`Retired` -> `Unavailable`) → `2. Tenant Lifecycle` → `3. Global Restrictions` → `4. Tenant Restrictions` → `5. Branch Overrides` (branch-scoped features only; cannot weaken tenant restriction) → `6. Tenant Enabling Override` → `7. Subscription Entitlement Snapshot` → `8. Subscription Access Mode Clamping` + `9. Recursive Dependencies`.
- **Adding a New Configurable Feature**:
  1. Add the key to `FeatureKeys` and register `FeatureDefinition` in `FeatureRegistry.BuildDefaultDefinitions()` (mark unimplemented engines as `FeatureLifecycleStatus.Planned` until backend & operational enforcement exist).
  2. Add EN/AR strings (`Features.<ShortKey>.Name/Description`, `Categories.<Category>`) to `FeatureResources.resx` and `FeatureResources.ar.resx`.
  3. Enforce `IFeatureResolutionService.EnsureFeatureAccessAsync(FeatureKeys.<Key>, tenantId, FeatureOperationType.<Read|ManageExisting|NewUsage>, branchId, ct)` inside application handlers — never rely on frontend visibility or JWT claims.
- **Core Capabilities Excluded**: Authentication, account security, RBAC, billing/subscriptions, audit logging, and support access are core platform functions and must never be registered as commercial feature toggles.
- **Caching & Hosting Limitations**: `FeatureCacheService` combines `IMemoryCache` with DB-backed `FeatureConfigVersions` so multi-instance deployments detect global restrictions and overrides without Redis. On shared IIS hosting, `FeatureExpirationBackgroundService` cannot run while the worker process is idle; request-time evaluation ignores expired records (`ExpiresAt <= utcNow`) immediately.

### Phase 6 Subscriptions Architecture & Operational Rules
- **Lifecycle & Access Policy**: `SubscriptionAccessPolicy` evaluates administrative `Tenant.Status` independently from `TenantSubscription`. Expired or canceled subscriptions enter **`Restricted` Mode** (`SubscriptionAccessMode.Restricted`): reads and completing/canceling existing obligations (`ITenantContext.GetRequiredRestrictedOrActiveTenantAsync`) remain permitted, while resource creations/mutations (`ITenantContext.GetRequiredActiveTenantAsync`) are blocked (`403`). Administrative `Suspended`, `Pending`, or `IsDeleted` tenants remain `Denied` (`SubscriptionAccessMode.Denied`).
- **Scheduled Cancellation & Reversal**: Ordinary cancellation sets `CancelAtPeriodEnd = true`, disables `AutoRenew`, preserves `Active`/`Trialing` status until `ScheduledCancellationEffectiveAt`, and can be reversed via `UndoScheduledCancellation` before expiration. Immediate cancellation is not exposed; urgent restrictions use Tenant suspension.
- **Trials, Renewals & Auto-Renew Readiness**: Tenants are limited to one initial trial (`WasTrial`), extendable (`1..90` days with required reason) and convertible (`ConvertTrial`). `Renew` supports `KeepExistingTerms` (blocks cycle changes) and `ApplyCurrentPlanTerms`, preserving remaining unexpired duration. `AutoRenew` defaults to `true` for active subscriptions and `false` for trials; **automatic payment collection is deferred**, so `AutoRenew` never extends or charges a subscription automatically.
- **Upgrades, Downgrades & Quota Boundaries**: Upgrades and compliant downgrades take effect immediately while preserving the active period end date (no proration/refunds). Non-compliant downgrades are blocked with per-resource / per-branch violations (`SubscriptionPlanChangeEvaluator`). Unimplemented operational limits (`MaxStaffPerBranch`, `MaxCounters`, `MaxCountersPerBranch`, `MaxMonthlyTickets`, `MaxMonthlyAppointments`) return `Unavailable` rather than fabricated zeros and will enforce `GetRequiredActiveTenantAsync` in future operational modules.
- **Background Service & Concurrency**: `SubscriptionLifecycleBackgroundService` executes due scheduled cancellations and expires overdue subscriptions/trials in bounded batches using SQL Server `sp_getapplock` (`Taboor_SubscriptionLifecycleSweep`). On shared IIS hosting, an in-process `BackgroundService` cannot execute while the worker process is idle/stopped; request-time evaluation (`IsActiveOrInTrial`) and stale-status reconciliation in handlers enforce correctness regardless of sweeper timing. Deterministic lock acquisition order: `Tenant` -> `Plan` (sorted by ID) -> `TenantSubscription`.
- **Migration & Legacy Limitations**: Migration `AddSubscriptionsManagementPhase6` adds `PlanNameSnapshot`, `WasTrial`, scheduled cancellation metadata, `TenantSubscriptionTermHistories.PlanNameSnapshot`/`Reason`, and lifecycle/history indexes. It safely backfills `PlanNameSnapshot` from `Plans.Name` and `WasTrial` from `Trialing`/`TrialEndsAt`, without fabricating missing historical periods or payment records.
- **Deferred Integration Boundaries**: Payment gateways, invoices/receipts, refunds, tax/VAT, proration, coupons, business self-service billing UI, and support-assisted downgrade workflows remain deferred to future phases.

### Adding History Events for a New Module
1. Add module/event/field constants to `Taboor_Application/Features/History/Registry/HistoryKeys.cs` and register `HistoryEventDefinition` in `HistoryEventRegistry.cs` with `HistoryScope.Platform` (or `HistoryScope.Tenant` for future tenant-scoped events) and required view permission.
2. Add English and Arabic strings (`Modules.<key>`, `Events.<eventKey>`, `Fields.<fieldKey>`) to `Taboor_Application/Resources/HistoryResources.resx` and `HistoryResources.ar.resx`.
3. Inject `IAuditLogService` in mutation command handlers and call `WriteAsync(new AuditLogEntry(..., EventKey: ..., ActionKey: ..., ModuleKey: ..., ResourceNameSnapshot: ..., Scope: ...))` (skipping no-op updates when nothing changed).
4. For intentional view tracking in the dashboard, use `useIntentionalViewTracking(enabled, payload, interactionKey)` from `apps/dashboard/src/feature/history/hooks/use-intentional-view-tracking.ts`.
| **`Tenants & Subscriptions (Legacy Note)`** | ✅ **Superseded by Phase 5 above** | Vertical Slice (VSA) + MediatR | Initial onboarding replaced by Phase 5 `UserInvitation` + privacy-bounded `Tenants` architecture. |
| **`Phase 1: Tenant Context & Business Settings`** | ✅ **Completed** | Vertical Slice (VSA) + MediatR | `ICurrentUserService` / `ITenantContext` resolver via `TenantMembers` + `X-Tenant-Id` header, active tenant/subscription enforcement, `GET/PUT /api/tenants/me`, `useCurrentTenant` + Workspace Switcher + Read-Only Status Banner, and `/dashboard/settings`. |
| **`Phase 2: Branches Management`** | ✅ **Completed** | Vertical Slice (VSA) + MediatR | `Branch` & `BranchWorkingHour` entities (in-place working hours updates) + `AddBranchesAndWorkingHours` migration, Vertical Slices (`GetBranches`, `GetBranchById`, `Create`, `Update`, `Activate`/`Deactivate`, Owner-only guarded `Delete`, `ResolveGoogleMapsUrl`) enforcing `Plan.MaxBranches` & Egyptian phone validation, live `BranchesCount` quota sync, `/dashboard/businesses` UI with MapLibre location picker & working hours editor, and Platform Admin `TenantDetailSheet` branches list & pin map. |
| **`Phase 3: Services Catalog & Branch Assignment`** | ⏳ **Next Up** | Vertical Slice (VSA) + MediatR | `Service` (`TicketPrefix`, duration, price) & `BranchService` entities, Vertical Slices enforcing `MaxServices` and `MaxServicesPerBranch`, and `/dashboard/services` UI. |
| **`Phase 4: Staff & Service Counters`** | 📋 **Planned** | Vertical Slice (VSA) + MediatR | Team invitations (`InviteMember`, `ChangeRole`, `Activate/Deactivate` reusing `/set-password`), `ServiceCounter` per branch, and staff-to-branch/counter assignment. |
| **`Phase 5: Real-Time Queue Engine & Public Booking`** | 📋 **Planned** | Vertical Slice (VSA) + MediatR | `QueueTicket` & `Appointment` entities, SignalR live board (Call Next / Serve / Skip / Complete), `/dashboard` KPIs, `/dashboard/queues/*`, `customers`, `reports`, and public `/t/{slug}` APIs + Flutter mobile integration. |
| **`Phase 6: Platform Polish & Integrations`** | 📋 **Backlog** | Infrastructure & UI | Cloud media upload (Cloudinary / Cloudflare R2 for logos & branch images), custom `noreply@` domain email (SPF/DKIM/DMARC), platform audit logs & analytics. |

---

## 10. Customer (Business/Tenant) Dashboard — Next-Chat Implementation Plan

### Starting Context (What Is Already Built)
* **Auth & Account Activation (`✅`)**: Platform Admin (`PlatformAdmin` / `Admin`) and Business (`SD.Business`) login, dual-client auth (HttpOnly refresh cookies + CSRF + JWT), `/set-password` (for passwordless tenant owners created via `CreateTenant`) and `/reset-password` (with grouped shadcn `InputOTP`, `autoFocus`, and `onComplete` submit), plus multipart OTP/onboarding emails linking straight to `/set-password?email=...`.
* **Platform Admin (`✅`)**: Full `Plans` management and `Tenants & Subscriptions` lifecycle (`CreateTenant` with unique normalized `Slug` generation, `UpdateTenant`, Activate/Suspend, `ChangePlan`, `Renew`, `Cancel`), plus read-only branch list & MapLibre pin overview in `TenantDetailSheet`.
* **Tenant Context & Business Settings (`✅`)**: Multi-tenant workspace resolution (`ITenantContext` via `TenantMembers` + `X-Tenant-Id`), `GET/PUT /api/tenants/me` with live `BranchesCount` quota tracking, workspace switcher, read-only status banner, and `/dashboard/settings`.
* **Branches Management & Admin Map Inspection (`✅`)**: Full `/api/branches` Vertical Slices (`GetBranches`, `GetBranchById`, `Create`, `Update`, `Activate`/`Deactivate`, Owner-only guarded `Delete`, `ResolveGoogleMapsUrl`) with Egyptian phone validation and `Plan.MaxBranches` enforcement, `/dashboard/businesses` UI (MapLibre location picker + progressive place search, 7-day working hours editor), and `TenantBranchesCard` / `TenantBranchesMap` in Platform Admin tenant details.
* **Customer Dashboard Shell (`🚧 In Progress`)**: Route isolation is enforced in `apps/dashboard/src/routes/_authenticated/route.tsx` — business users (`!isPlatformAdmin`) are routed to `/dashboard/*` with `tenantNavConfig` from `apps/dashboard/src/components/layout/sidebarConfig.ts`. `/dashboard/settings` and `/dashboard/businesses` are live; remaining child routes under `routes/_authenticated/dashboard/*` are placeholder pages ready to be wired.

---

### Execution Roadmap (Ordered Phases for the Customer Dashboard)

#### Phase 1 — Tenant Context, Workspace Resolution & Business Settings (`/dashboard/settings`)
> Goal: Let an authenticated Business user know **which** Tenant they operate on, enforce active status/subscription, switch tenants if they own multiple, and view/edit business settings & plan quotas.
1. **Backend (`Taboor_Application` + `Taboor_API`)**:
   * Introduce an authenticated user/tenant context resolver (`ICurrentUserService` or handler helper via `IHttpContextAccessor` + `TenantMembers`) resolving active memberships (`tm.UserId == currentUserId && tm.IsActive`).
   * Support optional `X-Tenant-Id` header for multi-tenant owners (verifying membership exists and rejecting `TenantStatus.Suspended` with `403`, and inactive/expired subscriptions cleanly).
   * Add **`GET /api/tenants/me`**: returns the user's accessible tenants (with `Id`, `Name`, `Slug`, `LogoUrl`, `ContactEmail`, `ContactPhone`, `Status`, user's `TenantRole`, active `Plan` limits `MaxBranches`/`MaxServices`/`MaxServicesPerBranch`, subscription status/endDate, and current usage counts).
   * Add **`PUT /api/tenants/me`**: allows `TenantRole.Owner` to update `Name`, `ContactEmail`, `ContactPhone`, `LogoUrl` (`Slug` remains immutable for booking link stability).
2. **Frontend (`apps/dashboard`)**:
   * Add `useCurrentTenant` hook + active tenant store (`X-Tenant-Id` header automatically attached in `lib/client.ts` when set).
   * Display the active organization badge, public booking link (`/t/{slug}` with copy button), and tenant switcher (when user belongs to >1 tenant) in the Customer Dashboard shell.
   * Implement `/dashboard/settings` (`routes/_authenticated/dashboard/settings.tsx`): business profile editor (Owner-only fields), public slug & `/t/{slug}` copy card, and live Plan Quota usage meters (`MaxBranches`, `MaxServices`, `MaxServicesPerBranch`).

#### Phase 2 — Branches Management (`Branches` Slice + `/dashboard/businesses`) — ✅ Completed
> Goal: Enable business owners/managers to create and manage physical locations while respecting `Plan.MaxBranches`.
1. **Backend (`Taboor_Domain` + `Taboor_Application` + `Taboor_API`)**:
   * Rich `Branch` & `BranchWorkingHour` entities (`Id`, `TenantId`, `Name`, `Address`, `City?`, `Phone`, `Latitude?`, `Longitude?`, `GoogleMapsUrl?`, 7-day `WorkingHours` updated in place by `DayOfWeek`, `IsActive`, `CreatedAt`, `UpdatedAt`) using `private set;` and `Branch.Create(...)`.
   * Exposed `DbSet<Branch>` on `IApplicationDbContext` with EF Core migration `20261130174447_AddBranchesAndWorkingHours`.
   * Implemented Vertical Slices in `Features/Branches/`: `CreateBranch` (enforces `activeBranchesCount < plan.MaxBranches` + active subscription), `UpdateBranch`, `ActivateBranch`, `DeactivateBranch`, Owner-only inactive-only guarded `DeleteBranch`, `GetBranches`, `GetBranchById`, and `ResolveGoogleMapsUrl`, with Egyptian phone validation (`IsValidEgyptianPhone`) and live `BranchesCount` in `GetMyTenants`.
   * Exposed thin `BranchesController` (`[Authorize(Roles = SD.Business)]` + `ITenantContext` role checks). Also extended `TenantDetailDto` / `GetTenantByIdQueryHandler` with branch summaries & `MaxBranches` for Platform Admin inspection.
2. **Frontend (`apps/dashboard`)**:
   * Created `src/feature/branches/` (`api`, `hooks`, `branch-schema.ts` with Egyptian phone validation, `WorkingHoursEditor`, `BranchLocationPicker` with MapLibre GL + Nominatim progressive-radius search + Google Maps URL resolution, `BranchFormSheet`, `BranchCard`, EN/AR translations) and wired `/dashboard/businesses` (`routes/_authenticated/dashboard/businesses.tsx`) with branch CRUD, filters, and `MaxBranches` quota indicator.
   * Added read-only `TenantBranchesCard` and `TenantBranchesMap` (MapLibre pin overview) inside Platform Admin `TenantDetailSheet`.

#### Phase 3 — Services Catalog & Branch Assignment (`Services` Slice + `/dashboard/services`)
> Goal: Define queued services (prefix, duration) and link them to branches while enforcing `Plan.MaxServices` and `Plan.MaxServicesPerBranch`.
1. **Backend**:
   * Create `Service` entity (`Id`, `TenantId`, `Name`, `Description?`, `TicketPrefix` e.g. `A`/`B`, `EstimatedDurationMinutes`, `Price?`, `IsActive`) + `BranchService` join entity.
   * Implement Vertical Slices in `Features/Services/` + branch assignment commands enforcing `MaxServices` (per tenant) and `MaxServicesPerBranch` (per branch), exposed via `ServicesController`.
2. **Frontend**:
   * Create `src/feature/services/` and wire `/dashboard/services` (`routes/_authenticated/dashboard/services.tsx`) with service CRUD, branch filter, and branch-assignment toggles.

#### Phase 4 — Team Invitations & Service Counters
* Add tenant member management (`InviteMember`, `ChangeRole`, `Activate`/`Deactivate`) reusing the existing passwordless account + 24h setup OTP + `/set-password` flow for `Manager` & `Staff`.
* Add `Counter` / `Desk` entities per branch (`ServiceCounter`) and staff-to-branch/counter assignment.

#### Phase 5 — Real-Time Queue Engine, Dashboard Overview & Public `/t/{slug}` Booking
* Implement `QueueTicket` & `Appointment` domain entities, real-time **SignalR** hub for live board updates, call-next / serve / skip / complete commands.
* Wire `/dashboard` overview KPIs + `/dashboard/queues/{now-serving,active,scheduled,completed}` + `/dashboard/customers` + `/dashboard/reports`.
* Expose public unauthenticated booking & live status endpoints via `/t/{slug}` for customers and the Flutter mobile app.

---

### How to Start the Next Chat
Phases 1 (`Tenant Context, GET/PUT /api/tenants/me, and /dashboard/settings`) and 2 (`Branches` Management, `/dashboard/businesses`, and Platform Admin Branch Map Details) are completed. Start the next session by asking to plan & implement **Phase 3 (`Services` Catalog, Branch Assignment & `/dashboard/services`)**, then proceed into **Phase 4 (Staff Invitations & Service Counters)**.


---

## 11. Frontend Design System & UI Guidelines (`apps/dashboard`)

All future dashboard pages (including Users Management, Audit Logs, Queues, and Reports) **MUST** follow these centralized design system rules rather than inventing page-specific styling:

### Design Tokens (`apps/dashboard/src/styles.css`)
* **Brand & Surface Palette**: Preserve Taboor's warm neutral background (`--background`: cream), crisp paper surfaces (`--card` / `--popover`), primary ink/teal (`--primary`, `--ring`), and subtle containers (`--surface-subtle`).
* **Input & Border Contrast**: Always use `--border` and `--input` with `--input-background` (do not use `bg-transparent` for primary search/form inputs on cream backgrounds).
* **Semantic Status Tokens**: Use `--success`/`--success-foreground`, `--warning`/`--warning-foreground`, `--info`/`--info-foreground`, and `--destructive` via the shared `Badge` component instead of hardcoded Tailwind palette colors.
* **Typography**:
  * English: `Inter Variable`; Arabic (`html[dir='rtl']`): `Tajawal`.
  * Page Title (`PageHeader`): `text-lg sm:text-xl md:text-2xl font-bold tracking-tight`.
  * Page Description (`PageHeader`): `text-xs sm:text-sm text-muted-foreground`.
  * Body & Table Text: `text-sm` (`14px`) with `leading-relaxed`.

### Shared Components (`apps/dashboard/src/components/`)
* **`Input` (`ui/input.tsx`)**: Standard `h-10` (`40px`) height, `bg-input-background`, `border-input`, clear hover/focus rings, and logical `ps-*`/`pe-*` padding when paired with leading icons or clear buttons.
* **`Button` (`ui/button.tsx`)**: Standardized sizes (`default`: `h-10`, `sm`: `h-8.5`, `lg`: `h-11`, `xs`: `h-7`, `icon`: `size-10`, `icon-sm`: `size-8.5`) and variants (`default`, `outline`, `secondary`, `ghost`, `destructive`, `link`).
* **`Badge` (`ui/badge.tsx`)**: Use `success`, `warning`, `info`, `destructive`, `muted`, `outline`, `secondary` variants. Never rely on color alone for status—pair with an icon or status dot.
* **`Table` (`ui/table.tsx`)**: `TableHeader` uses `bg-surface-subtle/75` (`h-11`, `px-4`), `TableCell` uses `px-4 py-3.5` (~52px row height). Wrap toolbars, tables, and pagination inside a unified `rounded-xl border border-border bg-card shadow-2xs overflow-hidden` surface.
* **Segmented Filter Controls**: Use `role="group"` with `border border-border bg-surface-subtle p-1 rounded-lg` and active pill `bg-card border border-border/80 shadow-2xs font-semibold` + `aria-pressed`.
* **Layout & Headers**: `ShellHeader` (`min-h-16`) hosts `PageHeader`; `DashboardShell` constrains main content to `max-w-[1600px] mx-auto w-full p-4 sm:p-6 lg:p-8`.

### RTL, LTR & Accessibility
* Always use logical CSS properties (`ms-*`, `me-*`, `ps-*`, `pe-*`, `start-*`, `end-*`, `text-start`, `text-end`, `border-s`).
* Flip directional icons (chevrons in pagination, sidebar sub-menus) based on `useDirection()` or `.icon-flip`.
* Preserve visible focus rings (`focus-visible:ring-3`), `aria-label` on icon-only buttons, and WCAG 2.2 AA contrast.

### Dialog & Confirmation Standard (`apps/dashboard`)
* **Standard Centered Dialog (`Dialog`, `ui/dialog.tsx`)**: Use for focused read-only inspections, dedicated permission editors, and tabular sub-views:
  * **Details Dialogs**: `w-[min(95vw,760px)] max-h-[88dvh]` with clear typographic `<dl>` hierarchy instead of a separate card per field, plus collapsible read-only groups where applicable.
  * **Large Task / Table Dialogs** (e.g., Manage Permissions, Assigned Users): `w-[min(95vw,900px)]` to `920px`, `max-h-[88dvh]`, fixed header & footer, independently scrollable body.
* **Hybrid Expandable Dialog (`ExpandableDialog`, `ui/expandable-dialog.tsx`)**: Use when a primary form has an optional complex configuration panel (e.g., Create Role / Edit Role + Permissions):
  * **Collapsed**: `560px` (`w-[min(95vw,560px)]`) with natural content height (`max-h-[90dvh]`).
  * **Expanded (`>= 1024px`)**: Smoothly expands to `1200px` (`lg:w-[min(95vw,1200px)] lg:h-[min(86dvh,780px)]`) with Primary Panel (`38%`) and Secondary Panel (`62%`).
  * **Tablet & Mobile (`< 1024px`)**: Switches inside the same dialog instance to a single-panel two-step flow (`Back` + `Confirm Selection`), preserving all entered form values and selections.
  * **Two-Stage `Escape`**: When the secondary panel is open, `Escape` collapses only the secondary panel and restores focus to its trigger button; a second `Escape` triggers unsaved-changes confirmation if dirty.
* **Confirmation Dialogs (`AlertDialog`, `ui/alert-dialog.tsx`)**: Use for all destructive, lifecycle, and discard-unsaved-changes confirmations (`w-[min(95vw,440px)]`, horizontal footer buttons, `variant="destructive"` for irreversible/discard actions, loading & disabled states). Never use `window.confirm` for standardized dialogs.
* **Shared Side Sheet (`Sheet`, `ui/sheet.tsx`)**: Preserved for existing features (`Plans`, `Tenants`, `Branches`, `Services`) using responsive `size="default" | "sm" | "lg"` variants.

### Responsive Table Row Actions Standard (`apps/dashboard`)
* **Shared Component (`ResponsiveRowActions`, `ui/responsive-row-actions.tsx`)**: All data tables adapting row actions to available table width MUST use `ResponsiveRowActions` paired with `Table` (`ui/table.tsx`), which observes `[data-slot="table-container"]` width via `ResizeObserver` (and marks `@container/table` + `data-container-mode`).
* **Action Definition Structure (`RowActionItem`)**: Define each row action once with `{ id, label, icon, onSelect, visible?, disabled?, disabledReason?, variant?, priority?, separatorBefore? }`. Never duplicate handlers or authorization checks between inline buttons and dropdown items.
* **Responsive Modes & Breakpoints** (measured against `[data-slot="table-container"]` `clientWidth`, responding automatically to viewport size and sidebar expand/collapse):
  * **Compact (`< 1200px`)**: Renders only the `36×36px` (`size-9`) three-dot dropdown trigger with all visible actions inside the menu.
  * **Intermediate (`1200px–1799px`)**: Renders the top `intermediateCount` (default `3`) highest-priority visible actions inline as `36×36px` icon buttons, and places only remaining actions in the dropdown (hiding the dropdown if none remain).
  * **Expanded (`>= 1800px`)**: Renders all visible actions inline on a single horizontal row (`gap-1.5`, `flex-nowrap`) and removes the dropdown.
* **Action Priority**: Sort visible actions by ascending `priority` (lower number = higher priority; e.g., `1: View Details`, `2: Edit`, `3: Manage Permissions`, `4: Assigned Users`, `5: Activate/Deactivate`, `6: Delete`).
* **Authorization & Restrictions**: Gate visibility at the action definition (`visible: canX && !isSystemRole`) so unauthorized or prohibited actions are never rendered in either inline or dropdown mode.
* **Accessibility & Tooltips**: Every icon button MUST provide a localized `aria-label`, `size-9` (`36×36px`) target with `size-4` Lucide icon, visible `focus-visible` ring, and a `Tooltip` triggered on both pointer hover and keyboard focus. Disabled actions with a `disabledReason` MUST wrap the disabled `Button` or `DropdownMenuItem` in a focusable `TooltipTrigger` wrapper (`tabIndex={0}`) so users can inspect why the action is blocked.
* **RTL & LTR Support**: Use logical alignment (`text-end` on the `w-px` Actions `TableHead`/`TableCell`, `justify-end` on `ResponsiveRowActions`, and `side="inline-start"` on dropdown tooltips) so Arabic RTL and English LTR mirror cleanly.
* **Future Table Integration**: Build `RowActionItem[]` inside each table row (for `Users`, `Plans`, `Tenants`, `Branches`, `Services`, `Subscriptions`) and pass it to `<ResponsiveRowActions actions={rowActions} menuLabel={t('actions.openMenu')} />` inside `<TableCell className="w-px text-end">`.

---

## 12. Project-Wide Testing & Quality Gate Standard

All future Taboor features and bug fixes **MUST** adhere to the following testing rules before closing a feature or merging into `development`:

* **Mandatory Feature Coverage**: Every new feature must include appropriate automated tests across all affected layers.
* **Backend Unit Tests**: Domain entities, FluentValidation validators, security registries, and isolated business logic require unit tests.
* **Backend Integration Tests**: API endpoints, MediatR pipelines, authorization policies, localization, and persistence behavior require integration tests. Critical SQL Server-dependent behavior (atomic replacements, transactions, collations, concurrency) must be verified against an isolated SQL Server LocalDB database where SQLite cannot accurately reproduce SQL Server behavior.
* **Negative & Security Scenarios**: Security-sensitive operations (authentication, RBAC/permissions, privilege escalation, tenant isolation, last-admin/self-lockout protection) require explicit negative test scenarios (`401`, `403`, `409`, `400`).
* **Frontend Component & Interaction Tests**: Frontend features require meaningful Vitest + React Testing Library + User Event + MSW tests covering rendering, filtering/sorting/pagination, dialogs/confirmations, permission-gated UI, error states, and localization.
* **Regression Tests**: Bug fixes require regression tests where practical.
* **Data Safety & Isolation**: Automated tests must **NEVER** modify production or hosted databases; use in-memory SQLite, ephemeral SQL Server LocalDB databases (dropped on teardown), or MSW mocks.
* **Determinism & Pre-Merge Gate**: Tests must be deterministic and independently executable, and all tests must pass before merging a feature branch into `development`.
* **Package Governance & Honest Reporting**: New .NET test dependencies must follow Central Package Management (`apps/api/Directory.Packages.props`), and coverage reports must always come from actual test execution.

### Verification & Coverage Commands
* **Backend build, tests & coverage** (from `apps/api`):
  ```powershell
  dotnet build Taboor.slnx
  dotnet test Taboor.slnx --no-build
  dotnet test Taboor.slnx --collect:"XPlat Code Coverage" --results-directory ./TestResults
  dotnet list Taboor.slnx package --vulnerable --include-transitive
  ```
* **Frontend type-check, lint, tests, coverage & build** (from `apps/dashboard`):
  ```powershell
  .\node_modules\.bin\tsc.cmd -p tsconfig.json --noEmit
  .\node_modules\.bin\eslint.cmd <modified-or-new-files>
  npm run test
  npm run test:coverage
  npm run build
  ```
