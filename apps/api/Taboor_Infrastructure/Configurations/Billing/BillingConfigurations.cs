using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Infrastructure.Configurations.Billing;

public class PaymentGatewayConfiguration : IEntityTypeConfiguration<PaymentGateway>
{
    public void Configure(EntityTypeBuilder<PaymentGateway> builder)
    {
        builder.ToTable("PaymentGateways", t =>
            t.HasCheckConstraint("CK_PaymentGateways_DefaultMustBeEnabled", "[IsDefault] = 0 OR [IsEnabled] = 1"));
        builder.HasKey(x => x.Id);
        builder.HasAlternateKey(x => new { x.Id, x.Environment })
            .HasName("AK_PaymentGateways_Id_Env");
        builder.HasAlternateKey(x => new { x.Id, x.Key, x.Environment })
            .HasName("AK_PaymentGateways_Id_Key_Env");

        builder.Property(x => x.Key).IsRequired().HasMaxLength(64);
        builder.Property(x => x.DisplayNameEn).IsRequired().HasMaxLength(120);
        builder.Property(x => x.DisplayNameAr).IsRequired().HasMaxLength(120);
        builder.Property(x => x.Environment).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.MerchantId).HasMaxLength(100);
        builder.Property(x => x.IntegrationId).HasMaxLength(100);
        builder.Property(x => x.IframeId).HasMaxLength(100);
        builder.Property(x => x.PublicKey).HasMaxLength(256);
        builder.Property(x => x.SupportedPaymentMethodsCsv).HasMaxLength(256);
        builder.Property(x => x.ConcurrencyStamp).IsRequired().HasMaxLength(64).IsConcurrencyToken();

        builder.HasIndex(x => new { x.Key, x.Environment })
            .IsUnique()
            .HasDatabaseName("UX_PaymentGateways_Key_Environment");

        builder.HasIndex(x => x.Environment)
            .IsUnique()
            .HasDatabaseName("UX_PaymentGateways_Environment_Default")
            .HasFilter("[IsDefault] = 1");
    }
}

public class BillingInvoiceConfiguration : IEntityTypeConfiguration<BillingInvoice>
{
    public void Configure(EntityTypeBuilder<BillingInvoice> builder)
    {
        builder.ToTable("BillingInvoices", t =>
            t.HasCheckConstraint(
                "CK_BillingInvoices_MonetaryNonNegative",
                "[Subtotal] >= 0 AND [DiscountTotal] >= 0 AND [TaxTotal] >= 0 AND [Total] >= 0 AND [AmountPaid] >= 0 AND [OutstandingBalance] >= 0 AND [AmountPaid] <= [Total]"));
        builder.HasKey(x => x.Id);
        builder.HasAlternateKey(x => new { x.Id, x.TenantId, x.Currency })
            .HasName("AK_BillingInvoices_Id_Tenant_Currency");
        builder.HasAlternateKey(x => new { x.Id, x.TenantId, x.Environment, x.Currency })
            .HasName("AK_BillingInvoices_Id_Tenant_Env_Currency");

        builder.Property(x => x.InvoiceNumber).IsRequired().HasMaxLength(64);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(x => x.Environment).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.WorkflowType).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(x => x.Purpose).HasConversion<string>().HasMaxLength(40).IsRequired();
        builder.Property(x => x.Currency).IsRequired().HasMaxLength(3).HasDefaultValue("EGP");

        builder.Property(x => x.Subtotal).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.DiscountTotal).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.TaxableAmount).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.TaxTotal).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.Total).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.AmountPaid).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.OutstandingBalance).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.TaxRateSnapshot).HasPrecision(5, 2).IsRequired();

        builder.Property(x => x.TenantNameSnapshot).IsRequired().HasMaxLength(200);
        builder.Property(x => x.TenantEmailSnapshot).HasMaxLength(256);
        builder.Property(x => x.TenantPhoneSnapshot).HasMaxLength(50);
        builder.Property(x => x.TenantAddressSnapshot).HasMaxLength(500);
        builder.Property(x => x.PlanNameSnapshot).HasMaxLength(150);
        builder.Property(x => x.IssuerNameEnSnapshot).HasMaxLength(200);
        builder.Property(x => x.IssuerNameArSnapshot).HasMaxLength(200);
        builder.Property(x => x.IssuerAddressEnSnapshot).HasMaxLength(500);
        builder.Property(x => x.IssuerAddressArSnapshot).HasMaxLength(500);
        builder.Property(x => x.IssuerCommercialRegSnapshot).HasMaxLength(100);
        builder.Property(x => x.IssuerTaxRegSnapshot).HasMaxLength(100);
        builder.Property(x => x.IssuerEmailSnapshot).HasMaxLength(256);
        builder.Property(x => x.IssuerPhoneSnapshot).HasMaxLength(50);
        builder.Property(x => x.VoidReason).HasMaxLength(500);
        builder.Property(x => x.Notes).HasMaxLength(1000);
        builder.Property(x => x.InternalNotes).HasMaxLength(1000);
        builder.Property(x => x.IdempotencyKey).HasMaxLength(128);
        builder.Property(x => x.RequestFingerprint).HasMaxLength(64);
        builder.Property(x => x.CreatedByUserId).HasMaxLength(450);
        builder.Property(x => x.IssuedByUserId).HasMaxLength(450);
        builder.Property(x => x.VoidedByUserId).HasMaxLength(450);
        builder.Property(x => x.ConcurrencyStamp).IsRequired().HasMaxLength(64).IsConcurrencyToken();

        builder.HasIndex(x => new { x.TenantId, x.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("UX_BillingInvoices_Tenant_IdempotencyKey")
            .HasFilter("[IdempotencyKey] IS NOT NULL");

        builder.Property(x => x.TenantNameSnapshot).IsRequired().HasMaxLength(200);
        builder.Property(x => x.PlanNameSnapshot).HasMaxLength(100);
        builder.Property(x => x.VoidReason).HasMaxLength(500);
        builder.Property(x => x.Notes).HasMaxLength(1000);
        builder.Property(x => x.CreatedByUserId).HasMaxLength(450);
        builder.Property(x => x.ConcurrencyStamp).IsRequired().HasMaxLength(64).IsConcurrencyToken();

        builder.HasOne(x => x.Tenant)
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.TenantSubscription)
            .WithMany()
            .HasForeignKey(x => new { x.TenantSubscriptionId, x.TenantId })
            .HasPrincipalKey(s => new { s.Id, s.TenantId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.Navigation(x => x.LineItems).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(x => x.InvoiceNumber)
            .IsUnique()
            .HasDatabaseName("UX_BillingInvoices_InvoiceNumber");
        builder.HasIndex(x => new { x.TenantId, x.Status });
        builder.HasIndex(x => new { x.Environment, x.Status, x.DueAtUtc });
        builder.HasIndex(x => x.TenantSubscriptionId);
        builder.HasIndex(x => new { x.TenantSubscriptionId, x.IntendedBaseEntitlementId })
            .HasDatabaseName("IX_BillingInvoices_TenantSubscriptionId_IntendedBaseEntitlementId")
            .HasFilter("[IntendedBaseEntitlementId] IS NOT NULL");
        builder.HasIndex(x => new { x.TenantSubscriptionId, x.FundedEntitlementId })
            .HasDatabaseName("IX_BillingInvoices_TenantSubscriptionId_FundedEntitlementId")
            .HasFilter("[FundedEntitlementId] IS NOT NULL");
    }
}

public class BillingInvoiceLineItemConfiguration : IEntityTypeConfiguration<BillingInvoiceLineItem>
{
    public void Configure(EntityTypeBuilder<BillingInvoiceLineItem> builder)
    {
        builder.ToTable("BillingInvoiceLineItems");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.DescriptionEn).IsRequired().HasMaxLength(300);
        builder.Property(x => x.DescriptionAr).IsRequired().HasMaxLength(300);
        builder.Property(x => x.UnitPrice).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.DiscountAmount).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.TaxAmount).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.LineTotal).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.Currency).IsRequired().HasMaxLength(3).HasDefaultValue("EGP");

        builder.HasOne(x => x.Invoice)
            .WithMany(i => i.LineItems)
            .HasForeignKey(x => new { x.InvoiceId, x.TenantId, x.Currency })
            .HasPrincipalKey(i => new { i.Id, i.TenantId, i.Currency })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.InvoiceId, x.SortOrder });
        builder.HasIndex(x => x.TenantId);
    }
}

