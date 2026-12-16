# Taboor — Phase 10: Platform Settings

> **Current Status:** **Steps 1–4 Complete & Verified** — Remaining functional settings sections (Steps 5–12) are **PENDING IMPLEMENTATION**.

---

## 1. Overall Phase 10 Implementation Roadmap

| Step | Section | Status |
|---|---|---|
| **Step 1** | **Centralized Platform Settings Infrastructure** | **Completed & Verified** |
| **Step 2** | **General Settings & Platform Branding** | **Completed & Verified** |
| **Step 3** | **Localization & Regional Settings** | **Completed & Verified** |
| **Step 4** | **Authentication Settings** | **Completed & Verified** |
| Step 5 | Security | Pending |
| Step 6 | Email & Email Templates | Pending |
| Step 7 | Notifications | Pending |
| Step 8 | Platform Announcements | Pending |
| Step 9 | Maintenance Mode | Pending |
| Step 10 | Legal Documents | Pending |
| Step 11 | System Health | Pending |
| Step 12 | Mobile App Settings | Pending |

---

## 2. Step 1 Architecture & Rationale

### Persistence Model (`Taboor_Domain` + `Taboor_Infrastructure`)
Platform Settings uses a **section-header + sparse-override** relational model instead of per-setting tables or unrestricted JSON blobs:

1. **`PlatformSettingSections`** (`PlatformSettingSection`):
   - `SectionKey` (PK, `nvarchar(64)`)
   - `Version` (`bigint`, starts at `1`, incremented on each committed update/reset)
   - `ConcurrencyStamp` (`nvarchar(64)`, EF Core `IsConcurrencyToken()`)
   - `CreatedAtUtc`, `UpdatedAtUtc`, `UpdatedByUserId`, `UpdatedByDisplayName`
   - *Purpose:* Provides independent section-level optimistic concurrency (`409 Conflict` protection), section versioning, and modification tracking even when all settings in a section are at code defaults.
2. **`PlatformSettingEntries`** (`PlatformSettingEntry`):
   - `SettingKey` (PK, `nvarchar(128)`)
   - `SectionKey` (FK -> `PlatformSettingSections.SectionKey`, `OnDelete(DeleteBehavior.Cascade)`)
   - `ValueType` (`nvarchar(32)` storing `PlatformSettingValueType`: `String`, `Integer`, `Decimal`, `Boolean`, `Enum`, `Url`, `Email`, `StringList`)
   - `SerializedValue` (`nvarchar(4000)`)
   - `Version`, `UpdatedAtUtc`, `UpdatedByUserId`, `UpdatedByDisplayName`
   - *Purpose:* Stores **only persisted overrides** (sparse storage). Restoring defaults removes override rows cleanly while incrementing the section `Version` and rotating `ConcurrencyStamp`.
   - *Trade-off:* Adding new settings in Steps 2–12 requires **zero EF Core schema migrations**, while preserving strict schema constraints and avoiding Support Settings / Feature Flags duplication.

### Code-Defined Settings Registry (`IPlatformSettingsRegistry`)
- `PlatformSettingsRegistry` (`Taboor_Application/Features/Settings/Registry/PlatformSettingsRegistry.cs`) is the single authoritative definition of sections and settings:
  - Stable setting & section keys (`PlatformSettingsSections`, `PlatformSettingsGroups`).
  - `PlatformSettingValueType`, `DefaultValue`, `PlatformSettingValidationRules` (`Required`, `MinLength`, `MaxLength`, `MinValue`, `MaxValue`, `AllowedValues`, `RequireHttpsUrl`, `CustomValidator`), and section-level `SectionValidator` delegates.
  - `RequiredViewPermission`, `RequiredManagePermission`, localization keys (`SettingsResources`), `IsPublic`, `IsEditable`, `IsSensitive`, and `RuntimeBehaviorKey`.
- Unknown setting keys, read-only settings, duplicate keys, unknown section references, and `IsPublic && IsSensitive` definitions are rejected deterministically.
- In Step 1, `PlatformSettingsRegistry.Default` registers all 11 planned sections (`IsImplemented = false`, 0 active production settings) so no fake production settings are exposed.

### Configuration Precedence
1. **Infrastructure & Secrets (Non-Dashboard):** Connection strings (`ConnectionStrings:DefaultConnectionString`), JWT signing key (`JWT:Key`), OAuth secrets (`Authentication:*`), SMTP credentials (`GoogleSMTP:Password`), DataProtection keys, and hosting config remain outside dashboard-managed settings and are never exposed via settings APIs or audit logs.
2. **Persisted Platform Overrides (`PlatformSettingEntries`):** Non-sensitive runtime settings updated by authorized administrators.
3. **Code-Defined Defaults (`PlatformSettingsRegistry`):** Safe fallback values defined in code.

