# Taboor — Phase 9: Enterprise Support Tickets & Real-Time Customer Support

## 1. Overview
Phase 9 introduces a centralized, multi-source Customer Support & Real-Time Messaging platform for Taboor (`feature/platform-support-tickets`), integrating:
- **Backend (`apps/api`)**: Domain entities (`SupportTicket`, `SupportTicketMessage`, `SupportTicketAttachment`, `SupportCategory`, `SupportTeam`, `SupportAgentProfile`, `SupportCannedResponse`, `SupportSavedView`, `SupportTemporaryAccessRequest`, `SupportTicketCsat`, `SupportSettings`, `PlatformNotification`), 24 `Platform.Support.*` permissions, 21 `HistoryEventKeys.Support*` audit events, SignalR hub (`/hubs/support`), SLA business-hours calculator, hybrid assignment, attachment storage, background sweep worker, support analytics, and Phase 8 direct-download export providers (`support`, `reports.support`).
- **Frontend (`apps/dashboard`)**: 3-panel real-time Inbox & Table views (`/support-tickets`), Ticket Detail workspace (`Reply` vs `Internal Note`, `/` canned responses, `@mention` teammates, drag-drop attachments, SLA countdown, Assignment, Escalation, Merge, Links, Related Tickets, Temporary Access, Activity Timeline), Support Reports (`/support-tickets/reports`), Support Settings (`/support-tickets/settings`), Header Notification Bell & Agent Presence control, and Reports Landing `support` card.

## 2. Database & Migration
- **Migrations**: `20261213195250_AddSupportTicketsAndNotificationsPhase9` and `20261214032027_AddAgentPreferredPresenceStatus` (adds `PreferredPresenceStatus` on `SupportAgentProfiles`, verified 0 pending EF Core model changes via `dotnet ef migrations has-pending-model-changes`).
- **New Tables**: `SupportCategories`, `SupportTeams`, `SupportTeamMembers`, `SupportTeamCategories`, `SupportAgentProfiles`, `SupportAgentCategories`, `SupportAgentPreferences`, `SupportTickets`, `SupportTicketMessages`, `SupportTicketAttachments`, `SupportTicketReadStates`, `SupportTicketLinks`, `SupportRelatedTickets`, `SupportCannedResponses`, `SupportSavedViews`, `SupportTicketCsats`, `SupportTemporaryAccessRequests`, `SupportSettings`, `PlatformNotifications`, `NotificationPreferences`, `NotificationDeliveryLogs`.
- **Seeded Data**:
  - 24 `Platform.Support.*` permissions and 3 seeded roles (`Support Agent`, `Support Supervisor`, `Support Manager`).
  - 10 localized Support Categories, 5 Support Teams, and default `SupportSettings` (`Africa/Cairo` 09:00–18:00 Sun–Thu).

## 3. API & Real-Time Endpoints
- **Platform Admin Support (`/api/platform/support/*`)**: Tickets list/detail, create-on-behalf, messages + attachments, authenticated attachment download, claim/assign/unassign/status/priority/category/escalate/merge/archive/delete, links & related tickets, temporary access request/revoke, categories, teams, agents & presence (`GET/PUT /api/platform/support/presence/me` & `/presence`), canned responses, saved views, settings, and reports.
- **Customer & Business Support (`/api/support/*`)**: Categories, create ticket, list own/tenant tickets, ticket detail (excluding internal notes), messages + attachments, mark read, CSAT submission, and tenant-owner temporary access approval/denial.
- **Notifications (`/api/notifications/*`)**: List notifications, mark read, mark all read, and preferences.
- **SignalR (`/hubs/support`)**: Authenticated real-time events (`TicketCreated`, `TicketUpdated`, `MessageAdded`, `TicketReadUpdated`, `AgentPresenceUpdated`, `NotificationReceived`, `TypingUpdated`) with strict room isolation (`TicketPublic` vs `TicketStaff`).