public class BillingPaymentConfiguration : IEntityTypeConfiguration<BillingPayment>
{
    public void Configure(EntityTypeBuilder<BillingPayment> builder)
    {
        builder.ToTable("BillingPayments", t =>
            t.HasCheckConstraint(
                "CK_BillingPayments_Amounts",
                "[Amount] > 0 AND [RefundedAmount] >= 0 AND [RefundedAmount] <= [Amount]"));
        builder.HasKey(x => x.Id);
        builder.HasAlternateKey(x => new { x.Id, x.TenantId, x.Currency })
            .HasName("AK_BillingPayments_Id_Tenant_Currency");
        builder.HasAlternateKey(x => new { x.Id, x.TenantId, x.Environment, x.Currency })
            .HasName("AK_BillingPayments_Id_Tenant_Env_Currency");
        builder.HasAlternateKey(x => new { x.Id, x.TenantId, x.GatewayKey, x.Environment, x.Currency })
            .HasName("AK_BillingPayments_Id_Tenant_Gw_Env_Currency");

        builder.Property(x => x.GatewayKey).IsRequired().HasMaxLength(64);
        builder.Property(x => x.Environment).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.WorkflowType).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(x => x.ManualPaymentMethod).HasConversion<string>().HasMaxLength(30);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(30).IsRequired();

        builder.Property(x => x.Currency).IsRequired().HasMaxLength(3).HasDefaultValue("EGP");
        builder.Property(x => x.Amount).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.RefundedAmount).HasPrecision(18, 2).IsRequired();

        builder.Property(x => x.InternalReference).IsRequired().HasMaxLength(64);
        builder.Property(x => x.ExternalPaymentId).HasMaxLength(255);
        builder.Property(x => x.ExternalOrderId).HasMaxLength(255);
        builder.Property(x => x.IdempotencyKey).HasMaxLength(128);
        builder.Property(x => x.RequestFingerprint).HasMaxLength(128);
        builder.Property(x => x.RecordedByUserId).HasMaxLength(450);
        builder.Property(x => x.Notes).HasMaxLength(1000);
        builder.Property(x => x.ProofStoragePath).HasMaxLength(500);
        builder.Property(x => x.ConcurrencyStamp).IsRequired().HasMaxLength(64).IsConcurrencyToken();

        builder.HasOne(x => x.Tenant)
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Invoice)
            .WithMany()
            .HasForeignKey(x => new { x.InvoiceId, x.TenantId, x.Environment, x.Currency })
            .HasPrincipalKey(i => new { i.Id, i.TenantId, i.Environment, i.Currency })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.TenantSubscription)
            .WithMany()
            .HasForeignKey(x => new { x.TenantSubscriptionId, x.TenantId })
            .HasPrincipalKey(s => new { s.Id, s.TenantId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.PaymentGateway)
            .WithMany()
            .HasForeignKey(x => new { x.PaymentGatewayId, x.GatewayKey, x.Environment })
            .HasPrincipalKey(g => new { g.Id, g.Key, g.Environment })
            .OnDelete(DeleteBehavior.Restrict);

        builder.Navigation(x => x.Attempts).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(x => x.Allocations).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(x => x.InternalReference)
            .IsUnique()
            .HasDatabaseName("UX_BillingPayments_InternalReference");

        builder.HasIndex(x => new { x.GatewayKey, x.Environment, x.ExternalPaymentId })
            .IsUnique()
            .HasDatabaseName("UX_BillingPayments_Gateway_Env_ExternalPaymentId")
            .HasFilter("[ExternalPaymentId] IS NOT NULL");

        builder.HasIndex(x => new { x.TenantId, x.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("UX_BillingPayments_Tenant_IdempotencyKey")
            .HasFilter("[IdempotencyKey] IS NOT NULL");

        builder.HasIndex(x => new { x.TenantId, x.Status });
        builder.HasIndex(x => new { x.Environment, x.Status, x.PaidAtUtc });
    }
}

public class BillingPaymentAttemptConfiguration : IEntityTypeConfiguration<BillingPaymentAttempt>
{
    public void Configure(EntityTypeBuilder<BillingPaymentAttempt> builder)
    {
        builder.ToTable("BillingPaymentAttempts", t =>
            t.HasCheckConstraint("CK_BillingPaymentAttempts_PositiveAmount", "[Amount] > 0"));
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(x => x.Currency).IsRequired().HasMaxLength(3).HasDefaultValue("EGP");
        builder.Property(x => x.Amount).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.ExternalAttemptId).HasMaxLength(255);
        builder.Property(x => x.FailureCode).HasMaxLength(100);
        builder.Property(x => x.FailureMessageSafe).HasMaxLength(500);

        builder.HasOne(x => x.Payment)
            .WithMany(p => p.Attempts)
            .HasForeignKey(x => new { x.PaymentId, x.TenantId, x.Currency })
            .HasPrincipalKey(p => new { p.Id, p.TenantId, p.Currency })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.PaymentId, x.AttemptNumber }).IsUnique();
        builder.HasIndex(x => x.TenantId);
    }
}