### Strongly Typed Access (`IPlatformSettingsService`)
- `GetValueAsync<T>(settingKey)` — resolves effective value and converts deterministically via `PlatformSettingValueConverter` using `CultureInfo.InvariantCulture`.
- `GetSectionModelAsync<TSection>(sectionKey, mapper)` — maps an entire section into a strongly typed domain/application record.
- `UpdateSectionAsync(...)` / `ResetSectionAsync(...)` — validates, enforces `ExpectedConcurrencyStamp`, persists atomically with `AuditLogs`, and invalidates cache **only after commit**.

### Caching Strategy & Multi-Instance Limitations (`IPlatformSettingsCache`)
- `PlatformSettingsCache` caches section snapshots in `IMemoryCache` with a bounded **5-minute (`300s`) TTL** and `CancellationChangeToken` support.
- Invalidation happens **exclusively after** `SaveChangesAsync` succeeds; failed validation or concurrency conflicts never poison the cache.
- **Multi-Instance Limitation:** Without Redis or a distributed backplane, other IIS/app instances observe committed changes within the bounded 5-minute TTL or upon process restart. Immediate cross-instance invalidation is intentionally not claimed.

### Validation, Concurrency, Permissions & Audit Integration
- **Validation (`IPlatformSettingValidator`):** Validates types, required fields, string lengths, numeric ranges, enums, HTTP/HTTPS URLs, emails, read-only guards, unknown keys, and cross-field section rules before any database write.
- **Concurrency:** `ExpectedConcurrencyStamp` is required (`initial` before first persisted row, or the latest GUID stamp). Stale stamps return HTTP `409 Conflict` (`Errors.ConcurrencyConflict`).
- **Permissions (`Permissions.Settings`):**
  - `Platform.Settings.View`
  - `Platform.Settings.Manage`
  - `Platform.Settings.RestoreDefaults`
  - `Platform.Settings.ViewHistory`
  All localized in `PermissionResources(.ar).resx`.
- **History & Audit (`IAuditLogService`):**
  - `HistoryModuleKeys.Settings` (`settings`), `HistoryEventKeys.PlatformSettingsUpdated` (`settings.section_updated`), `HistoryEventKeys.PlatformSettingsReset` (`settings.section_reset`).
  - Persisted atomically in the same `SaveChangesAsync` call (`saveChanges: false` before commit).
  - Sensitive values (`IsSensitive = true`) are explicitly redacted (`[REDACTED]`), and no-op updates skip audit recording.

### Public Configuration Security (`/api/public/platform-config`)
- `[AllowAnonymous]` endpoint returns `PublicPlatformConfigDto` containing **only** settings explicitly marked `IsPublic == true && IsSensitive == false`.
- Internal registry metadata, private settings, and secrets are never exposed.

---

## 3. Existing Runtime Defaults Inventory (Unchanged in Step 1)

| Area | Current Source | Observed Default / Behavior |
|---|---|---|
| ASP.NET Core Identity Password | Hardcoded (`InfrastructureContainer.cs`) | `RequiredLength = 8`, `RequireDigit = true`, `RequireUppercase = true`, `RequireLowercase = false`, `RequireNonAlphanumeric = false` |
| Account Lockout | Hardcoded (`InfrastructureContainer.cs`) | `MaxFailedAccessAttempts = 10`, `DefaultLockoutTimeSpan = 2 hours`, `AllowedForNewUsers = true` |
| JWT Access Token | Config/Hardcoded (`TokenService.cs`) | `JWT:AccessTokenExpiryMinutes` (`15` in `appsettings.json`, fallback `15` min) |
| Refresh Token | Hardcoded (`LoginCommandHandler.cs` / `RefreshTokenCommandHandler.cs`) | `30 days` (`RememberMe = true`) / `7 days` (`RememberMe = false` & rotation) |
| OTP Codes | Hardcoded (`OtpCode.cs`, `SendVerificationCodeCommandHandler.cs`) | 6 digits (`100000–999999`), `10` min expiry, `30` min verified window |
| User Invitations & Email Change | Config/Hardcoded (`CreatePlatformUserCommandHandler.cs`, `RequestUserEmailChangeCommandHandler.cs`) | `Users:InvitationExpiryHours` (fallback `48h`), `Users:EmailChangeExpiryHours` (fallback `24h`), `Users:PasswordResetExpiryMinutes` (fallback `60m`) |
| Localization | Hardcoded (`Program.cs`) | Supported: `["ar", "en"]`, Default: `"en"`, `AcceptLanguageHeaderRequestCultureProvider` |
| Email Sender | Config/Hardcoded (`EmailSender.cs`, `appsettings.json`) | Host `smtp.gmail.com:587`, sender `"Taboor" <taboor15@gmail.com>` |
| Antiforgery & Rate Limiter | Hardcoded (`Program.cs`) | Cookie `XSRF-TOKEN` (`SameSite=None`, `Secure=Always`), `"PublicTokenPolicy"` (`20 req / 1 min` per IP) |
| Tenant Defaults | Options (`TenantDefaultsOptions.cs`) | `CountryCode = "EG"`, `DefaultLanguage = "ar"`, `TimeZone = "Africa/Cairo"`, `Currency = "EGP"` |