## 4. Security & Privacy
- Internal notes are never serialized to customer/business endpoints or broadcast to `TicketPublic` SignalR groups.
- Public ticket descriptions and messages pass through sensitive-data redaction.
- Attachment uploads validate extensions, MIME types, sizes, and store files outside `wwwroot` under `App_Data/SupportAttachments/` with authenticated streaming downloads.
- Optimistic concurrency (`ConcurrencyStamp`) guards status transitions, claims, assignments, escalations, merges, and settings updates.

## 5. Requirements Traceability Matrix (42 Sections)

| # | Requirement Area | Status | Key Backend / Frontend Files | Verification Evidence |
|---|---|---|---|---|
| 1–3 | Objective, Architecture & Scope Boundaries | Complete | `Taboor_Domain/Entities/Support/*`, `Taboor_Application/Features/Support/*`, `apps/dashboard/src/feature/support/*` | Builds cleanly; `apps/ios` and `apps/android` untouched. |
| 4 | Multi-Source Ticket Model (`Customer`, `Business`, `PlatformAdmin`) | Complete | `SupportTicket.cs`, `CreateAndMessageCommands.cs`, `SupportController.cs`, `PlatformSupportController.cs` | Covered in `SupportComprehensiveCoverageTests` + live ticket `TBR-2026-000001`. |
| 5 | Ticket Numbering (`TBR-YYYY-NNNNNN`) | Complete | `SupportTicketNumberGenerator`, `SupportDbConfiguration` | Verified in DB & live browser (`TBR-2026-000001`). |
| 6 | Ticket Lifecycle & Auto-Closure | Complete | `SupportTicket.TransitionStatus`, `SupportSweepBackgroundService.cs` | Unit/integration tests + `Branch_80_Final_11`. |
| 7 | Hybrid Assignment & Agent Capacity | Complete | `SupportAssignmentService.cs`, `TicketOperationsCommands.cs` | Concurrent claim & capacity tests in `SqlServerSupportIntegrationTests`. |
| 8 | Support Teams & Routing | Complete | `SupportTeam.cs`, `SupportAdminCommands.cs`, `settings.tsx` | CRUD + routing tested in backend & live Settings UI. |
| 9 | Support Categories (Localized EN/AR) | Complete | `SupportCategory.cs`, `CreateTicketOnBehalfDialog.tsx`, `settings.tsx` | Localized names verified in EN & AR. |
| 10 | Real-Time SignalR Hub & Transport | Complete | `SupportHub.cs`, `use-support-signalr.ts` | Hub auth, room isolation & reconnection verified in tests + live browser. |
| 11 | Immediate Authorization & Session Revocation | Complete | `PlatformSupportController.cs`, `SupportHub.cs`, `SupportAuthorizationHelper.cs` | 401/403 staff guards verified in `SupportComprehensiveCoverageTests`. |
| 12 | Reconnection & Missed-Message Sync | Complete | `SupportQueries.cs` (`sinceMessageId`/cursor), `use-support-signalr.ts` | Reconnect sync tested in backend & Vitest. |
| 13 | Message Idempotency (`ClientMessageId`) | Complete | `SupportTicketMessage.cs`, `CreateAndMessageCommands.cs` | Duplicate-retry idempotency tested in `SqlServerSupportIntegrationTests`. |
| 14 | Typing Indicators & Read Receipts | Complete | `SupportHub.cs`, `SupportTicketReadState.cs`, `SupportTicketDetailPanel.tsx` | Typing & read-state API/hub tests passing. |
| 15 | Public Replies vs Internal Note Isolation | Complete | `SupportTicketMessage.IsInternalNote`, `SupportController.cs`, `SupportHub.cs` | Verified `TicketPublic` exclusion & live UI amber Internal Note badge. |
| 16 | `@Mentions` & Notifications | Complete | `PlatformNotification.cs`, `NotificationBellPopover.tsx` | Mention parsing & notification bell verified in Vitest + live browser. |
| 17 | Secure Attachments (Private Storage) | Complete | `SupportAttachmentStorage.cs`, `SupportTicketAttachment.cs` | Extension/MIME/size checks & authenticated download tested. |
| 18 | Multi-Tab Agent Presence | Complete | `SupportAgentProfile.cs`, `SupportHub.cs`, `SupportQueries.cs` (`GetMySupportPresenceQuery`), `SupportPresenceControl.tsx` | Authoritative `PreferredPresenceStatus` persistence across refresh, reconnect, 60s grace `Offline`, auto-away (`Available` only), multi-tab SignalR sync, and auto-assignment eligibility verified in live browser & tests. |
| 19 | Working-Hours SLA Calculation | Complete | `SupportSlaCalculator.cs`, `SupportSettings.cs` | Holiday, overnight shift, timezone & default fallback tests passing. |
| 20 | Automatic Escalation & Breaches | Complete | `SupportSweepBackgroundService.cs`, `TicketOperationsCommands.cs` | Sweep & escalation logic tested in `SupportComprehensiveCoverageTests`. |
| 21 | Temporary Support Access Consent & Revocation | Complete | `SupportTemporaryAccessRequest.cs`, `SupportAdminCommands.cs`, `SupportController.cs` | Request/Approve/Deny/Revoke state guards tested. |
| 22 | Customer Satisfaction (CSAT) | Complete | `SupportTicketCsat.cs`, `SupportController.cs`, `reports.tsx` | Submission & report aggregation tested. |
| 23 | Canned Responses (`/` Trigger) | Complete | `SupportCannedResponse.cs`, `SupportTicketDetailPanel.tsx`, `settings.tsx` | `/` trigger & CRUD verified in Vitest + live browser. |
| 24 | Ticket Merging & Related Tickets | Complete | `SupportRelatedTicket.cs`, `TicketOperationsCommands.cs`, `TicketOperationDialogs.tsx` | Merge & relation tests passing. |
| 25 | Linked Entities (Tenant / User / Subscription / Plan) | Complete | `SupportTicketLink.cs`, `SupportTicketDetailPanel.tsx` | Link creation/display tested in backend & Vitest. |
| 26 | Saved Views | Complete | `SupportSavedView.cs`, `support-tickets/index.tsx` | Save/apply/delete views tested in backend & Vitest. |
| 27 | Sensitive-Content Redaction | Complete | `SupportRedactionHelper`, `TicketOperationsCommands.cs` | Redaction of secrets/tokens tested in backend. |
| 28 | Retention & Archiving | Complete | `SupportTicket.Archive`, `SupportSweepBackgroundService.cs` | Archive & retention sweeps covered in backend tests. |
| 29 | Abuse Prevention & Rate/Open Limits | Complete | `CreateAndMessageCommands.cs`, `CreateTicketOnBehalfDialog.tsx` | Open-ticket limit + admin `overrideAbuseLimits` tested. |
| 30 | Centralized Notifications & Delivery Logs | Complete | `NotificationsController.cs`, `NotificationDeliveryLog.cs`, `notifications-api.ts` | Bell popover, mark-read & preferences tested in Vitest + live UI. |
| 31 | Permissions (24 `Platform.Support.*`) | Complete | `Permissions.cs`, `SupportTicketDetailPanel.tsx`, `sidebarConfig.ts` | Permission gates verified across API & UI. |
| 32 | History & Audit Logs Integration | Complete | `HistoryKeys.cs`, `IAuditLogService` integration across support handlers | 21 `support.*` event keys persisted atomically. |
| 33 | Support Reports & Analytics | Complete | `SupportReportsQuery.cs`, `reports.tsx`, `/platform-reports` | Fixed DTO contract (`csatAverage`, `teams`, `agents`); live EN/AR verified. |
| 34 | Direct-Download Exports (`support`, `reports.support`) | Complete | `SupportExportProviders.cs`, `ExportDialog` | CSV, Excel, PDF & Word downloads verified in live browser. |
| 35 | Bilingual Localization (EN LTR / AR RTL) | Complete | `locales/en/support.json`, `locales/ar/support.json`, `SupportResources*.resx` | Verified in Vitest and live browser (1280×800 & 390×844). |
| 36 | Inbox, Table & Detail UI | Complete | `SupportInboxView.tsx`, `SupportTableView.tsx`, `SupportTicketDetailPanel.tsx` | Verified in live browser (`TBR-2026-000001`). |
| 37 | Support Settings UI (13 Sections, Concept 3) | Complete | `settings.tsx`, `src/components/settings/*` | All 4 groups / 13 sections + unsaved-changes guard + concurrency conflict verified in Vitest & live browser. |
| 38–39 | Backend Unit/Integration & SQL Server Concurrency Tests | Complete | `SupportComprehensiveCoverageTests.cs`, `SqlServerSupportIntegrationTests.cs` | 215/215 tests passed; 93.80% lines (`5644/6017`) / 80.28% branches (`1624/2023`). |
| 40–41 | Frontend Tests, Build, Lint & Security Scans | Complete | `support-tickets.test.tsx`, `Directory.Packages.props` | 129/129 frontend tests (18 files); 85.54% lines / 75.20% branches; 0 vulnerabilities. |
| 42 | Documentation & Deferred Client Scope | Complete | `docs/PHASE9_SUPPORT_TICKETS.md` | iOS, Android, Business Support UI, AI bots & KB explicitly deferred. |