public class BillingPaymentAllocationConfiguration : IEntityTypeConfiguration<BillingPaymentAllocation>
{
    public void Configure(EntityTypeBuilder<BillingPaymentAllocation> builder)
    {
        builder.ToTable("BillingPaymentAllocations", t =>
            t.HasCheckConstraint("CK_BillingPaymentAllocations_PositiveAmount", "[AllocatedAmount] > 0"));
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Environment).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.Currency).IsRequired().HasMaxLength(3).HasDefaultValue("EGP");
        builder.Property(x => x.AllocatedAmount).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.AllocatedByUserId).HasMaxLength(450);

        builder.HasOne(x => x.Payment)
            .WithMany(p => p.Allocations)
            .HasForeignKey(x => new { x.PaymentId, x.TenantId, x.Environment, x.Currency })
            .HasPrincipalKey(p => new { p.Id, p.TenantId, p.Environment, p.Currency })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Invoice)
            .WithMany()
            .HasForeignKey(x => new { x.InvoiceId, x.TenantId, x.Environment, x.Currency })
            .HasPrincipalKey(i => new { i.Id, i.TenantId, i.Environment, i.Currency })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.PaymentId);
        builder.HasIndex(x => x.InvoiceId);
        builder.HasIndex(x => x.TenantId);
    }
}

public class BillingReceiptConfiguration : IEntityTypeConfiguration<BillingReceipt>
{
    public void Configure(EntityTypeBuilder<BillingReceipt> builder)
    {
        builder.ToTable("BillingReceipts", t =>
            t.HasCheckConstraint("CK_BillingReceipts_PositiveAmount", "[Amount] > 0"));
        builder.HasKey(x => x.Id);

        builder.Property(x => x.ReceiptNumber).IsRequired().HasMaxLength(64);
        builder.Property(x => x.Environment).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.Currency).IsRequired().HasMaxLength(3).HasDefaultValue("EGP");
        builder.Property(x => x.Amount).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.PaymentMethodSnapshot).IsRequired().HasMaxLength(64);
        builder.Property(x => x.PaymentReferenceSnapshot).HasMaxLength(255);
        builder.Property(x => x.TenantNameSnapshot).HasMaxLength(200);
        builder.Property(x => x.IssuerNameEnSnapshot).HasMaxLength(200);
        builder.Property(x => x.IssuerNameArSnapshot).HasMaxLength(200);
        builder.Property(x => x.IssuerAddressEnSnapshot).HasMaxLength(500);
        builder.Property(x => x.IssuerAddressArSnapshot).HasMaxLength(500);
        builder.Property(x => x.IssuerCommercialRegSnapshot).HasMaxLength(100);
        builder.Property(x => x.IssuerTaxRegSnapshot).HasMaxLength(100);
        builder.Property(x => x.IssuerEmailSnapshot).HasMaxLength(256);
        builder.Property(x => x.IssuerPhoneSnapshot).HasMaxLength(50);

        builder.HasOne(x => x.Tenant).WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Invoice)
            .WithMany()
            .HasForeignKey(x => new { x.InvoiceId, x.TenantId, x.Environment, x.Currency })
            .HasPrincipalKey(i => new { i.Id, i.TenantId, i.Environment, i.Currency })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Payment)
            .WithMany()
            .HasForeignKey(x => new { x.PaymentId, x.TenantId, x.Environment, x.Currency })
            .HasPrincipalKey(p => new { p.Id, p.TenantId, p.Environment, p.Currency })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.ReceiptNumber).IsUnique().HasDatabaseName("UX_BillingReceipts_ReceiptNumber");
        builder.HasIndex(x => new { x.InvoiceId, x.PaymentId }).IsUnique().HasDatabaseName("UX_BillingReceipts_Invoice_Payment");
        builder.HasIndex(x => x.TenantId);
    }
}