---

## 4. Database Migration

- Migration: `20261214114101_AddPlatformSettingsInfrastructurePhase10`
- Verified fresh creation (`Taboor_Phase10_FreshVerify`) and staged upgrade from Phase 9 (`20261214032027_AddAgentPreferredPresenceStatus` -> `20261214114101_AddPlatformSettingsInfrastructurePhase10`) with zero pending EF Core model changes.
- **Package Manager Console command (owner use):**
  ```powershell
  Update-Database -Migration 20261214114101_AddPlatformSettingsInfrastructurePhase10
  ```

---

## 5. Integration Conventions for Subsequent Steps (Steps 2–12)

To implement a new section (starting with **Step 2: General Settings**):
1. Register setting definitions in `PlatformSettingsRegistry.cs` under the target section and flip `IsImplemented: true` on that `PlatformSettingSectionDefinition`.
2. Add localized setting titles/descriptions to `SettingsResources.resx` and `SettingsResources.ar.resx`.
3. Define a strongly typed section options record and consume it via `IPlatformSettingsService.GetSectionModelAsync(...)` or `GetValueAsync<T>(...)`.
4. Add section-specific cross-field validation via `SectionValidator` if required.
5. Frontend `PlatformSettingsWorkspace.tsx` automatically renders editable controls (`String`, `Integer`, `Decimal`, `Boolean`, `Enum`, `Url`, `Email`) with validation, `ConcurrencyStamp` protection, `Save Changes`, `Restore Defaults`, and `SettingsUnsavedChangesGuard` — or plug in a custom section editor when specialized UX is needed.

---

## 6. Step 2 — General Settings & Platform Branding (Completed)

### Registered General Settings (`PlatformSettingsRegistry.cs` & `GeneralPlatformSettings.cs`)
Activated `PlatformSettingsSections.General` (`IsImplemented = true`) with **22 registered settings** across 5 groups:
1. **Platform Identity (`general.platformNameEn`, `general.platformNameAr`, `general.platformDescriptionEn`, `general.platformDescriptionAr`)**: Required bilingual names (`"Taboor"` / `"طابور"`) and default descriptions; HTML/script injection rejected.
2. **Brand Assets (`general.lightLogoAsset`, `general.darkLogoAsset`, `general.faviconAsset`)**: Default `null` (preserves bundled `TaboorMark` SVG and default browser icon). Stores safe asset identifiers only — never binary or Base64 data.
3. **Contact Information (`general.supportEmail`, `general.businessEmail`, `general.contactPhone`, `general.whatsappNumber`, `general.officialWebsite`)**: Optional fields (`null` by default); supports Egyptian and international phone numbers (`7–15` digits) and HTTP/HTTPS URLs.
4. **Social Media (`general.facebookUrl`, `general.instagramUrl`, `general.linkedinUrl`, `general.xUrl`, `general.youtubeUrl`, `general.tiktokUrl`)**: Optional HTTP/HTTPS URLs (`null` by default); empty links are omitted (`null`) in public responses.
5. **Company Information (`general.companyAddressEn`, `general.companyAddressAr`, `general.copyrightTextEn`, `general.copyrightTextAr`)**: Optional addresses (`null`) and default bilingual copyright text (`"© 2026 Taboor. All rights reserved."` / `"© 2026 طابور. جميع الحقوق محفوظة."`).

### Section-Specific Permissions & Hierarchy
- Added `Platform.Settings.General.View`, `Platform.Settings.General.Manage`, and `Platform.Settings.General.RestoreDefaults` (localized in EN/AR).
- **Authorization Hierarchy:** Accessing or modifying `general` requires both the global permission (`Platform.Settings.View` / `Manage` / `RestoreDefaults`) and the matching section permission (`Platform.Settings.General.*`). `PlatformAdmin` role accounts receive all `PermissionRegistry.Default` keys automatically.

### Brand Asset Storage (`PlatformBrandingAssetStorage.cs`)
- **Storage Root:** `App_Data/PlatformBranding` (configurable via `PlatformBranding:StoragePath` for MonsterASP/IIS persistent storage outside `wwwroot` and separate from private `App_Data/SupportAttachments`).
- **Validation:** Enforces size limits (**2 MB** for logos, **512 KB** for favicons), allowed extensions (`.png`, `.webp` for logos; `.png`, `.webp`, `.ico` for favicons; **SVG explicitly rejected**), magic-byte image header decoding + dimension bounds (`32–2048px` logos, `16–512px` favicons), and path-traversal protection (`^[a-zA-Z0-9._-]+$` + `Path.GetFullPath`).
- **Staging & Cleanup:** Uploads via `POST /api/platform/settings/general/assets/{assetKind}` go to `_staging/` for authenticated preview (`/api/platform/settings/general/assets/staging/{id}`). Only upon a successful `PUT /api/platform/settings/sections/general` commit is the asset promoted to `active/`, and superseded or reset active assets are deleted **only after DB commit succeeds**. Stale staging files >24h are pruned automatically.
- **Public Serving:** `GET /api/public/platform-branding/assets/{assetId}?v={version}` (`[AllowAnonymous]`) validates against active configured asset IDs and serves with `X-Content-Type-Options: nosniff` and `Cache-Control: public, max-age=31536000, immutable`.