## 6. Hosting & Security Limitations
- **IIS / MonsterASP / RunASP Hosting**: Production deploys to IIS via WebDeploy. SignalR prefers WebSockets and automatically falls back to Server-Sent Events / Long Polling if WebSockets are throttled or unavailable.
- **Background Sweeps & App Pool Recycling**: `SupportSweepBackgroundService` uses SQL Server `sp_getapplock` coordination for SLA breach checks and auto-closure; idle IIS app pool recycling can delay sweeps until the next request wakes the worker.
- **Attachment Storage**: Files are stored on local disk outside `wwwroot` under `App_Data/SupportAttachments/` with strict extension, MIME, and byte-size validation; no external ClamAV/antivirus daemon is assumed on shared IIS hosting.

## 7. Final Quality Gates
- **Backend Tests (`dotnet test apps/api/Taboor.slnx --no-build`)**: **215 / 215 passed** (`0` failed, `0` skipped).
- **Phase 9 Backend Scoped Coverage (`Taboor_*` Support/Notification non-migration classes)**: **93.80% lines** (`5644/6017`), **80.28% branches** (`1624/2023`).
- **Frontend Tests (`npx vitest run --maxWorkers=2`)**: **129 / 129 passed** (`18` test files).
- **Phase 9 Frontend Scoped Coverage (`support-tickets.test.tsx`)**: **85.54% lines**, **75.20% branches**.
- **TypeScript / ESLint / Vite Build**: `0` errors.
- **Dependency Security**: `0` NuGet vulnerabilities, `0` npm production vulnerabilities.
- **EF Core Model Check**: `No changes have been made to the model since the last migration.`

