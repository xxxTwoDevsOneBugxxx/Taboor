using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Taboor_Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddBillingArchitectureFoundationPhase11 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_TenantSubscriptions_Id_TenantId",
                table: "TenantSubscriptions",
                columns: new[] { "Id", "TenantId" });

            migrationBuilder.CreateTable(
                name: "BillingInvoices",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantSubscriptionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    InvoiceNumber = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Environment = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    WorkflowType = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false, defaultValue: "EGP"),
                    Subtotal = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    DiscountTotal = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    TaxTotal = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Total = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    AmountPaid = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    OutstandingBalance = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    IsTaxInclusive = table.Column<bool>(type: "bit", nullable: false),
                    TaxRateSnapshot = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    TenantNameSnapshot = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    PlanNameSnapshot = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    BillingPeriodStartUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    BillingPeriodEndUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IssuedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DueAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    PaidAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    VoidedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    VoidReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CreatedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BillingInvoices", x => x.Id);
                    table.UniqueConstraint("AK_BillingInvoices_Id_Tenant_Currency", x => new { x.Id, x.TenantId, x.Currency });
                    table.UniqueConstraint("AK_BillingInvoices_Id_Tenant_Env_Currency", x => new { x.Id, x.TenantId, x.Environment, x.Currency });
                    table.CheckConstraint("CK_BillingInvoices_MonetaryNonNegative", "[Subtotal] >= 0 AND [DiscountTotal] >= 0 AND [TaxTotal] >= 0 AND [Total] >= 0 AND [AmountPaid] >= 0 AND [OutstandingBalance] >= 0 AND [AmountPaid] <= [Total]");
                    table.ForeignKey(
                        name: "FK_BillingInvoices_TenantSubscriptions_TenantSubscriptionId_TenantId",
                        columns: x => new { x.TenantSubscriptionId, x.TenantId },
                        principalTable: "TenantSubscriptions",
                        principalColumns: new[] { "Id", "TenantId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BillingInvoices_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PaymentGateways",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Key = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    DisplayNameEn = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    DisplayNameAr = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Environment = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    IsEnabled = table.Column<bool>(type: "bit", nullable: false),
                    IsDefault = table.Column<bool>(type: "bit", nullable: false),
                    SupportsCheckout = table.Column<bool>(type: "bit", nullable: false),
                    SupportsPaymentLinks = table.Column<bool>(type: "bit", nullable: false),
                    SupportsWebhooks = table.Column<bool>(type: "bit", nullable: false),
                    SupportsTokenization = table.Column<bool>(type: "bit", nullable: false),
                    SupportsSavedCardCharge = table.Column<bool>(type: "bit", nullable: false),
                    SupportsRefunds = table.Column<bool>(type: "bit", nullable: false),
                    SupportsReconciliation = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentGateways", x => x.Id);
                    table.UniqueConstraint("AK_PaymentGateways_Id_Key_Env", x => new { x.Id, x.Key, x.Environment });
                    table.CheckConstraint("CK_PaymentGateways_DefaultMustBeEnabled", "[IsDefault] = 0 OR [IsEnabled] = 1");
                });

            migrationBuilder.CreateTable(
                name: "TenantAccountCreditBalances",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false, defaultValue: "EGP"),
                    Environment = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Balance = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TenantAccountCreditBalances", x => x.Id);
                    table.UniqueConstraint("AK_TenantAccountCreditBalances_Id_Tenant_Curr_Env", x => new { x.Id, x.TenantId, x.Currency, x.Environment });
                    table.CheckConstraint("CK_TenantAccountCreditBalances_NonNegativeBalance", "[Balance] >= 0");
                    table.ForeignKey(
                        name: "FK_TenantAccountCreditBalances_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "BillingInvoiceLineItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InvoiceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DescriptionEn = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    DescriptionAr = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    UnitPrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    DiscountAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    TaxAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    LineTotal = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false, defaultValue: "EGP"),
                    PlanId = table.Column<int>(type: "int", nullable: true),
                    PlanPriceId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BillingInvoiceLineItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BillingInvoiceLineItems_BillingInvoices_InvoiceId_TenantId_Currency",
                        columns: x => new { x.InvoiceId, x.TenantId, x.Currency },
                        principalTable: "BillingInvoices",
                        principalColumns: new[] { "Id", "TenantId", "Currency" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "BillingPayments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InvoiceId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TenantSubscriptionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PaymentGatewayId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    GatewayKey = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Environment = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    WorkflowType = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    ManualPaymentMethod = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false, defaultValue: "EGP"),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    RefundedAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    InternalReference = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ExternalPaymentId = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                    ExternalOrderId = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                    IdempotencyKey = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    PaidAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RecordedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    ProofStoragePath = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BillingPayments", x => x.Id);
                    table.UniqueConstraint("AK_BillingPayments_Id_Tenant_Currency", x => new { x.Id, x.TenantId, x.Currency });
                    table.UniqueConstraint("AK_BillingPayments_Id_Tenant_Env_Currency", x => new { x.Id, x.TenantId, x.Environment, x.Currency });
                    table.UniqueConstraint("AK_BillingPayments_Id_Tenant_Gw_Env_Currency", x => new { x.Id, x.TenantId, x.GatewayKey, x.Environment, x.Currency });
                    table.CheckConstraint("CK_BillingPayments_Amounts", "[Amount] > 0 AND [RefundedAmount] >= 0 AND [RefundedAmount] <= [Amount]");
                    table.ForeignKey(
                        name: "FK_BillingPayments_BillingInvoices_InvoiceId_TenantId_Environment_Currency",
                        columns: x => new { x.InvoiceId, x.TenantId, x.Environment, x.Currency },
                        principalTable: "BillingInvoices",
                        principalColumns: new[] { "Id", "TenantId", "Environment", "Currency" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BillingPayments_PaymentGateways_PaymentGatewayId_GatewayKey_Environment",
                        columns: x => new { x.PaymentGatewayId, x.GatewayKey, x.Environment },
                        principalTable: "PaymentGateways",
                        principalColumns: new[] { "Id", "Key", "Environment" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BillingPayments_TenantSubscriptions_TenantSubscriptionId_TenantId",
                        columns: x => new { x.TenantSubscriptionId, x.TenantId },
                        principalTable: "TenantSubscriptions",
                        principalColumns: new[] { "Id", "TenantId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BillingPayments_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TenantAccountCreditLedgerEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AccountCreditBalanceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false, defaultValue: "EGP"),
                    Environment = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    AmountDelta = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    BalanceAfter = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    SourceType = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    ActorUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    ReferenceType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ReferenceId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TenantAccountCreditLedgerEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TenantAccountCreditLedgerEntries_TenantAccountCreditBalances_AccountCreditBalanceId_TenantId_Currency_Environment",
                        columns: x => new { x.AccountCreditBalanceId, x.TenantId, x.Currency, x.Environment },
                        principalTable: "TenantAccountCreditBalances",
                        principalColumns: new[] { "Id", "TenantId", "Currency", "Environment" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "BillingPaymentAllocations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PaymentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InvoiceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Environment = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false, defaultValue: "EGP"),
                    AllocatedAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    AllocatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    AllocatedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BillingPaymentAllocations", x => x.Id);
                    table.CheckConstraint("CK_BillingPaymentAllocations_PositiveAmount", "[AllocatedAmount] > 0");
                    table.ForeignKey(
                        name: "FK_BillingPaymentAllocations_BillingInvoices_InvoiceId_TenantId_Environment_Currency",
                        columns: x => new { x.InvoiceId, x.TenantId, x.Environment, x.Currency },
                        principalTable: "BillingInvoices",
                        principalColumns: new[] { "Id", "TenantId", "Environment", "Currency" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BillingPaymentAllocations_BillingPayments_PaymentId_TenantId_Environment_Currency",
                        columns: x => new { x.PaymentId, x.TenantId, x.Environment, x.Currency },
                        principalTable: "BillingPayments",
                        principalColumns: new[] { "Id", "TenantId", "Environment", "Currency" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "BillingPaymentAttempts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PaymentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AttemptNumber = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false, defaultValue: "EGP"),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ExternalAttemptId = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                    FailureCode = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    FailureMessageSafe = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    AttemptedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BillingPaymentAttempts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BillingPaymentAttempts_BillingPayments_PaymentId_TenantId_Currency",
                        columns: x => new { x.PaymentId, x.TenantId, x.Currency },
                        principalTable: "BillingPayments",
                        principalColumns: new[] { "Id", "TenantId", "Currency" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "BillingReceipts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InvoiceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PaymentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReceiptNumber = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Environment = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false, defaultValue: "EGP"),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    IssuedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BillingReceipts", x => x.Id);
                    table.CheckConstraint("CK_BillingReceipts_PositiveAmount", "[Amount] > 0");
                    table.ForeignKey(
                        name: "FK_BillingReceipts_BillingInvoices_InvoiceId_TenantId_Environment_Currency",
                        columns: x => new { x.InvoiceId, x.TenantId, x.Environment, x.Currency },
                        principalTable: "BillingInvoices",
                        principalColumns: new[] { "Id", "TenantId", "Environment", "Currency" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BillingReceipts_BillingPayments_PaymentId_TenantId_Environment_Currency",
                        columns: x => new { x.PaymentId, x.TenantId, x.Environment, x.Currency },
                        principalTable: "BillingPayments",
                        principalColumns: new[] { "Id", "TenantId", "Environment", "Currency" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BillingReceipts_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "BillingRefunds",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PaymentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InvoiceId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    GatewayKey = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Environment = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false, defaultValue: "EGP"),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    ExternalRefundId = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                    RequestedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    ProcessedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    RequestedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ConfirmedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    FailedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    FailureReasonSafe = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BillingRefunds", x => x.Id);
                    table.UniqueConstraint("AK_BillingRefunds_Id_Tenant_Env_Currency", x => new { x.Id, x.TenantId, x.Environment, x.Currency });
                    table.CheckConstraint("CK_BillingRefunds_PositiveAmount", "[Amount] > 0");
                    table.ForeignKey(
                        name: "FK_BillingRefunds_BillingInvoices_InvoiceId_TenantId_Environment_Currency",
                        columns: x => new { x.InvoiceId, x.TenantId, x.Environment, x.Currency },
                        principalTable: "BillingInvoices",
                        principalColumns: new[] { "Id", "TenantId", "Environment", "Currency" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BillingRefunds_BillingPayments_PaymentId_TenantId_GatewayKey_Environment_Currency",
                        columns: x => new { x.PaymentId, x.TenantId, x.GatewayKey, x.Environment, x.Currency },
                        principalTable: "BillingPayments",
                        principalColumns: new[] { "Id", "TenantId", "GatewayKey", "Environment", "Currency" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BillingRefunds_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "BillingCreditNotes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InvoiceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RefundId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreditNoteNumber = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Environment = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false, defaultValue: "EGP"),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    IssuedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    IssuedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BillingCreditNotes", x => x.Id);
                    table.CheckConstraint("CK_BillingCreditNotes_PositiveAmount", "[Amount] > 0");
                    table.ForeignKey(
                        name: "FK_BillingCreditNotes_BillingInvoices_InvoiceId_TenantId_Environment_Currency",
                        columns: x => new { x.InvoiceId, x.TenantId, x.Environment, x.Currency },
                        principalTable: "BillingInvoices",
                        principalColumns: new[] { "Id", "TenantId", "Environment", "Currency" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BillingCreditNotes_BillingRefunds_RefundId_TenantId_Environment_Currency",
                        columns: x => new { x.RefundId, x.TenantId, x.Environment, x.Currency },
                        principalTable: "BillingRefunds",
                        principalColumns: new[] { "Id", "TenantId", "Environment", "Currency" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BillingCreditNotes_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BillingCreditNotes_InvoiceId_TenantId_Environment_Currency",
                table: "BillingCreditNotes",
                columns: new[] { "InvoiceId", "TenantId", "Environment", "Currency" });

            migrationBuilder.CreateIndex(
                name: "IX_BillingCreditNotes_RefundId_TenantId_Environment_Currency",
                table: "BillingCreditNotes",
                columns: new[] { "RefundId", "TenantId", "Environment", "Currency" });

            migrationBuilder.CreateIndex(
                name: "IX_BillingCreditNotes_TenantId",
                table: "BillingCreditNotes",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "UX_BillingCreditNotes_CreditNoteNumber",
                table: "BillingCreditNotes",
                column: "CreditNoteNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BillingInvoiceLineItems_InvoiceId_SortOrder",
                table: "BillingInvoiceLineItems",
                columns: new[] { "InvoiceId", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_BillingInvoiceLineItems_InvoiceId_TenantId_Currency",
                table: "BillingInvoiceLineItems",
                columns: new[] { "InvoiceId", "TenantId", "Currency" });

            migrationBuilder.CreateIndex(
                name: "IX_BillingInvoiceLineItems_TenantId",
                table: "BillingInvoiceLineItems",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_BillingInvoices_Environment_Status_DueAtUtc",
                table: "BillingInvoices",
                columns: new[] { "Environment", "Status", "DueAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_BillingInvoices_TenantId_Status",
                table: "BillingInvoices",
                columns: new[] { "TenantId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_BillingInvoices_TenantSubscriptionId",
                table: "BillingInvoices",
                column: "TenantSubscriptionId");

            migrationBuilder.CreateIndex(
                name: "IX_BillingInvoices_TenantSubscriptionId_TenantId",
                table: "BillingInvoices",
                columns: new[] { "TenantSubscriptionId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "UX_BillingInvoices_InvoiceNumber",
                table: "BillingInvoices",
                column: "InvoiceNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BillingPaymentAllocations_InvoiceId",
                table: "BillingPaymentAllocations",
                column: "InvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_BillingPaymentAllocations_InvoiceId_TenantId_Environment_Currency",
                table: "BillingPaymentAllocations",
                columns: new[] { "InvoiceId", "TenantId", "Environment", "Currency" });

            migrationBuilder.CreateIndex(
                name: "IX_BillingPaymentAllocations_PaymentId",
                table: "BillingPaymentAllocations",
                column: "PaymentId");

            migrationBuilder.CreateIndex(
                name: "IX_BillingPaymentAllocations_PaymentId_TenantId_Environment_Currency",
                table: "BillingPaymentAllocations",
                columns: new[] { "PaymentId", "TenantId", "Environment", "Currency" });

            migrationBuilder.CreateIndex(
                name: "IX_BillingPaymentAllocations_TenantId",
                table: "BillingPaymentAllocations",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_BillingPaymentAttempts_PaymentId_AttemptNumber",
                table: "BillingPaymentAttempts",
                columns: new[] { "PaymentId", "AttemptNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BillingPaymentAttempts_PaymentId_TenantId_Currency",
                table: "BillingPaymentAttempts",
                columns: new[] { "PaymentId", "TenantId", "Currency" });

            migrationBuilder.CreateIndex(
                name: "IX_BillingPaymentAttempts_TenantId",
                table: "BillingPaymentAttempts",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_BillingPayments_Environment_Status_PaidAtUtc",
                table: "BillingPayments",
                columns: new[] { "Environment", "Status", "PaidAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_BillingPayments_InvoiceId_TenantId_Environment_Currency",
                table: "BillingPayments",
                columns: new[] { "InvoiceId", "TenantId", "Environment", "Currency" });

            migrationBuilder.CreateIndex(
                name: "IX_BillingPayments_PaymentGatewayId_GatewayKey_Environment",
                table: "BillingPayments",
                columns: new[] { "PaymentGatewayId", "GatewayKey", "Environment" });

            migrationBuilder.CreateIndex(
                name: "IX_BillingPayments_TenantId_Status",
                table: "BillingPayments",
                columns: new[] { "TenantId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_BillingPayments_TenantSubscriptionId_TenantId",
                table: "BillingPayments",
                columns: new[] { "TenantSubscriptionId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "UX_BillingPayments_Gateway_Env_ExternalPaymentId",
                table: "BillingPayments",
                columns: new[] { "GatewayKey", "Environment", "ExternalPaymentId" },
                unique: true,
                filter: "[ExternalPaymentId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_BillingPayments_InternalReference",
                table: "BillingPayments",
                column: "InternalReference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_BillingPayments_Tenant_IdempotencyKey",
                table: "BillingPayments",
                columns: new[] { "TenantId", "IdempotencyKey" },
                unique: true,
                filter: "[IdempotencyKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_BillingReceipts_InvoiceId_TenantId_Environment_Currency",
                table: "BillingReceipts",
                columns: new[] { "InvoiceId", "TenantId", "Environment", "Currency" });

            migrationBuilder.CreateIndex(
                name: "IX_BillingReceipts_PaymentId_TenantId_Environment_Currency",
                table: "BillingReceipts",
                columns: new[] { "PaymentId", "TenantId", "Environment", "Currency" });

            migrationBuilder.CreateIndex(
                name: "IX_BillingReceipts_TenantId",
                table: "BillingReceipts",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "UX_BillingReceipts_ReceiptNumber",
                table: "BillingReceipts",
                column: "ReceiptNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BillingRefunds_InvoiceId_TenantId_Environment_Currency",
                table: "BillingRefunds",
                columns: new[] { "InvoiceId", "TenantId", "Environment", "Currency" });

            migrationBuilder.CreateIndex(
                name: "IX_BillingRefunds_PaymentId",
                table: "BillingRefunds",
                column: "PaymentId");

            migrationBuilder.CreateIndex(
                name: "IX_BillingRefunds_PaymentId_TenantId_GatewayKey_Environment_Currency",
                table: "BillingRefunds",
                columns: new[] { "PaymentId", "TenantId", "GatewayKey", "Environment", "Currency" });

            migrationBuilder.CreateIndex(
                name: "IX_BillingRefunds_TenantId_Status",
                table: "BillingRefunds",
                columns: new[] { "TenantId", "Status" });

            migrationBuilder.CreateIndex(
                name: "UX_BillingRefunds_Gateway_Env_ExternalRefundId",
                table: "BillingRefunds",
                columns: new[] { "GatewayKey", "Environment", "ExternalRefundId" },
                unique: true,
                filter: "[ExternalRefundId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_PaymentGateways_Environment_Default",
                table: "PaymentGateways",
                column: "Environment",
                unique: true,
                filter: "[IsDefault] = 1");

            migrationBuilder.CreateIndex(
                name: "UX_PaymentGateways_Key_Environment",
                table: "PaymentGateways",
                columns: new[] { "Key", "Environment" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_TenantAccountCreditBalances_Tenant_Currency_Environment",
                table: "TenantAccountCreditBalances",
                columns: new[] { "TenantId", "Currency", "Environment" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TenantAccountCreditLedgerEntries_AccountCreditBalanceId",
                table: "TenantAccountCreditLedgerEntries",
                column: "AccountCreditBalanceId");

            migrationBuilder.CreateIndex(
                name: "IX_TenantAccountCreditLedgerEntries_AccountCreditBalanceId_TenantId_Currency_Environment",
                table: "TenantAccountCreditLedgerEntries",
                columns: new[] { "AccountCreditBalanceId", "TenantId", "Currency", "Environment" });

            migrationBuilder.CreateIndex(
                name: "IX_TenantAccountCreditLedgerEntries_TenantId_Environment_CreatedAtUtc",
                table: "TenantAccountCreditLedgerEntries",
                columns: new[] { "TenantId", "Environment", "CreatedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BillingCreditNotes");

            migrationBuilder.DropTable(
                name: "BillingInvoiceLineItems");

            migrationBuilder.DropTable(
                name: "BillingPaymentAllocations");

            migrationBuilder.DropTable(
                name: "BillingPaymentAttempts");

            migrationBuilder.DropTable(
                name: "BillingReceipts");

            migrationBuilder.DropTable(
                name: "TenantAccountCreditLedgerEntries");

            migrationBuilder.DropTable(
                name: "BillingRefunds");

            migrationBuilder.DropTable(
                name: "TenantAccountCreditBalances");

            migrationBuilder.DropTable(
                name: "BillingPayments");

            migrationBuilder.DropTable(
                name: "BillingInvoices");

            migrationBuilder.DropTable(
                name: "PaymentGateways");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_TenantSubscriptions_Id_TenantId",
                table: "TenantSubscriptions");
        }
    }
}