### Runtime Branding Integration & Isolation
- **Public Config (`GET /api/public/platform-config`):** Exposes allowlisted `PublicPlatformBrandingDto` alongside `Settings` with zero secrets, zero admin metadata, and zero internal paths.
- **Dashboard (`Logo.tsx`, `__root.tsx`, `usePublicBranding`):** Updates Platform Admin sidebar, Business Dashboard shell navigation, public auth pages (`/login`, `/reset-password`, `/set-password`, `/accept-invitation`, `/verify-email-change`), browser `document.title`, and `<link rel="icon">` cleanly with automatic fallback to bundled `TaboorMark` if assets are unset or fail to load. Tenant names, logos, and contact details (`WorkspaceSwitcher`, `BusinessProfileCard`) remain strictly isolated.
- **Emails (`EmailTemplateService.cs`):** Integrates configured bilingual `PlatformName`, `LightLogoUrl` (using `Dashboard:Origin` when set), `SupportEmail` (`mailto:` link), and `CopyrightText` across verification, password reset, welcome, invitation, and email-change templates without changing SMTP or token behavior.
- **Exports (`PdfExportFileGenerator.cs`, `WordExportFileGenerator.cs`, `ExcelExportFileGenerator.cs`):** Integrates configured localized `PlatformName` into PDF headers/footers, Word headers/footers, and Excel summary sheet titles while keeping CSV exports strictly tabular.

### Deployment Prerequisites (MonsterASP / IIS)
- Ensure IIS application pool identity has read/write/delete permissions on `App_Data/PlatformBranding` (or configure `PlatformBranding:StoragePath` to a persistent folder preserved across WebDeploy releases).
- No additional EF Core migration is required beyond Step 1 (`20261214114101_AddPlatformSettingsInfrastructurePhase10`).

---

## 7. Step 3 — Localization & Regional Settings (Completed)

### Registered Localization Settings (`PlatformSettingsRegistry.cs` & `LocalizationPlatformSettings.cs`)
Activated `PlatformSettingsSections.Localization` (`IsImplemented = true`) with **9 registered settings** across 4 groups, using compatibility defaults that preserve existing runtime behavior until explicitly overridden:
1. **Language Settings:**
   - `localization.defaultLanguage` (`"en"`, allowed: `ar`, `en`; must be included in `enabledLanguages`).
   - `localization.enabledLanguages` (`["ar","en"]`; non-empty JSON array constrained strictly to languages with real application `.resx` / i18next translation resources).
2. **Regional Settings:**
   - `localization.defaultCountry` (`"EG"`, validated against ISO 3166-1 alpha-2 region codes).
   - `localization.defaultTimeZone` (`"Africa/Cairo"`, validated against `TimeZoneInfo` / IANA identifiers).
   - `localization.defaultCurrency` (`"EGP"`, validated ISO 4217 code matching currently supported billing currency).
3. **Date & Time Formatting:**
   - `localization.dateFormat` (`"DD/MM/YYYY"`, allowed: `DD/MM/YYYY`, `MM/DD/YYYY`, `YYYY-MM-DD`, `DD MMM YYYY`; always Gregorian).
   - `localization.timeFormat` (`"12h"`, allowed: `12h`, `24h`).
   - `localization.firstDayOfWeek` (`"Saturday"`, allowed: `Saturday`–`Friday`).
4. **Number Formatting:**
   - `localization.numeralSystem` (`"Western"`, allowed: `Western` `0-9`, `ArabicIndic` `٠-٩`).

### Section-Specific Permissions
- Added `Platform.Settings.Localization.View`, `Platform.Settings.Localization.Manage`, and `Platform.Settings.Localization.RestoreDefaults` (localized in EN/AR).
- Requires both the global `Platform.Settings.*` permission and the matching `Platform.Settings.Localization.*` permission.