## 8. Dedicated Customer Support Navigation, Redesigned Support Analytics & UI Refinements
- **Dedicated `Customer Support` Sidebar Group (`الدعم الفني`)**:
  - Added collapsible `customerSupport` group in `sidebarConfig.ts` & `AppSidebar.tsx` containing `Support Tickets` (`/support-tickets`, `ViewAll`/`ViewAssigned`/`ViewUnassigned`), `Support Analytics` (`/support-tickets/reports`, `ViewReports`), and `Support Settings` (`/support-tickets/settings`, `ManageSettings`).
  - Hidden automatically when the user has none of the Support permissions; active-route matching highlights only the exact active child route without falsely highlighting `/support-tickets` on sub-routes.
  - Removed redundant cross-page navigation buttons from Support Tickets, Support Analytics, and Support Settings headers.
- **Redesigned Support Analytics (`/support-tickets/reports`)**:
  - **6 KPI Cards** (`SupportAnalyticsKpiRow.tsx`): Total Tickets (with previous-period comparison), Open Tickets (clearly marked as current active snapshot), Resolution Rate, SLA Compliance (computed strictly from completed or breached obligations — never counting pending obligations as compliant), Avg First Response (human-readable duration), and Customer Satisfaction (1–5 stars + rating count / localized no-ratings state).
  - **6 Interactive Charts** (`SupportAnalyticsCharts.tsx`): Ticket Volume Over Time (Area Chart: Created vs Resolved), Ticket Status Distribution (Donut), Ticket Priority Distribution (Horizontal Bars), Ticket Category Distribution (Horizontal Bars), SLA Compliance Over Time (Line Chart: First Response SLA & Resolution SLA without fabricated targets), and Ticket Source Distribution (Donut), all supporting clickable drill-down into filtered Table View.
  - **Performance & Heatmap** (`SupportAnalyticsPerformance.tsx`): Support Agent Performance table (searchable, paginated, with Team, Assigned, Active, Resolved, Avg First Response, SLA Compliance, CSAT), Peak Support Hours 7×24 Heatmap (`Africa/Cairo`), Support Team Performance cards + Unassigned count, and Secondary Quality Metrics (Avg Resolution, First Response/Resolution Breaches, Reopen Rate, CSAT 1–5 Breakdown).
  - **Unified Period Filtering & Direct Exports**: Reuses `ReportPeriodToolbar` (all 9 presets including `ThisMonth` and `LastMonth`, Custom range, and Compare toggle) and `SupportReportsExportProvider` (`reports.support` across Excel, PDF, Word, and CSV).
