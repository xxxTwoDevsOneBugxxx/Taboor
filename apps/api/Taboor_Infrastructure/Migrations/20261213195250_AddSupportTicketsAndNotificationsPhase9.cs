using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Taboor_Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddSupportTicketsAndNotificationsPhase9 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "NotificationDeliveryLogs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    NotificationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Channel = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    AttemptCount = table.Column<int>(type: "int", nullable: false),
                    LastError = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    NextAttemptAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DeliveredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NotificationDeliveryLogs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "NotificationPreferences",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    EventType = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    InAppEnabled = table.Column<bool>(type: "bit", nullable: false),
                    EmailEnabled = table.Column<bool>(type: "bit", nullable: false),
                    PushEnabled = table.Column<bool>(type: "bit", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NotificationPreferences", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PlatformNotifications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecipientUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    EventType = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    TitleEn = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    TitleAr = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    BodyEn = table.Column<string>(type: "nvarchar(600)", maxLength: 600, nullable: false),
                    BodyAr = table.Column<string>(type: "nvarchar(600)", maxLength: 600, nullable: false),
                    DeepLink = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    ModuleKey = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    EntityType = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    EntityId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    IsRead = table.Column<bool>(type: "bit", nullable: false),
                    ReadAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DeduplicationKey = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: true),
                    MetadataJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformNotifications", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SupportAgentPreferences",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    PreferredView = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    DetailsPanelCollapsed = table.Column<bool>(type: "bit", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupportAgentPreferences", x => x.UserId);
                });

            migrationBuilder.CreateTable(
                name: "SupportAgentProfiles",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    IsEligible = table.Column<bool>(type: "bit", nullable: false),
                    MaxActiveTickets = table.Column<int>(type: "int", nullable: false),
                    PresenceStatus = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    WasAutoAway = table.Column<bool>(type: "bit", nullable: false),
                    LastActivityAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastDisconnectedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    WorkingHoursJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupportAgentProfiles", x => x.UserId);
                });

            migrationBuilder.CreateTable(
                name: "SupportCannedResponses",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OwnerUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    CategoryId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TitleEn = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    TitleAr = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    BodyEn = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    BodyAr = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupportCannedResponses", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SupportCategories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    NameEn = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    NameAr = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    DescriptionEn = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true),
                    DescriptionAr = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true),
                    DisplayOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    AllowMobileApp = table.Column<bool>(type: "bit", nullable: false),
                    AllowBusinessDashboard = table.Column<bool>(type: "bit", nullable: false),
                    AllowPlatformAdmin = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupportCategories", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SupportRelatedTickets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TicketId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RelatedTicketId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RelationType = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    CreatedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupportRelatedTickets", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SupportSavedViews",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OwnerUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    FiltersJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PreferredView = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    IsDefault = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupportSavedViews", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SupportSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false),
                    AutoCloseResolvedHours = table.Column<int>(type: "int", nullable: false),
                    ArchiveAfterClosedDays = table.Column<int>(type: "int", nullable: false),
                    AttachmentRetentionDays = table.Column<int>(type: "int", nullable: false),
                    AutoAssignmentEnabled = table.Column<bool>(type: "bit", nullable: false),
                    TimezoneId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    WorkingHoursJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    HolidaysJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    SlaTargetsJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    SlaWarningThresholdPercent = table.Column<int>(type: "int", nullable: false),
                    AutoEscalationEnabled = table.Column<bool>(type: "bit", nullable: false),
                    MaxImageMb = table.Column<int>(type: "int", nullable: false),
                    MaxDocumentMb = table.Column<int>(type: "int", nullable: false),
                    MaxVideoMb = table.Column<int>(type: "int", nullable: false),
                    MaxAudioMb = table.Column<int>(type: "int", nullable: false),
                    MaxAttachmentsPerMessage = table.Column<int>(type: "int", nullable: false),
                    MaxNewTicketsPerDay = table.Column<int>(type: "int", nullable: false),
                    MaxSimultaneousActiveTickets = table.Column<int>(type: "int", nullable: false),
                    MaxMessagesPerMinute = table.Column<int>(type: "int", nullable: false),
                    MaxMessageLength = table.Column<int>(type: "int", nullable: false),
                    MaxSubjectLength = table.Column<int>(type: "int", nullable: false),
                    CsatEnabled = table.Column<bool>(type: "bit", nullable: false),
                    CsatWindowDays = table.Column<int>(type: "int", nullable: false),
                    MaxTempAccessHours = table.Column<int>(type: "int", nullable: false),
                    InAppNotificationsEnabled = table.Column<bool>(type: "bit", nullable: false),
                    EmailNotificationsEnabled = table.Column<bool>(type: "bit", nullable: false),
                    SuppressEmailWhenViewing = table.Column<bool>(type: "bit", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupportSettings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SupportTeams",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    NameEn = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    NameAr = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    DescriptionEn = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true),
                    DescriptionAr = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    WorkingHoursJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    EscalationTargetTeamId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupportTeams", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SupportTemporaryAccessRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TicketId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestingAgentId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestedScopes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    DurationMinutes = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    RequestedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ReviewedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    ReviewedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReviewNote = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RevokedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    RevokedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupportTemporaryAccessRequests", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SupportTicketCsats",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TicketId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OwnerUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    Rating = table.Column<int>(type: "int", nullable: false),
                    Comment = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    SubmittedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupportTicketCsats", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SupportTicketLinks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TicketId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EntityType = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    EntityId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    DisplayLabel = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                    CreatedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupportTicketLinks", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SupportTicketMessages",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TicketId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SenderUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    MessageType = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    Body = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ReplyToMessageId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IdempotencyKey = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    MentionedUserIdsJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    IsRedacted = table.Column<bool>(type: "bit", nullable: false),
                    RedactedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RedactedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    RedactionReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupportTicketMessages", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SupportTicketReadStates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TicketId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    LastReadMessageId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    LastReadAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupportTicketReadStates", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SupportAgentCategories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AgentUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    CategoryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupportAgentCategories", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SupportAgentCategories_SupportAgentProfiles_AgentUserId",
                        column: x => x.AgentUserId,
                        principalTable: "SupportAgentProfiles",
                        principalColumn: "UserId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SupportTickets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TicketNumber = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Subject = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    OwnerUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    CreatedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    Source = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    CategoryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Priority = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    AssignedAgentId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    AssignedTeamId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    BranchId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    MergedIntoTicketId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IsArchived = table.Column<bool>(type: "bit", nullable: false),
                    ArchivedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LastActivityAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FirstResponseAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ResolvedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ClosedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AutoCloseAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReopenedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReopenCount = table.Column<int>(type: "int", nullable: false),
                    LastReopenReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    LastPublicCustomerMessageAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastPublicAgentMessageAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    FirstResponseDueAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ResolutionDueAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ResolutionPausedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ResolutionPausedDurationSeconds = table.Column<long>(type: "bigint", nullable: false),
                    FirstResponseBreached = table.Column<bool>(type: "bit", nullable: false),
                    ResolutionBreached = table.Column<bool>(type: "bit", nullable: false),
                    SlaWarningSentAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AutoEscalatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupportTickets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SupportTickets_SupportCategories_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "SupportCategories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SupportTeamCategories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TeamId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CategoryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupportTeamCategories", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SupportTeamCategories_SupportTeams_TeamId",
                        column: x => x.TeamId,
                        principalTable: "SupportTeams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SupportTeamMembers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TeamId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AgentUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    IsTeamLead = table.Column<bool>(type: "bit", nullable: false),
                    JoinedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupportTeamMembers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SupportTeamMembers_SupportTeams_TeamId",
                        column: x => x.TeamId,
                        principalTable: "SupportTeams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SupportTicketAttachments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TicketId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MessageId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UploadedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    OriginalFileName = table.Column<string>(type: "nvarchar(260)", maxLength: 260, nullable: false),
                    StorageKey = table.Column<string>(type: "nvarchar(260)", maxLength: 260, nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    AttachmentType = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    ScanStatus = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    IsInternalOnly = table.Column<bool>(type: "bit", nullable: false),
                    IsRedacted = table.Column<bool>(type: "bit", nullable: false),
                    IsExpired = table.Column<bool>(type: "bit", nullable: false),
                    ExpiredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupportTicketAttachments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SupportTicketAttachments_SupportTicketMessages_MessageId",
                        column: x => x.MessageId,
                        principalTable: "SupportTicketMessages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_NotificationDeliveryLogs_NotificationId",
                table: "NotificationDeliveryLogs",
                column: "NotificationId");

            migrationBuilder.CreateIndex(
                name: "IX_NotificationDeliveryLogs_Status_NextAttemptAtUtc",
                table: "NotificationDeliveryLogs",
                columns: new[] { "Status", "NextAttemptAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_NotificationPreferences_UserId_EventType",
                table: "NotificationPreferences",
                columns: new[] { "UserId", "EventType" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PlatformNotifications_RecipientUserId_DeduplicationKey",
                table: "PlatformNotifications",
                columns: new[] { "RecipientUserId", "DeduplicationKey" },
                unique: true,
                filter: "[DeduplicationKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformNotifications_RecipientUserId_IsRead_CreatedAtUtc",
                table: "PlatformNotifications",
                columns: new[] { "RecipientUserId", "IsRead", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_SupportAgentCategories_AgentUserId_CategoryId",
                table: "SupportAgentCategories",
                columns: new[] { "AgentUserId", "CategoryId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SupportAgentProfiles_IsEligible_PresenceStatus",
                table: "SupportAgentProfiles",
                columns: new[] { "IsEligible", "PresenceStatus" });

            migrationBuilder.CreateIndex(
                name: "IX_SupportCannedResponses_OwnerUserId_IsActive",
                table: "SupportCannedResponses",
                columns: new[] { "OwnerUserId", "IsActive" });

            migrationBuilder.CreateIndex(
                name: "IX_SupportCategories_Code",
                table: "SupportCategories",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SupportCategories_IsActive_DisplayOrder",
                table: "SupportCategories",
                columns: new[] { "IsActive", "DisplayOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_SupportRelatedTickets_TicketId_RelatedTicketId",
                table: "SupportRelatedTickets",
                columns: new[] { "TicketId", "RelatedTicketId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SupportSavedViews_OwnerUserId",
                table: "SupportSavedViews",
                column: "OwnerUserId");

            migrationBuilder.CreateIndex(
                name: "IX_SupportTeamCategories_TeamId_CategoryId",
                table: "SupportTeamCategories",
                columns: new[] { "TeamId", "CategoryId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SupportTeamMembers_AgentUserId",
                table: "SupportTeamMembers",
                column: "AgentUserId");

            migrationBuilder.CreateIndex(
                name: "IX_SupportTeamMembers_TeamId_AgentUserId",
                table: "SupportTeamMembers",
                columns: new[] { "TeamId", "AgentUserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SupportTeams_Code",
                table: "SupportTeams",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SupportTemporaryAccessRequests_RequestingAgentId_TenantId_Status_ExpiresAtUtc",
                table: "SupportTemporaryAccessRequests",
                columns: new[] { "RequestingAgentId", "TenantId", "Status", "ExpiresAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_SupportTemporaryAccessRequests_TenantId_Status_ExpiresAtUtc",
                table: "SupportTemporaryAccessRequests",
                columns: new[] { "TenantId", "Status", "ExpiresAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_SupportTemporaryAccessRequests_TicketId_Status",
                table: "SupportTemporaryAccessRequests",
                columns: new[] { "TicketId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_SupportTicketAttachments_IsExpired_ExpiresAtUtc",
                table: "SupportTicketAttachments",
                columns: new[] { "IsExpired", "ExpiresAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_SupportTicketAttachments_MessageId",
                table: "SupportTicketAttachments",
                column: "MessageId");

            migrationBuilder.CreateIndex(
                name: "IX_SupportTicketAttachments_TicketId",
                table: "SupportTicketAttachments",
                column: "TicketId");

            migrationBuilder.CreateIndex(
                name: "IX_SupportTicketCsats_SubmittedAtUtc",
                table: "SupportTicketCsats",
                column: "SubmittedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_SupportTicketCsats_TicketId",
                table: "SupportTicketCsats",
                column: "TicketId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SupportTicketLinks_TicketId_EntityType_EntityId",
                table: "SupportTicketLinks",
                columns: new[] { "TicketId", "EntityType", "EntityId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SupportTicketMessages_TicketId_CreatedAtUtc",
                table: "SupportTicketMessages",
                columns: new[] { "TicketId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_SupportTicketMessages_TicketId_MessageType_CreatedAtUtc",
                table: "SupportTicketMessages",
                columns: new[] { "TicketId", "MessageType", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_SupportTicketMessages_TicketId_SenderUserId_IdempotencyKey",
                table: "SupportTicketMessages",
                columns: new[] { "TicketId", "SenderUserId", "IdempotencyKey" },
                unique: true,
                filter: "[IdempotencyKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_SupportTicketReadStates_TicketId_UserId",
                table: "SupportTicketReadStates",
                columns: new[] { "TicketId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SupportTicketReadStates_UserId",
                table: "SupportTicketReadStates",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_SupportTickets_AssignedAgentId_Status_LastActivityAtUtc",
                table: "SupportTickets",
                columns: new[] { "AssignedAgentId", "Status", "LastActivityAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_SupportTickets_AssignedTeamId_Status_LastActivityAtUtc",
                table: "SupportTickets",
                columns: new[] { "AssignedTeamId", "Status", "LastActivityAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_SupportTickets_CategoryId",
                table: "SupportTickets",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_SupportTickets_IsArchived_Status_Priority_LastActivityAtUtc",
                table: "SupportTickets",
                columns: new[] { "IsArchived", "Status", "Priority", "LastActivityAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_SupportTickets_OwnerUserId_Status_LastActivityAtUtc",
                table: "SupportTickets",
                columns: new[] { "OwnerUserId", "Status", "LastActivityAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_SupportTickets_Status_AutoCloseAtUtc",
                table: "SupportTickets",
                columns: new[] { "Status", "AutoCloseAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_SupportTickets_Status_ClosedAtUtc_IsArchived",
                table: "SupportTickets",
                columns: new[] { "Status", "ClosedAtUtc", "IsArchived" });

            migrationBuilder.CreateIndex(
                name: "IX_SupportTickets_Status_FirstResponseBreached_FirstResponseDueAtUtc",
                table: "SupportTickets",
                columns: new[] { "Status", "FirstResponseBreached", "FirstResponseDueAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_SupportTickets_Status_ResolutionBreached_ResolutionDueAtUtc",
                table: "SupportTickets",
                columns: new[] { "Status", "ResolutionBreached", "ResolutionDueAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_SupportTickets_TenantId_Status_LastActivityAtUtc",
                table: "SupportTickets",
                columns: new[] { "TenantId", "Status", "LastActivityAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_SupportTickets_TicketNumber",
                table: "SupportTickets",
                column: "TicketNumber",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "NotificationDeliveryLogs");

            migrationBuilder.DropTable(
                name: "NotificationPreferences");

            migrationBuilder.DropTable(
                name: "PlatformNotifications");

            migrationBuilder.DropTable(
                name: "SupportAgentCategories");

            migrationBuilder.DropTable(
                name: "SupportAgentPreferences");

            migrationBuilder.DropTable(
                name: "SupportCannedResponses");

            migrationBuilder.DropTable(
                name: "SupportRelatedTickets");

            migrationBuilder.DropTable(
                name: "SupportSavedViews");

            migrationBuilder.DropTable(
                name: "SupportSettings");

            migrationBuilder.DropTable(
                name: "SupportTeamCategories");

            migrationBuilder.DropTable(
                name: "SupportTeamMembers");

            migrationBuilder.DropTable(
                name: "SupportTemporaryAccessRequests");

            migrationBuilder.DropTable(
                name: "SupportTicketAttachments");

            migrationBuilder.DropTable(
                name: "SupportTicketCsats");

            migrationBuilder.DropTable(
                name: "SupportTicketLinks");

            migrationBuilder.DropTable(
                name: "SupportTicketReadStates");

            migrationBuilder.DropTable(
                name: "SupportTickets");

            migrationBuilder.DropTable(
                name: "SupportAgentProfiles");

            migrationBuilder.DropTable(
                name: "SupportTeams");

            migrationBuilder.DropTable(
                name: "SupportTicketMessages");

            migrationBuilder.DropTable(
                name: "SupportCategories");
        }
    }
}