### Runtime Integration & Precedence Rules
- **Per-Request Localization (`PlatformRequestCultureProvider.cs` & `Program.cs`):** Resolves culture per HTTP request without mutating process-wide `CultureInfo.DefaultThreadCurrentCulture`. Precedence: explicit valid query/header (`?culture=`, `Accept-Language`) -> authenticated user preference -> Platform `DefaultLanguage` -> `"en"`. Disabled languages fall back safely without modifying stored preferences, and `ApplyCurrentCultureToResponseHeaders = true` reflects the effective culture.
- **Public Config (`GET /api/public/platform-config`):** Exposes allowlisted `PublicPlatformLocalizationDto` (`localization` object).
- **Emails & Notifications (`NotificationService.cs`, `ForgotPasswordCommandHandler.cs`, `ResetPasswordCommandHandler.cs`, `CreatePlatformUserCommand.cs`, `AdminResetPasswordCommand.cs`, `RequestUserEmailChangeCommand.cs`, `ResendUserInvitationCommand.cs`, `CreateTenantCommandHandler.cs`):** Resolve email/notification language via `LocalizationPlatformSettings.ResolveEffectiveLanguage(...)` with safe disabled-language fallback.
- **Tenant Creation Isolation (`CreateTenantCommandHandler.cs`):** Preserves Egypt-first onboarding defaults (`EG`, `ar`, `Africa/Cairo`, `EGP`) until Localization overrides are explicitly saved, while respecting disabled-language fallback and keeping existing tenants isolated.
- **Reports & DST-Safe Timezone Boundaries (`ReportDateRangeResolver.cs` & all 7 Report Query Handlers):** Resolve report date ranges in the configured `DefaultTimeZone` (DST-safe) and include `period.TimeZoneId` + `loc.SectionVersion` in report cache keys.
- **Centralized Formatting & Exports (`PlatformFormattingService.cs`, `PdfExportFileGenerator.cs`, `WordExportFileGenerator.cs`, `ExcelExportFileGenerator.cs`):** Format `GeneratedAtUtc`, dates, times, numbers, percentages, and currencies for PDF/Word/Excel metadata using configured timezone, date/time format, and numeral system while keeping underlying UTC timestamps, Excel numeric cells, CSV data, and machine-readable identifiers unaltered.
- **Frontend UI & Formatting (`platform-format.ts`, `date-format.ts`, `use-public-localization.ts`, `ShellHeader.tsx`, `NavUser.tsx`, `LocalizationSettingsEditor.tsx`, `LocalizationSettingsContextSummary.tsx`):**
  - Syncs anonymous initial default language and safe disabled-language fallback in `__root.tsx` without erasing stored `taboor_user_lang` preferences.
  - Filters language switchers in `ShellHeader` and `NavUser` by `enabledLanguages` (hiding when only 1 language is enabled).
  - Provides searchable Country & IANA Timezone comboboxes, live formatting preview with Draft badge, `ConcurrencyStamp` protection, `Save Changes`, `Restore Defaults`, and EN/AR RTL/LTR support.
  - Reuses the Step 1 migration (`20261214114101_AddPlatformSettingsInfrastructurePhase10`); no new migration is required.
- **Step 3 Polish & Verification Completed:** Replaced invalid `aria-title` props with `aria-label` in `LocalizationSettingsEditor.tsx`, integrated `firstDayOfWeek` via `getOrderedWeekDays` in `platform-format.ts`, `SupportSettingsForms.tsx`, and `WorkingHoursEditor.tsx`, and verified EN/AR responsive layouts.

---

## 8. Step 4 — Authentication Settings (Completed)

### Authentication Entry-Point Inventory
- **Web & Native Auth (`AuthController.cs`):** `Login`, `refresh`, `revoke`, `logout`, `csrf-token`, `forgot-password`, `verify-reset-code`, `reset-password`, `Register`, `verify-email`, `send-code`, `ExternalLogin`, `ExternalLoginCallback`, `ExternalLoginConfirmation`, `GoogleMobile`, `FacebookMobile`, `facebook-callback`.
- **Invitations & Email Change (`PublicInvitationsController.cs`, `PlatformUsersController.cs`, `TenantsController.cs`):** `ValidateInvitation`, `AcceptInvitation`, `VerifyEmailChange`, `CreatePlatformUser`, `ResendUserInvitation`, `AdminResetPassword`, `RequestUserEmailChange`, `CreateTenant` (owner invite), `AddOrInviteTenantMember`.
- **Unsupported Channels:** Apple Sign-In and SMS Phone Verification are not implemented in this codebase and are surfaced as read-only `Not Supported` items without fake toggles.

### Registered Settings & Compatibility Defaults (`AuthenticationPlatformSettings.cs`)
Activated `PlatformSettingsSections.Authentication` (`IsImplemented = true`) with **14 registered settings**:
1. **Registration:** `authentication.customerRegistrationEnabled` (`true`, public), `authentication.businessRegistrationEnabled` (`true`, public), `authentication.invitationRegistrationEnabled` (`true`, private).
2. **Methods:** `authentication.emailPasswordEnabled` (`true`, public), `authentication.googleEnabled` (`true`, public), `authentication.facebookEnabled` (`true`, public).
3. **Verification:** `authentication.emailVerificationRequired` (`true`, public).
4. **OTP Configuration:** `authentication.otpExpiryMinutes` (`10`, `1–30`; recommended `5`), `authentication.otpResendCooldownSeconds` (`0`, `0–600`, public; recommended `60`), `authentication.otpMaxVerificationAttempts` (`0`, `0–20`; recommended `5`), `authentication.otpVerifiedWindowMinutes` (`30`, `5–120`).
5. **Invitations & Recovery:** `authentication.invitationExpiryHours` (`48`, `1–720`), `authentication.passwordResetExpiryMinutes` (`60`, `5–1440`), `authentication.emailChangeExpiryHours` (`24`, `1–168`).