public class BillingCreditNoteConfiguration : IEntityTypeConfiguration<BillingCreditNote>
{
    public void Configure(EntityTypeBuilder<BillingCreditNote> builder)
    {
        builder.ToTable("BillingCreditNotes", t =>
            t.HasCheckConstraint("CK_BillingCreditNotes_PositiveAmount", "[Amount] > 0"));
        builder.HasKey(x => x.Id);

        builder.Property(x => x.CreditNoteNumber).IsRequired().HasMaxLength(64);
        builder.Property(x => x.Environment).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.Currency).IsRequired().HasMaxLength(3).HasDefaultValue("EGP");
        builder.Property(x => x.Amount).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.Reason).IsRequired().HasMaxLength(500);
        builder.Property(x => x.IssuedByUserId).HasMaxLength(450);
        builder.Property(x => x.OriginalInvoiceNumberSnapshot).HasMaxLength(64);
        builder.Property(x => x.TenantNameSnapshot).HasMaxLength(200);
        builder.Property(x => x.IssuerNameEnSnapshot).HasMaxLength(200);
        builder.Property(x => x.IssuerNameArSnapshot).HasMaxLength(200);
        builder.Property(x => x.IssuerAddressEnSnapshot).HasMaxLength(500);
        builder.Property(x => x.IssuerAddressArSnapshot).HasMaxLength(500);
        builder.Property(x => x.IssuerCommercialRegSnapshot).HasMaxLength(100);
        builder.Property(x => x.IssuerTaxRegSnapshot).HasMaxLength(100);

        builder.HasOne(x => x.Tenant).WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Invoice)
            .WithMany()
            .HasForeignKey(x => new { x.InvoiceId, x.TenantId, x.Environment, x.Currency })
            .HasPrincipalKey(i => new { i.Id, i.TenantId, i.Environment, i.Currency })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Refund)
            .WithMany()
            .HasForeignKey(x => new { x.RefundId, x.TenantId, x.Environment, x.Currency })
            .HasPrincipalKey(r => new { r.Id, r.TenantId, r.Environment, r.Currency })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.CreditNoteNumber).IsUnique().HasDatabaseName("UX_BillingCreditNotes_CreditNoteNumber");
        builder.HasIndex(x => new { x.InvoiceId, x.RefundId })
            .IsUnique()
            .HasDatabaseName("UX_BillingCreditNotes_Invoice_Refund")
            .HasFilter("[RefundId] IS NOT NULL");
        builder.HasIndex(x => x.RefundId)
            .IsUnique()
            .HasDatabaseName("UX_BillingCreditNotes_RefundId")
            .HasFilter("[RefundId] IS NOT NULL");
        builder.HasIndex(x => x.TenantId);
    }
}

public class BillingRefundConfiguration : IEntityTypeConfiguration<BillingRefund>
{
    public void Configure(EntityTypeBuilder<BillingRefund> builder)
    {
        builder.ToTable("BillingRefunds", t =>
            t.HasCheckConstraint("CK_BillingRefunds_PositiveAmount", "[Amount] > 0"));
        builder.HasKey(x => x.Id);
        builder.HasAlternateKey(x => new { x.Id, x.TenantId, x.Environment, x.Currency })
            .HasName("AK_BillingRefunds_Id_Tenant_Env_Currency");

        builder.Property(x => x.GatewayKey).IsRequired().HasMaxLength(64);
        builder.Property(x => x.Environment).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(x => x.Currency).IsRequired().HasMaxLength(3).HasDefaultValue("EGP");
        builder.Property(x => x.Amount).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.Reason).IsRequired().HasMaxLength(500);
        builder.Property(x => x.ExternalRefundId).HasMaxLength(255);
        builder.Property(x => x.IdempotencyKey).HasMaxLength(128);
        builder.Property(x => x.RequestFingerprint).HasMaxLength(128);
        builder.Property(x => x.RequestedByUserId).IsRequired().HasMaxLength(450);
        builder.Property(x => x.ProcessedByUserId).HasMaxLength(450);
        builder.Property(x => x.FailureReasonSafe).HasMaxLength(500);
        builder.Property(x => x.ConcurrencyStamp).IsRequired().HasMaxLength(64).IsConcurrencyToken();

        builder.HasOne(x => x.Tenant).WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Payment)
            .WithMany()
            .HasForeignKey(x => new { x.PaymentId, x.TenantId, x.GatewayKey, x.Environment, x.Currency })
            .HasPrincipalKey(p => new { p.Id, p.TenantId, p.GatewayKey, p.Environment, p.Currency })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Invoice)
            .WithMany()
            .HasForeignKey(x => new { x.InvoiceId, x.TenantId, x.Environment, x.Currency })
            .HasPrincipalKey(i => new { i.Id, i.TenantId, i.Environment, i.Currency })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.GatewayKey, x.Environment, x.ExternalRefundId })
            .IsUnique()
            .HasDatabaseName("UX_BillingRefunds_Gateway_Env_ExternalRefundId")
            .HasFilter("[ExternalRefundId] IS NOT NULL");

        builder.HasIndex(x => new { x.TenantId, x.Environment, x.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("UX_BillingRefunds_Tenant_Env_IdempotencyKey")
            .HasFilter("[IdempotencyKey] IS NOT NULL");

        builder.HasIndex(x => new { x.TenantId, x.Status });
        builder.HasIndex(x => x.PaymentId);
    }
}

public class TenantAccountCreditBalanceConfiguration : IEntityTypeConfiguration<TenantAccountCreditBalance>
{
    public void Configure(EntityTypeBuilder<TenantAccountCreditBalance> builder)
    {
        builder.ToTable("TenantAccountCreditBalances", t =>
            t.HasCheckConstraint("CK_TenantAccountCreditBalances_NonNegativeBalance", "[Balance] >= 0"));
        builder.HasKey(x => x.Id);
        builder.HasAlternateKey(x => new { x.Id, x.TenantId, x.Currency, x.Environment })
            .HasName("AK_TenantAccountCreditBalances_Id_Tenant_Curr_Env");

        builder.Property(x => x.Currency).IsRequired().HasMaxLength(3).HasDefaultValue("EGP");
        builder.Property(x => x.Environment).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.Balance).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.ConcurrencyStamp).IsRequired().HasMaxLength(64).IsConcurrencyToken();

        builder.HasOne(x => x.Tenant)
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Navigation(x => x.Entries).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(x => new { x.TenantId, x.Currency, x.Environment })
            .IsUnique()
            .HasDatabaseName("UX_TenantAccountCreditBalances_Tenant_Currency_Environment");
    }
}

