using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Taboor_Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddBillingSettingsAndPermissionsPhase11 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "IframeId",
                table: "PaymentGateways",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IntegrationId",
                table: "PaymentGateways",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MerchantId",
                table: "PaymentGateways",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PublicKey",
                table: "PaymentGateways",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SupportedPaymentMethodsCsv",
                table: "PaymentGateways",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_PaymentGateways_Id_Env",
                table: "PaymentGateways",
                columns: new[] { "Id", "Environment" });

            migrationBuilder.CreateTable(
                name: "BillingSettings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SingletonKey = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    ActiveEnvironment = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    AllowManualBilling = table.Column<bool>(type: "bit", nullable: false),
                    AllowComplimentarySubscriptions = table.Column<bool>(type: "bit", nullable: false),
                    DefaultCurrency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    SupportedCurrenciesCsv = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    TaxEnabled = table.Column<bool>(type: "bit", nullable: false),
                    TaxRatePercent = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    IsTaxInclusive = table.Column<bool>(type: "bit", nullable: false),
                    TaxLabelEn = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    TaxLabelAr = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    TaxRegistrationNumber = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    LegalBusinessNameEn = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    LegalBusinessNameAr = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    BillingAddressEn = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    BillingAddressAr = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CommercialRegistrationNumber = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    SupportBillingEmail = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    SupportBillingPhone = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    InvoiceNumberPrefix = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ReceiptNumberPrefix = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CreditNoteNumberPrefix = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    RefundNumberPrefix = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    IncludeYearInDocumentNumber = table.Column<bool>(type: "bit", nullable: false),
                    DocumentSequencePadding = table.Column<int>(type: "int", nullable: false),
                    DefaultPaymentDueDays = table.Column<int>(type: "int", nullable: true),
                    AllowPartialPayments = table.Column<bool>(type: "bit", nullable: false),
                    GracePeriodDays = table.Column<int>(type: "int", nullable: false),
                    PaymentRetryIntervalHours = table.Column<int>(type: "int", nullable: false),
                    MaxPaymentRetryAttempts = table.Column<int>(type: "int", nullable: true),
                    EnableCashPayments = table.Column<bool>(type: "bit", nullable: false),
                    EnableBankTransferPayments = table.Column<bool>(type: "bit", nullable: false),
                    EnableInstaPayPayments = table.Column<bool>(type: "bit", nullable: false),
                    EnableMobileWalletPayments = table.Column<bool>(type: "bit", nullable: false),
                    EnableOtherManualPayments = table.Column<bool>(type: "bit", nullable: false),
                    BankTransferInstructionsEn = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    BankTransferInstructionsAr = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    InstaPayInstructionsEn = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    InstaPayInstructionsAr = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    MobileWalletInstructionsEn = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    MobileWalletInstructionsAr = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    RenewalReminderDaysCsv = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    TrialEndingReminderDaysCsv = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    GracePeriodReminderHours = table.Column<int>(type: "int", nullable: false),
                    PriceChangeNoticeMinimumDays = table.Column<int>(type: "int", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BillingSettings", x => x.Id);
                    table.CheckConstraint("CK_BillingSettings_DocPaddingRange", "[DocumentSequencePadding] >= 4 AND [DocumentSequencePadding] <= 10");
                    table.CheckConstraint("CK_BillingSettings_DueDaysRange", "[DefaultPaymentDueDays] IS NULL OR ([DefaultPaymentDueDays] >= 0 AND [DefaultPaymentDueDays] <= 365)");
                    table.CheckConstraint("CK_BillingSettings_GracePeriodRange", "[GracePeriodDays] >= 0 AND [GracePeriodDays] <= 365");
                    table.CheckConstraint("CK_BillingSettings_MaxRetryAttemptsRange", "[MaxPaymentRetryAttempts] IS NULL OR ([MaxPaymentRetryAttempts] >= 0 AND [MaxPaymentRetryAttempts] <= 20)");
                    table.CheckConstraint("CK_BillingSettings_PriceNoticeMinDays", "[PriceChangeNoticeMinimumDays] >= 30 AND [PriceChangeNoticeMinimumDays] <= 365");
                    table.CheckConstraint("CK_BillingSettings_RetryIntervalRange", "[PaymentRetryIntervalHours] >= 1 AND [PaymentRetryIntervalHours] <= 720");
                    table.CheckConstraint("CK_BillingSettings_TaxRateRange", "[TaxRatePercent] >= 0 AND [TaxRatePercent] <= 100");
                });

            migrationBuilder.CreateTable(
                name: "PaymentGatewayCredentials",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PaymentGatewayId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Environment = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    EncryptedApiKey = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: true),
                    ApiKeyLastFour = table.Column<string>(type: "nvarchar(8)", maxLength: 8, nullable: true),
                    EncryptedSecretKey = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: true),
                    SecretKeyLastFour = table.Column<string>(type: "nvarchar(8)", maxLength: 8, nullable: true),
                    EncryptedHmacSecret = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: true),
                    HmacSecretLastFour = table.Column<string>(type: "nvarchar(8)", maxLength: 8, nullable: true),
                    LastRotatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentGatewayCredentials", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PaymentGatewayCredentials_PaymentGateways_PaymentGatewayId_Environment",
                        columns: x => new { x.PaymentGatewayId, x.Environment },
                        principalTable: "PaymentGateways",
                        principalColumns: new[] { "Id", "Environment" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "BillingNotificationEventConfigs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BillingSettingsId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    IsMandatory = table.Column<bool>(type: "bit", nullable: false),
                    WebInAppEnabled = table.Column<bool>(type: "bit", nullable: true),
                    EmailEnabled = table.Column<bool>(type: "bit", nullable: true),
                    MobilePushEnabled = table.Column<bool>(type: "bit", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BillingNotificationEventConfigs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BillingNotificationEventConfigs_BillingSettings_BillingSettingsId",
                        column: x => x.BillingSettingsId,
                        principalTable: "BillingSettings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "UX_BillingNotificationEventConfigs_Settings_Event",
                table: "BillingNotificationEventConfigs",
                columns: new[] { "BillingSettingsId", "EventKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_BillingSettings_SingletonKey",
                table: "BillingSettings",
                column: "SingletonKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_PaymentGatewayCredentials_Gateway_Environment",
                table: "PaymentGatewayCredentials",
                columns: new[] { "PaymentGatewayId", "Environment" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BillingNotificationEventConfigs");

            migrationBuilder.DropTable(
                name: "PaymentGatewayCredentials");

            migrationBuilder.DropTable(
                name: "BillingSettings");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_PaymentGateways_Id_Env",
                table: "PaymentGateways");

            migrationBuilder.DropColumn(
                name: "IframeId",
                table: "PaymentGateways");

            migrationBuilder.DropColumn(
                name: "IntegrationId",
                table: "PaymentGateways");

            migrationBuilder.DropColumn(
                name: "MerchantId",
                table: "PaymentGateways");

            migrationBuilder.DropColumn(
                name: "PublicKey",
                table: "PaymentGateways");

            migrationBuilder.DropColumn(
                name: "SupportedPaymentMethodsCsv",
                table: "PaymentGateways");
        }
    }
}