### Security, Lockout Protection & Cache Consistency
- **Permissions (`Permissions.Settings.Authentication.*`):** `View`, `Manage`, and `RestoreDefaults` localized in EN/AR and paired with global `Platform.Settings.*` permissions.
- **Administrator Lockout Protection (`AuthenticationPolicyService.cs`):** Rejects saving/resetting Authentication Settings if no active non-deleted, non-blocked administrator retains a usable, genuinely configured login method, or if `emailPasswordEnabled` is disabled with zero admins holding a configured & linked Google/Facebook login. `LoginCommandHandler` enforces `emailPasswordEnabled` for all ordinary users while preserving a narrowly scoped RBAC-verified administrative password recovery path.
- **Provider Status & Accessibility (`GET /api/platform/settings/authentication/status`):** Reports Web/Mobile configuration presence without exposing OAuth secrets, alongside real aggregate user/admin accessibility counts.
- **Security-Critical Cache Consistency (`PlatformSettingsService.cs`):** `PlatformSettingsSections.Authentication` performs a lightweight scalar DB `Version` check on cache hit so cross-instance updates take effect immediately on the next authentication request.
- **Durable OTP Protection (`OtpPolicyHelper.cs` & `OtpCode.cs`):** Tracks `FailedAttempts` and `LastAttemptAtUtc` durably in SQL Server, serializes concurrent resend requests per `(Purpose, Email)` (`429 Too Many Requests` + `Retry-After`), atomically increments failed attempts via `ExecuteUpdateAsync`, and preserves account enumeration protection.

### Public Configuration Contract (`GET /api/public/platform-config`)
- Extends `PublicPlatformConfigDto` with allowlisted `PublicPlatformAuthenticationDto` (`customerRegistrationEnabled`, `businessRegistrationEnabled`, `emailPasswordEnabled`, effective `googleEnabled`, effective `facebookEnabled`, `appleEnabled: false`, `emailVerificationRequired`, `otpResendCooldownSeconds`).
- Consumed by `LoginForm.tsx` (disabled notice + localized 403 error display) and `PasswordFlowForm.tsx` (live OTP resend countdown & `429` `Retry-After` handling).

### Database Migration
- **Migration:** `20261214142236_AddOtpAttemptTrackingPhase10` (adds `FailedAttempts` default `0` and nullable `LastAttemptAtUtc` to `OtpCodes`).
- **Package Manager Console command (owner use):**
  ```powershell
  Update-Database -Migration 20261214142236_AddOtpAttemptTrackingPhase10
  ```

### Coverage Scope Reconciliation & Regression Results
- **Why Step 2 vs Step 3 differed:** Step 2 (`1731/1883` lines, `579/723` branches, `79` classes) measured Settings/Branding/Email/Export classes, whereas Step 3 (`5244/5376` lines, `545/667` branches, `88` classes) included generated `.resx` designer classes (inflating lines with zero branches) while omitting some branched classes.
- **Reproducible Cumulative Phase 10 Core Scope (`116` classes across `Features/Settings/**`, `PlatformSettings*`, `PublicPlatformConfig*`, `OtpPolicyHelper`, `PlatformRequestCultureProvider`, `PlatformFormattingService`, `PlatformBrandingAssetStorage`, excluding `*.Designer.cs` and `Migrations/*`):**
  - **Backend:** **238/238 passing** (`0` failed, `0` skipped); **92.89% Lines (`2614 / 2814`)**, **79.76% Branches (`800 / 1003`)**.
  - **Frontend:** **141/141 passing** across 19 test files; **83.85% Lines**, **75.19% Branches** (`src/feature/settings/**`, `src/components/settings/**`, `src/lib/platform-format.ts`, `logo.tsx`, `ShellHeader.tsx`, `NavUser.tsx`, `LoginForm.tsx`, `PasswordFlowForm.tsx`).
- **Security & Build Gates:** `dotnet build` (`0` warnings, `0` errors), `dotnet ef migrations has-pending-model-changes` (no pending changes), NuGet & `npm audit --omit=dev` (`0` vulnerabilities), `tsc --noEmit`, `eslint`, and `vite build` all passed.

---

## 9. Step 5 — Security & Session Management Settings (Completed)