public class TenantAccountCreditLedgerEntryConfiguration : IEntityTypeConfiguration<TenantAccountCreditLedgerEntry>
{
    public void Configure(EntityTypeBuilder<TenantAccountCreditLedgerEntry> builder)
    {
        builder.ToTable("TenantAccountCreditLedgerEntries");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Currency).IsRequired().HasMaxLength(3).HasDefaultValue("EGP");
        builder.Property(x => x.Environment).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.AmountDelta).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.BalanceAfter).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.SourceType).HasConversion<string>().HasMaxLength(40).IsRequired();
        builder.Property(x => x.Reason).IsRequired().HasMaxLength(500);
        builder.Property(x => x.ActorUserId).HasMaxLength(450);
        builder.Property(x => x.ReferenceType).HasMaxLength(100);
        builder.Property(x => x.IdempotencyKey).HasMaxLength(128);
        builder.Property(x => x.RequestFingerprint).HasMaxLength(128);

        builder.HasOne(x => x.AccountCreditBalance)
            .WithMany(b => b.Entries)
            .HasForeignKey(x => new { x.AccountCreditBalanceId, x.TenantId, x.Currency, x.Environment })
            .HasPrincipalKey(b => new { b.Id, b.TenantId, b.Currency, b.Environment })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.TenantId, x.Environment, x.CreatedAtUtc });
        builder.HasIndex(x => x.AccountCreditBalanceId);
        builder.HasIndex(x => new { x.AccountCreditBalanceId, x.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("UX_TenantAccountCreditLedger_Balance_IdempotencyKey")
            .HasFilter("[IdempotencyKey] IS NOT NULL");
    }
}

public class BillingSettingsConfiguration : IEntityTypeConfiguration<BillingSettings>
{
    public void Configure(EntityTypeBuilder<BillingSettings> builder)
    {
        builder.ToTable("BillingSettings", t =>
        {
            t.HasCheckConstraint("CK_BillingSettings_TaxRateRange", "[TaxRatePercent] >= 0 AND [TaxRatePercent] <= 100");
            t.HasCheckConstraint("CK_BillingSettings_GracePeriodRange", "[GracePeriodDays] >= 0 AND [GracePeriodDays] <= 365");
            t.HasCheckConstraint("CK_BillingSettings_RetryIntervalRange", "[PaymentRetryIntervalHours] >= 1 AND [PaymentRetryIntervalHours] <= 720");
            t.HasCheckConstraint("CK_BillingSettings_MaxRetryAttemptsRange", "[MaxPaymentRetryAttempts] IS NULL OR ([MaxPaymentRetryAttempts] >= 0 AND [MaxPaymentRetryAttempts] <= 20)");
            t.HasCheckConstraint("CK_BillingSettings_DocPaddingRange", "[DocumentSequencePadding] >= 4 AND [DocumentSequencePadding] <= 10");
            t.HasCheckConstraint("CK_BillingSettings_PriceNoticeMinDays", "[PriceChangeNoticeMinimumDays] >= 30 AND [PriceChangeNoticeMinimumDays] <= 365");
            t.HasCheckConstraint("CK_BillingSettings_DueDaysRange", "[DefaultPaymentDueDays] IS NULL OR ([DefaultPaymentDueDays] >= 0 AND [DefaultPaymentDueDays] <= 365)");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.SingletonKey).IsRequired().HasMaxLength(32);
        builder.HasIndex(x => x.SingletonKey)
            .IsUnique()
            .HasDatabaseName("UX_BillingSettings_SingletonKey");

        builder.Property(x => x.ActiveEnvironment).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.DefaultCurrency).IsRequired().HasMaxLength(3);
        builder.Property(x => x.SupportedCurrenciesCsv).IsRequired().HasMaxLength(128);

        builder.Property(x => x.TaxRatePercent).HasPrecision(5, 2).IsRequired();
        builder.Property(x => x.TaxLabelEn).HasMaxLength(100);
        builder.Property(x => x.TaxLabelAr).HasMaxLength(100);
        builder.Property(x => x.TaxRegistrationNumber).HasMaxLength(100);

        builder.Property(x => x.LegalBusinessNameEn).HasMaxLength(200);
        builder.Property(x => x.LegalBusinessNameAr).HasMaxLength(200);
        builder.Property(x => x.BillingAddressEn).HasMaxLength(500);
        builder.Property(x => x.BillingAddressAr).HasMaxLength(500);
        builder.Property(x => x.CommercialRegistrationNumber).HasMaxLength(100);
        builder.Property(x => x.SupportBillingEmail).HasMaxLength(256);
        builder.Property(x => x.SupportBillingPhone).HasMaxLength(50);

        builder.Property(x => x.InvoiceNumberPrefix).IsRequired().HasMaxLength(20);
        builder.Property(x => x.ReceiptNumberPrefix).IsRequired().HasMaxLength(20);
        builder.Property(x => x.CreditNoteNumberPrefix).IsRequired().HasMaxLength(20);
        builder.Property(x => x.RefundNumberPrefix).IsRequired().HasMaxLength(20);

        builder.Property(x => x.BankTransferInstructionsEn).HasMaxLength(1000);
        builder.Property(x => x.BankTransferInstructionsAr).HasMaxLength(1000);
        builder.Property(x => x.InstaPayInstructionsEn).HasMaxLength(1000);
        builder.Property(x => x.InstaPayInstructionsAr).HasMaxLength(1000);
        builder.Property(x => x.MobileWalletInstructionsEn).HasMaxLength(1000);
        builder.Property(x => x.MobileWalletInstructionsAr).HasMaxLength(1000);

        builder.Property(x => x.RenewalReminderDaysCsv).IsRequired().HasMaxLength(64);
        builder.Property(x => x.TrialEndingReminderDaysCsv).IsRequired().HasMaxLength(64);

        builder.Property(x => x.UpdatedByUserId).HasMaxLength(450);
        builder.Property(x => x.ConcurrencyStamp).IsRequired().HasMaxLength(64).IsConcurrencyToken();
    }
}