- **Support UI Refinements**:
  - Conversation colors (`#FCFBFA` paper background, borderless `#F3F4F6` customer bubbles, borderless `#E0F0EC` staff replies, `#FFF4DB` internal notes with subtle amber border, `#173B40` text, `#64748B` timestamps).
  - Centralized Activity Timeline localization (`timeline-localization.ts`) resolving all `Support.*` and `support.*` event keys with a safe localized fallback.
  - Shared `SummaryCards` (`@container/summary`), `@container/toolbar` filters, and `localStorage`-persisted `viewMode` (`taboor.support.viewMode`) in Table View.

## 9. Enterprise Support Settings Workspace (`/support-tickets/settings`) & Phase 10 Reuse Conventions (Design Concept 3)
- **Reusable Settings Primitives (`apps/dashboard/src/components/settings/`)**:
  - `SettingsWorkspace` (three-column responsive shell: `264px` vertical navigation, fluid center workspace, `304px` contextual summary panel on `xl+` — omitted on full-width entity-management sections), `SettingsNavigation`, `SettingsMobileNavigation` (RTL/LTR-aware `<Sheet>` drawer), `SettingsPageHeader` (24px bold title, icon badge, description), `SettingsGroup` (paper-white divided container), `SettingsRow` (horizontal setting row on `md+`, stacked on mobile), `SettingsUnitInput` (compact numeric input with explicit unit label), `SettingsContextPanel` (persisted policy summary, draft indicator, operational notes), `SettingsSection`, `SettingsField`, `SettingsSaveBar` (contextual unsaved-changes save bar), and `SettingsUnsavedChangesGuard` (`useBlocker` + `beforeunload` + section-switch confirmation).
  - URL `?section=<id>` persistence across browser refreshes (`validateSearch`), permission-aware section filtering, independent section dirty tracking, and `ExpectedConcurrencyStamp` conflict protection (`409 Conflict` detection & reload).
- **4 Groups / 13 Sections**:
  - **Configuration**: `general` (auto-close/archive/retention), `sla` (per-priority First Response & Resolution targets + warning threshold), `working-hours` (timezone, 7-day schedule, holidays).
  - **Support Management**: `teams` (table with `ActiveTicketCount`, View Details, Create/Edit members/categories/custom hours/escalation target), `agents` (table with presence, workload, specialties, Add/Edit via `users-lookup`), `categories` (localized table, display order, source toggles, activate/deactivate, delete).
  - **Automation & Communication**: `assignment` (auto-assignment & auto-escalation), `canned-responses` (scope/category/status filters, variable insertion & preview, delete), `notifications` (in-app, email, suppress-when-viewing).
  - **Security & Policies**: `attachments` (media limits + max per message), `temp-access` (max duration), `feedback` (CSAT enable + window), `abuse` (daily/active/rate/length limits).