### Existing Compatibility Defaults Verified
| Setting | Compatibility Default | Registry Key |
|---|---|---|
| Password Min / Max Length | `8` / `128` | `security.passwordMinLength`, `security.passwordMaxLength` |
| Require Uppercase / Lowercase / Digit / Special | `true` / `false` / `true` / `false` | `security.passwordRequireUppercase`, `Lowercase`, `Digit`, `NonAlphanumeric` |
| Reject Common Passwords / History Count | `false` / `0` | `security.passwordRejectCommonPasswords`, `security.passwordHistoryCount` |
| Account Lockout Enabled / Max Attempts / Duration | `true` / `10` / `120 min` | `security.accountLockoutEnabled`, `maxFailedLoginAttempts`, `accountLockoutMinutes` |
| Access / Refresh / Remember Me Lifetime | `15 min` / `7 days` / `30 days` | `security.accessTokenExpiryMinutes`, `refreshTokenExpiryDays`, `rememberMeExpiryDays` |
| Max Concurrent Active Sessions | `null` (Unlimited) | `security.maxConcurrentSessions` |
| Notify New Session / Password Changed / Lockout / Revoked | `false` / `true` / `true` / `true` | `security.notifyNewSession`, `notifyPasswordChanged`, `notifyAccountLockout`, `notifySessionRevoked` |

### Key Implementation Details
- **Permissions (`Permissions.Settings.Security.*`):** `View`, `Manage`, `RestoreDefaults` localized in EN/AR (`PermissionResources(.ar).resx`).
- **Dynamic Password Policy (`DynamicPasswordPolicyService.cs` & `CommonPasswordsCatalog.cs`):**
  - Replaces static `PasswordValidator<ApplicationUser>` with `DynamicPasswordValidator` (`IPasswordValidator<ApplicationUser>`, `IDynamicPasswordPolicyService`), gracefully falling back to compatibility defaults if the `security` section is absent in custom registries.
  - Enforces runtime min/max length, character classes, local zero-dependency common-password rejection, and bounded `UserPasswordHistory` reuse checks during registration, invitation acceptance, and password reset without invalidating existing users' stored password hashes.
  - Removed hardcoded `.MinimumLength(8)` from `RegisterValidator`, `ResetPasswordValidator`, and `AcceptInvitationValidator` so admin-configured bounds down to 6 characters work end-to-end.
- **Dynamic Lockout, Token Lifetimes & Session Controls (`LoginCommandHandler.cs`, `RefreshTokenCommandHandler.cs`, `TokenService.cs`, `AuthController.cs`, `SecurityRuntimeService.cs`):**
  - Atomic `ExecuteUpdateAsync` failed-attempt counter & dynamic lockout threshold/duration when overridden from defaults; verified OTP password reset clears `LockoutEnd` and `AccessFailedCount`.
  - Newly issued JWTs use `AccessTokenExpiryMinutes`; `RefreshToken.IsRememberMe` preserves Remember Me vs standard session lifetime across token rotation without privilege escalation; `AuthController` cookie expiration aligns with `RefreshTokenExpiry`.
  - `EnsureSessionCapacityAsync` enforces optional `MaxConcurrentSessions` across password, web OAuth, and mobile OAuth logins; security notifications dispatch via `INotificationService`.
  - Mandatory session revocation on verified password reset and email change remains always enforced (non-disableable in backend and locked in UI).
- **Step 4 Remediations & Step 2/3 Verification:**
  - `OtpPolicyHelper.AcquireResendLockScopeAsync` uses SQL Server `sp_getapplock` inside a `Serializable` transaction for cross-instance OTP resend protection (with `SemaphoreSlim` fallback on SQLite).
  - `PublicPlatformAuthenticationDto.BusinessRegistrationAvailable` explicitly reports `false` until self-service business signup is implemented.
  - Added `SqlServerSecurityIntegrationTests` verifying concurrent SQL Server `sp_getapplock` OTP cooldown, branded & localized emails, and PDF/Word/Excel/CSV exports.

### Database Migration
- **Migration:** `20261214173740_AddSecuritySettingsPhase10` (adds `RefreshTokens.IsRememberMe` and `UserPasswordHistories` table with `IX_UserPasswordHistories_UserId_CreatedAtUtc`).
- **Package Manager Console command (owner use):**
  ```powershell
  Update-Database -Migration 20261214173740_AddSecuritySettingsPhase10
  ```

### Step 5 Regression & Coverage Results
- **Backend:** **245/245 passing** (`0` failed, `0` skipped); Phase 10 scoped coverage: **96.60% Lines (`6902/7145`)**, **81.01% Branches (`960/1185`)**.
- **Frontend:** **142/142 passing** across `19` test files; Phase 10 scoped coverage: **87.2% Lines**, **80.2% Branches**.
- **Build & Security Gates:** `dotnet build` (`0` warnings, `0` errors), `dotnet ef migrations has-pending-model-changes` (no pending changes), NuGet & `npm audit --omit=dev` (`0` vulnerabilities), `tsc --noEmit`, `eslint` (Phase 10 files: `0` errors), and `vite build` all passed.

---

## Step 6 — Email Settings & Template Management