public class PaymentGatewayCredentialConfiguration : IEntityTypeConfiguration<PaymentGatewayCredential>
{
    public void Configure(EntityTypeBuilder<PaymentGatewayCredential> builder)
    {
        builder.ToTable("PaymentGatewayCredentials");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Environment).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.EncryptedApiKey).HasMaxLength(2048);
        builder.Property(x => x.ApiKeyLastFour).HasMaxLength(8);
        builder.Property(x => x.EncryptedSecretKey).HasMaxLength(2048);
        builder.Property(x => x.SecretKeyLastFour).HasMaxLength(8);
        builder.Property(x => x.EncryptedHmacSecret).HasMaxLength(2048);
        builder.Property(x => x.HmacSecretLastFour).HasMaxLength(8);
        builder.Property(x => x.UpdatedByUserId).HasMaxLength(450);
        builder.Property(x => x.ConcurrencyStamp).IsRequired().HasMaxLength(64).IsConcurrencyToken();

        builder.HasIndex(x => new { x.PaymentGatewayId, x.Environment })
            .IsUnique()
            .HasDatabaseName("UX_PaymentGatewayCredentials_Gateway_Environment");

        builder.HasOne(x => x.PaymentGateway)
            .WithMany()
            .HasForeignKey(x => new { x.PaymentGatewayId, x.Environment })
            .HasPrincipalKey(g => new { g.Id, g.Environment })
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class BillingNotificationEventConfigConfiguration : IEntityTypeConfiguration<BillingNotificationEventConfig>
{
    public void Configure(EntityTypeBuilder<BillingNotificationEventConfig> builder)
    {
        builder.ToTable("BillingNotificationEventConfigs");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.EventKey).IsRequired().HasMaxLength(100);
        builder.Property(x => x.ConcurrencyStamp).IsRequired().HasMaxLength(64).IsConcurrencyToken();

        builder.HasIndex(x => new { x.BillingSettingsId, x.EventKey })
            .IsUnique()
            .HasDatabaseName("UX_BillingNotificationEventConfigs_Settings_Event");

        builder.HasOne(x => x.BillingSettings)
            .WithMany()
            .HasForeignKey(x => x.BillingSettingsId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class BillingDocumentSequenceConfiguration : IEntityTypeConfiguration<BillingDocumentSequence>
{
    public void Configure(EntityTypeBuilder<BillingDocumentSequence> builder)
    {
        builder.ToTable("BillingDocumentSequences", t =>
            t.HasCheckConstraint("CK_BillingDocumentSequences_NonNegative", "[LastNumber] >= 0"));
        builder.HasKey(x => x.Id);

        builder.Property(x => x.DocumentType).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(x => x.Environment).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.Year).IsRequired();
        builder.Property(x => x.LastNumber).IsRequired();

        builder.HasIndex(x => new { x.DocumentType, x.Environment, x.Year })
            .IsUnique()
            .HasDatabaseName("UX_BillingDocumentSequences_Type_Env_Year");
    }
}

public class SystemCacheVersionConfiguration : IEntityTypeConfiguration<SystemCacheVersion>
{
    public void Configure(EntityTypeBuilder<SystemCacheVersion> builder)
    {
        builder.ToTable("SystemCacheVersions", t =>
            t.HasCheckConstraint("CK_SystemCacheVersions_PositiveVersion", "[Version] >= 1"));
        builder.HasKey(x => x.CacheKey);
        builder.Property(x => x.CacheKey).IsRequired().HasMaxLength(64);
        builder.Property(x => x.Version).IsRequired();
        builder.Property(x => x.UpdatedAtUtc).IsRequired();
    }
}

public class WebhookEventLogConfiguration : IEntityTypeConfiguration<WebhookEventLog>
{
    public void Configure(EntityTypeBuilder<WebhookEventLog> builder)
    {
        builder.ToTable("WebhookEventLogs");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.ProviderKey).IsRequired().HasMaxLength(64);
        builder.Property(x => x.Environment).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.ExternalEventId).IsRequired().HasMaxLength(160);
        builder.Property(x => x.EventType).IsRequired().HasMaxLength(64);
        builder.Property(x => x.PayloadHash).IsRequired().HasMaxLength(64);
        builder.Property(x => x.SanitizedPayloadSummary).HasMaxLength(2000);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(x => x.ExternalTransactionId).HasMaxLength(128);
        builder.Property(x => x.ExternalOrderId).HasMaxLength(128);
        builder.Property(x => x.ErrorMessageSafe).HasMaxLength(500);
        builder.Property(x => x.ConcurrencyStamp).IsConcurrencyToken().IsRequired().HasMaxLength(64);

        builder.HasIndex(x => new { x.ProviderKey, x.Environment, x.ExternalEventId })
            .IsUnique()
            .HasDatabaseName("UX_WebhookEventLogs_Provider_Env_ExternalEventId");

        builder.HasIndex(x => x.RelatedPaymentId)
            .HasDatabaseName("IX_WebhookEventLogs_RelatedPaymentId");

        builder.HasIndex(x => x.ReceivedAtUtc)
            .HasDatabaseName("IX_WebhookEventLogs_ReceivedAtUtc");
    }
}