### Architecture & Persistence
- **Email Section Settings (`EmailPlatformSettings`):** Registered in `PlatformSettingsRegistry` (`email.senderNameEn`, `email.senderNameAr`, `email.senderEmail`, `email.replyToEmail`) with CRLF/header-injection rejection, HTML rejection, and `GeneralPlatformSettings` display-name fallback. SMTP host/port/username/password/TLS remain strictly server-side (`GoogleSMTP:*`), never exposed to the client or audit logs.
- **Template Registry (`EmailTemplateRegistry`):** Authoritative code-defined catalog of all 9 genuinely implemented email templates across 4 categories (`AccountAndAuth`: `auth.email_verification_otp`, `auth.password_reset_otp`, `auth.password_reset_confirmation`; `InvitationsAndBusiness`: `invitations.user_invitation`, `tenants.owner_welcome`, `account.email_change_verification`, `account.email_change_notification`; `Support`: `support.ticket_notification`; `Security`: `security.notification_alert`), each with typed variable contracts (`EmailVariableType`), sensitivity flags, and bilingual EN/AR bundled defaults.
- **Dedicated Persistence (`EmailTemplate`, `EmailTemplateDraft`, `EmailTemplateVersion`, `EmailDeliveryLog`):** Draft edits never alter live email rendering until published; publishing creates immutable `EmailTemplateVersion` snapshots; `ActivateBundledDefault` clears `ActiveVersionId` while preserving historical versions.
- **Security & Validation Engine (`EmailTemplateEngine`):** Uses `HtmlSanitizer` `11.0.88` + `AngleSharp` AST inspection to block `<script>`, event handlers, `javascript:`/`data:` URIs, CSS `expression()`/`@import`, unknown/malformed variables, hidden/commented required variables, and missing `<a href="{{...}}">` action links, while surfacing non-blocking warnings (long subjects, missing `alt`, wide layout, `@media`/flex/grid). Context-aware HTML encoding and DOM-based plain-text generation run at render time.
- **Runtime Integration & Delivery Logs:** `IEmailManagementService.SendTemplatedEmailAsync` integrates into Auth, Users, Tenants, and `NotificationService`, automatically falling back to the bundled default template if a custom published version fails runtime validation, and records `EmailDeliveryLog` entries without OTPs, tokens, or reset links. `EmailSender` resolves bilingual `From` display names, `SenderEmail`, and `ReplyToEmail` with a `15s` SMTP timeout.
- **Permissions (`Permissions.Settings.Email.*`):** 12 granular EN/AR-localized permissions (`View`, `Manage`, `RestoreDefaults`, `ViewTemplates`, `EditTemplates`, `PublishTemplates`, `ViewTemplateHistory`, `RestoreTemplateVersion`, `SendTest`, `TestConnection`, `ViewDeliveryLogs`, `ViewRecipientDetails` for recipient email masking).
- **Frontend Workspace (`/platform-settings?section=email`):**
  - **Configuration Tab:** Bilingual Sender Identity, read-only SMTP Service Status card, and on-demand `Test Connection`.
  - **Email Templates Tab:** 9-template catalog with search/category/status filters -> full-featured Editor with Visual Block Builder (`EmailVisualBlockEditor`), lazy-loaded local Monaco HTML/CSS Editor (`@monaco-editor/react` + `monaco-editor@0.53.0` + local Vite `?worker` bundles), Split view, sandboxed `<iframe sandbox="allow-popups">` Live Preview (Desktop 620px / Mobile 375px / Plain Text), Undo/Redo, Version History diff & restore (`EmailTemplateHistoryDialog`), and Test Email dialog (`SendTestEmailDialog`).
  - **Delivery Logs Tab:** Filterable delivery log table with recipient masking (`u***@domain`) when `ViewRecipientDetails` is absent.

### Database Migration & Hosting Notes
- **Migration:** `20261214202044_AddEmailSettingsAndTemplatesPhase10` (adds `EmailTemplates`, `EmailTemplateDrafts`, `EmailTemplateVersions`, `EmailDeliveryLogs`).
- **Package Manager Console command (owner use):**
  ```powershell
  Update-Database -Migration 20261214202044_AddEmailSettingsAndTemplatesPhase10
  ```
- **MonsterASP / IIS Notes:** Configure `GoogleSMTP:Host`, `Port`, `Username`, `Password`, `UseSsl`, `SenderEmail`, and `SenderName` via hosting environment variables / server-side secrets; never store SMTP credentials in the database.

### Step 6 Regression & Coverage Results
- **Backend:** **252/252 passing** (`0` failed, `0` skipped), including `EmailSettingsAndTemplatesTests` and `SqlServerEmailIntegrationTests` (real local `TcpListener` MailKit SMTP submission + SQL Server concurrent publish protection); Phase 10 scoped coverage: **95.38% Lines (`9106/9547`)**, **74.52% Branches (`1269/1703`)** *(overall solution build `0` warnings/errors; NuGet audit `0` vulnerabilities; EF Core `has-pending-model-changes`: no changes)*.
- **Frontend:** **144/144 passing** across `19` test files; `src/feature/settings/**` scoped coverage: **85.23% Lines**, **75.06% Branches**; `tsc --noEmit` (`0` errors), targeted `eslint` (`0` errors), `vite build` (`0` errors), and `npm audit --omit=dev` (`0` vulnerabilities).