public class OnlinePaymentLinkConfiguration : IEntityTypeConfiguration<OnlinePaymentLink>
{
    public void Configure(EntityTypeBuilder<OnlinePaymentLink> builder)
    {
        builder.ToTable("OnlinePaymentLinks", t =>
            t.HasCheckConstraint("CK_OnlinePaymentLinks_PositiveAmount", "[Amount] > 0"));
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Environment).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.Currency).IsRequired().HasMaxLength(3).HasDefaultValue("EGP");
        builder.Property(x => x.Amount).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.Token).IsRequired().HasMaxLength(128);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.GatewayKey).HasMaxLength(64);
        builder.Property(x => x.ExternalCheckoutUrl).HasMaxLength(4000);
        builder.Property(x => x.ExternalOrderId).HasMaxLength(128);
        builder.Property(x => x.IdempotencyKey).HasMaxLength(128);
        builder.Property(x => x.RequestFingerprint).HasMaxLength(128);
        builder.Property(x => x.CreatedByUserId).HasMaxLength(450);
        builder.Property(x => x.ConcurrencyStamp).IsConcurrencyToken().IsRequired().HasMaxLength(64);

        builder.HasIndex(x => x.Token)
            .IsUnique()
            .HasDatabaseName("UX_OnlinePaymentLinks_Token");

        builder.HasIndex(x => new { x.TenantId, x.Environment, x.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("UX_OnlinePaymentLinks_Tenant_Env_IdempotencyKey")
            .HasFilter("[IdempotencyKey] IS NOT NULL");

        builder.HasIndex(x => new { x.InvoiceId, x.Status })
            .HasDatabaseName("IX_OnlinePaymentLinks_Invoice_Status");

        builder.HasIndex(x => x.RelatedPaymentId)
            .HasDatabaseName("IX_OnlinePaymentLinks_RelatedPaymentId")
            .HasFilter("[RelatedPaymentId] IS NOT NULL");

        builder.HasOne(x => x.Tenant)
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Invoice)
            .WithMany()
            .HasForeignKey(x => new { x.InvoiceId, x.TenantId, x.Environment, x.Currency })
            .HasPrincipalKey(i => new { i.Id, i.TenantId, i.Environment, i.Currency })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class TenantPaymentMethodConfiguration : IEntityTypeConfiguration<TenantPaymentMethod>
{
    public void Configure(EntityTypeBuilder<TenantPaymentMethod> builder)
    {
        builder.ToTable("TenantPaymentMethods", t =>
        {
            t.HasCheckConstraint("CK_TenantPaymentMethods_ExpMonth", "[ExpMonth] BETWEEN 1 AND 12");
            t.HasCheckConstraint("CK_TenantPaymentMethods_NotBothDefaultAndBackup", "NOT ([IsDefault] = 1 AND [IsBackup] = 1)");
        });
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Environment).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.ProviderKey).IsRequired().HasMaxLength(64);
        builder.Property(x => x.ProviderTokenReference).IsRequired().HasMaxLength(255);
        builder.Property(x => x.CardBrand).IsRequired().HasMaxLength(32);
        builder.Property(x => x.Last4).IsRequired().HasMaxLength(4);
        builder.Property(x => x.ConcurrencyStamp).IsConcurrencyToken().IsRequired().HasMaxLength(64);

        builder.HasIndex(x => new { x.ProviderKey, x.Environment, x.ProviderTokenReference })
            .IsUnique()
            .HasDatabaseName("UX_TenantPaymentMethods_Provider_Env_Token");

        builder.HasIndex(x => new { x.TenantId, x.Environment })
            .IsUnique()
            .HasFilter("[IsDefault] = 1 AND [IsActive] = 1")
            .HasDatabaseName("UX_TenantPaymentMethods_Tenant_Env_Default");

        builder.HasOne(x => x.Tenant)
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class SubscriptionBillingConsentConfiguration : IEntityTypeConfiguration<SubscriptionBillingConsent>
{
    public void Configure(EntityTypeBuilder<SubscriptionBillingConsent> builder)
    {
        builder.ToTable("SubscriptionBillingConsents");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.ConsentSource).IsRequired().HasMaxLength(64);
        builder.Property(x => x.ConsentedByUserId).HasMaxLength(450);
        builder.Property(x => x.RevokedByUserId).HasMaxLength(450);
        builder.Property(x => x.ConcurrencyStamp).IsConcurrencyToken().IsRequired().HasMaxLength(64);

        builder.HasIndex(x => x.TenantSubscriptionId)
            .HasDatabaseName("IX_SubscriptionBillingConsents_Subscription");

        builder.HasIndex(x => x.TenantSubscriptionId)
            .IsUnique()
            .HasFilter("[IsConsented] = 1")
            .HasDatabaseName("UX_SubscriptionBillingConsents_ActivePerSubscription");

        builder.HasOne(x => x.Tenant)
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.TenantSubscription)
            .WithMany()
            .HasForeignKey(x => x.TenantSubscriptionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class ScheduledPlanChangeConfiguration : IEntityTypeConfiguration<ScheduledPlanChange>
{
    public void Configure(EntityTypeBuilder<ScheduledPlanChange> builder)
    {
        builder.ToTable("ScheduledPlanChanges");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.TargetBillingCycle).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.TargetAgreedPrice).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.TargetCurrency).IsRequired().HasMaxLength(3).HasDefaultValue("EGP");
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.Reason).HasMaxLength(500);
        builder.Property(x => x.RequestedByUserId).HasMaxLength(450);
        builder.Property(x => x.ConcurrencyStamp).IsConcurrencyToken().IsRequired().HasMaxLength(64);

        builder.HasIndex(x => new { x.TenantSubscriptionId, x.Status })
            .HasDatabaseName("IX_ScheduledPlanChanges_Subscription_Status");

        builder.HasOne(x => x.Tenant)
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.TenantSubscription)
            .WithMany()
            .HasForeignKey(x => x.TenantSubscriptionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class PriceChangeNoticeConfiguration : IEntityTypeConfiguration<PriceChangeNotice>
{
    public void Configure(EntityTypeBuilder<PriceChangeNotice> builder)
    {
        builder.ToTable("PriceChangeNotices");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.CurrentAgreedPrice).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.NewAgreedPrice).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.Currency).IsRequired().HasMaxLength(3).HasDefaultValue("EGP");
        builder.Property(x => x.SentByUserId).HasMaxLength(450);
        builder.Property(x => x.Notes).HasMaxLength(500);
        builder.Property(x => x.ConcurrencyStamp).IsConcurrencyToken().IsRequired().HasMaxLength(64);

        builder.HasIndex(x => new { x.TenantSubscriptionId, x.EarliestEffectiveAtUtc })
            .HasDatabaseName("IX_PriceChangeNotices_Subscription_Effective");

        builder.HasOne(x => x.Tenant)
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.TenantSubscription)
            .WithMany()
            .HasForeignKey(x => x.TenantSubscriptionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class PaymentDisputeConfiguration : IEntityTypeConfiguration<PaymentDispute>
{
    public void Configure(EntityTypeBuilder<PaymentDispute> builder)
    {
        builder.ToTable("PaymentDisputes", t =>
        {
            t.HasCheckConstraint("CK_PaymentDisputes_PositiveAmount", "[DisputedAmount] > 0");
            t.HasCheckConstraint("CK_PaymentDisputes_NonNegativeFee", "[ChargebackFeeAmount] >= 0");
            t.HasCheckConstraint(
                "CK_PaymentDisputes_ValidOverlappingAmount",
                "[OverlappingAmount] IS NULL OR ([OverlappingAmount] > 0 AND [OverlappingAmount] <= [DisputedAmount])");
            t.HasCheckConstraint(
                "CK_PaymentDisputes_ValidAccountingEvidenceSource",
                "[AccountingEvidenceSource] IN ('None', 'ProviderSettlementReport', 'BankChargebackNotice', 'AcquirerLedgerReference')");
        });
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Environment).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.ProviderKey).IsRequired().HasMaxLength(64);
        builder.Property(x => x.ProviderDisputeId).IsRequired().HasMaxLength(160);
        builder.Property(x => x.Currency).IsRequired().HasMaxLength(3).HasDefaultValue("EGP");
        builder.Property(x => x.DisputedAmount).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.ChargebackFeeAmount).HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.ReversalAccountingMode)
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsRequired()
            .HasDefaultValue(DisputeReversalAccountingMode.Unclassified);
        builder.Property(x => x.OverlappingAmount).HasPrecision(18, 2);
        builder.Property(x => x.AccountingEvidenceSource)
            .HasConversion<string>()
            .HasMaxLength(40)
            .IsRequired()
            .HasDefaultValue(DisputeAccountingEvidenceSource.None);
        builder.Property(x => x.AccountingEvidenceReference).HasMaxLength(200);
        builder.Property(x => x.AccountingJustification).HasMaxLength(500);
        builder.Property(x => x.AccountingClassifiedByUserId).HasMaxLength(450);
        builder.Property(x => x.Reason).IsRequired().HasMaxLength(500);
        builder.Property(x => x.AdminNotes).HasMaxLength(1000);
        builder.Property(x => x.ConcurrencyStamp).IsConcurrencyToken().IsRequired().HasMaxLength(64);

        builder.HasIndex(x => new { x.ProviderKey, x.Environment, x.ProviderDisputeId })
            .IsUnique()
            .HasDatabaseName("UX_PaymentDisputes_Provider_Env_DisputeId");

        builder.HasOne(x => x.Tenant)
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Payment)
            .WithMany()
            .HasForeignKey(x => x.PaymentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class PaymentDisputeAccountingHistoryConfiguration : IEntityTypeConfiguration<PaymentDisputeAccountingHistory>
{
    public void Configure(EntityTypeBuilder<PaymentDisputeAccountingHistory> builder)
    {
        builder.ToTable("PaymentDisputeAccountingHistories", t =>
            t.HasCheckConstraint(
                "CK_PaymentDisputeAccountingHistories_ValidEvidenceSource",
                "[EvidenceSource] IN ('ProviderSettlementReport', 'BankChargebackNotice', 'AcquirerLedgerReference')"));
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Environment).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.PreviousMode).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(x => x.NewMode).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(x => x.PreviousOverlappingAmount).HasPrecision(18, 2);
        builder.Property(x => x.NewOverlappingAmount).HasPrecision(18, 2);
        builder.Property(x => x.EvidenceSource).HasConversion<string>().HasMaxLength(40).IsRequired();
        builder.Property(x => x.EvidenceReference).IsRequired().HasMaxLength(200);
        builder.Property(x => x.Justification).IsRequired().HasMaxLength(500);
        builder.Property(x => x.ActorUserId).IsRequired().HasMaxLength(450);
        builder.Property(x => x.EntitlementEvaluationOutcome).HasMaxLength(120);

        builder.HasIndex(x => new { x.DisputeId, x.RecordedAtUtc })
            .HasDatabaseName("IX_PaymentDisputeAccountingHistories_Dispute_RecordedAt");

        builder.HasOne(x => x.Dispute)
            .WithMany()
            .HasForeignKey(x => x.DisputeId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class ReconciliationRunConfiguration : IEntityTypeConfiguration<ReconciliationRun>
{
    public void Configure(EntityTypeBuilder<ReconciliationRun> builder)
    {
        builder.ToTable("ReconciliationRuns");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Environment).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.ProviderKey).IsRequired().HasMaxLength(64);
        builder.Property(x => x.TriggeredByUserId).HasMaxLength(450);

        builder.HasMany(x => x.Discrepancies)
            .WithOne(d => d.ReconciliationRun)
            .HasForeignKey(d => d.ReconciliationRunId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class ReconciliationDiscrepancyConfiguration : IEntityTypeConfiguration<ReconciliationDiscrepancy>
{
    public void Configure(EntityTypeBuilder<ReconciliationDiscrepancy> builder)
    {
        builder.ToTable("ReconciliationDiscrepancies");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Environment).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.ProviderKey).IsRequired().HasMaxLength(64);
        builder.Property(x => x.ExternalTransactionId).HasMaxLength(160);
        builder.Property(x => x.DiscrepancyType).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.ExpectedAmount).HasPrecision(18, 2);
        builder.Property(x => x.ObservedAmount).HasPrecision(18, 2);
        builder.Property(x => x.Currency).HasMaxLength(3);
        builder.Property(x => x.Summary).IsRequired().HasMaxLength(500);
        builder.Property(x => x.ResolutionNotes).HasMaxLength(1000);
        builder.Property(x => x.ResolvedByUserId).HasMaxLength(450);
        builder.Property(x => x.ConcurrencyStamp).IsConcurrencyToken().IsRequired().HasMaxLength(64);

        builder.HasIndex(x => new { x.PaymentId, x.DiscrepancyType, x.Status })
            .HasDatabaseName("IX_ReconciliationDiscrepancies_Payment_Type_Status");
    }
}

public class BillingScheduledJobConfiguration : IEntityTypeConfiguration<BillingScheduledJob>
{
    public void Configure(EntityTypeBuilder<BillingScheduledJob> builder)
    {
        builder.ToTable("BillingScheduledJobs");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.JobType).HasConversion<string>().HasMaxLength(50).IsRequired();
        builder.Property(x => x.Environment).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.IdempotencyKey).IsRequired().HasMaxLength(160);
        builder.Property(x => x.LockedByInstance).HasMaxLength(128);
        builder.Property(x => x.LastErrorSafe).HasMaxLength(500);
        builder.Property(x => x.ConcurrencyStamp).IsConcurrencyToken().IsRequired().HasMaxLength(64);

        builder.HasIndex(x => x.IdempotencyKey)
            .IsUnique()
            .HasDatabaseName("UX_BillingScheduledJobs_IdempotencyKey");

        builder.HasIndex(x => new { x.Status, x.ScheduledForUtc })
            .HasDatabaseName("IX_BillingScheduledJobs_Status_ScheduledForUtc");
    }
}
