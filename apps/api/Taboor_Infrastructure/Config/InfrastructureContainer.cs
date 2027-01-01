using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.History.Options;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Infrastructure.DB;
using Taboor_Infrastructure.Services;

namespace Taboor_Infrastructure.Config;

/// <summary>
/// Registers infrastructure services (database, identity, DbContext port) with the DI container.
/// </summary>
public static class InfrastructureContainer
{
    /// <summary>
    /// Adds the application database context and ASP.NET Core Identity to the service collection.
    /// </summary>
    /// <param name="services">The service collection to register services into.</param>
    /// <param name="configuration">The application configuration.</param>
    /// <returns>The same service collection so that registrations can be chained.</returns>
    public static IServiceCollection AddInfrastructureServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseSqlServer(configuration.GetConnectionString("DefaultConnectionString")));

        services.AddScoped<IApplicationDbContext>(sp =>
            sp.GetRequiredService<ApplicationDbContext>());

        services.AddIdentity<ApplicationUser, ApplicationRole>(options =>
        {
            options.Tokens.EmailConfirmationTokenProvider = TokenOptions.DefaultEmailProvider;
            options.Password.RequireDigit = true;
            options.Password.RequiredLength = 8;
            options.Password.RequireNonAlphanumeric = false;
            options.Password.RequireUppercase = true;
            options.Password.RequireLowercase = false;
            options.User.RequireUniqueEmail = true;

            // Lockout settings
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromHours(2);
            options.Lockout.MaxFailedAccessAttempts = 10;
            options.Lockout.AllowedForNewUsers = true;
        })
        .AddPasswordValidator<Taboor_Application.Features.Settings.Security.DynamicPasswordValidator>()
        .AddEntityFrameworkStores<ApplicationDbContext>()
        .AddDefaultTokenProviders();

        services.AddMemoryCache();
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUserService, CurrentUserService>();
        services.AddScoped<ITenantContext, TenantContext>();
        services.AddScoped<IPlatformPermissionService, PlatformPermissionService>();
        services.AddScoped<ISessionValidationService, SessionValidationService>();
        services.AddScoped<IAuditLogService, AuditLogService>();
        services.AddScoped<Taboor_Application.Features.Features.Common.IFeatureCacheService, FeatureCacheService>();

        services.AddOptions<Taboor_Application.Common.Options.TenantDefaultsOptions>()
            .Bind(configuration.GetSection(Taboor_Application.Common.Options.TenantDefaultsOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<Microsoft.Extensions.Options.IValidateOptions<Taboor_Application.Common.Options.TenantDefaultsOptions>, Taboor_Application.Common.Options.TenantDefaultsOptionsValidator>();

        services.Configure<HistoryRetentionOptions>(
            configuration.GetSection(HistoryRetentionOptions.SectionName));
        services.AddHostedService<HistoryRetentionCleanupService>();

        services.Configure<Taboor_Application.Features.Subscriptions.Options.SubscriptionLifecycleOptions>(
            configuration.GetSection(Taboor_Application.Features.Subscriptions.Options.SubscriptionLifecycleOptions.SectionName));
        services.AddHostedService<SubscriptionLifecycleBackgroundService>();
        services.AddHostedService<FeatureExpirationBackgroundService>();

        // Analytics instrumentation & centralized export services
        services.AddScoped<IAnalyticsInstrumentationService, Taboor_Infrastructure.Services.Analytics.AnalyticsInstrumentationService>();
        services.AddScoped<Taboor_Application.Features.Exports.Common.IExportFileGenerator, Taboor_Infrastructure.Services.Exports.CsvExportFileGenerator>();
        services.AddScoped<Taboor_Application.Features.Exports.Common.IExportFileGenerator, Taboor_Infrastructure.Services.Exports.ExcelExportFileGenerator>();
        services.AddScoped<Taboor_Application.Features.Exports.Common.IExportFileGenerator, Taboor_Infrastructure.Services.Exports.PdfExportFileGenerator>();
        services.AddScoped<Taboor_Application.Features.Exports.Common.IExportFileGenerator, Taboor_Infrastructure.Services.Exports.WordExportFileGenerator>();

        // Support Tickets & Centralized Notifications
        services.AddSingleton<Taboor_Application.Features.Support.Common.ISupportAttachmentStorage, Taboor_Infrastructure.Services.Support.SupportAttachmentStorage>();
        services.AddSingleton<Taboor_Application.Features.Settings.Services.IPlatformBrandingAssetStorage, Taboor_Infrastructure.Services.Settings.PlatformBrandingAssetStorage>();
        services.AddScoped<Taboor_Application.Features.Support.Common.INotificationService, Taboor_Infrastructure.Services.Notifications.NotificationService>();
        services.AddScoped<Taboor_Application.Common.Interfaces.Billing.IBillingSettingsService, Taboor_Infrastructure.Services.Billing.BillingSettingsService>();
        services.AddScoped<Taboor_Application.Common.Interfaces.Billing.IBillingDocumentNumberAllocator, Taboor_Infrastructure.Services.Billing.BillingDocumentNumberAllocator>();
        services.AddScoped<Taboor_Application.Common.Interfaces.Billing.IBillingDocumentIssuanceService, Taboor_Infrastructure.Services.Billing.BillingDocumentIssuanceService>();
        services.AddScoped<Taboor_Application.Common.Interfaces.Billing.IBillingDocumentPdfGenerator, Taboor_Infrastructure.Services.Billing.BillingDocumentPdfGenerator>();
        services.AddScoped<Taboor_Application.Common.Interfaces.Billing.IPaymentGatewayRegistry, Taboor_Infrastructure.Services.Billing.PaymentGatewayRegistry>();
        services.Configure<Taboor_Infrastructure.Services.Billing.Paymob.PaymobLocalDevelopmentOptions>(
            configuration.GetSection(Taboor_Infrastructure.Services.Billing.Paymob.PaymobLocalDevelopmentOptions.SectionName));
        services.AddScoped<Taboor_Infrastructure.Services.Billing.Paymob.IPaymobConfigurationResolver, Taboor_Infrastructure.Services.Billing.Paymob.PaymobConfigurationResolver>();
        services.AddScoped<Taboor_Application.Common.Interfaces.Billing.IPaymentGatewayProvider, Taboor_Infrastructure.Services.Billing.Paymob.PaymobPaymentGatewayProvider>();
        services.AddScoped<Taboor_Application.Common.Interfaces.Billing.IPaymentGatewayConnectionTester, Taboor_Infrastructure.Services.Billing.Paymob.PaymobPaymentGatewayProvider>();
        services.AddScoped<Taboor_Infrastructure.Services.Billing.Paymob.IPaymobWebhookProcessor, Taboor_Infrastructure.Services.Billing.Paymob.PaymobWebhookProcessor>();
        services.AddHttpClient(Taboor_Infrastructure.Services.Billing.Paymob.PaymobPaymentGatewayProvider.HttpClientName, client =>
        {
            client.BaseAddress = new Uri("https://accept.paymob.com/api/");
            client.Timeout = TimeSpan.FromSeconds(15);
        });
        services.AddScoped<Taboor_Application.Common.Interfaces.Billing.IPaymentConfirmationProcessor, Taboor_Infrastructure.Services.Billing.PaymentConfirmationProcessor>();
        services.AddSingleton<Taboor_Application.Common.Interfaces.Billing.IBillingProofStorage, Taboor_Infrastructure.Services.Billing.BillingProofStorage>();
        services.AddSingleton<Taboor_Application.Common.Interfaces.Billing.IBillingCredentialProtector, Taboor_Infrastructure.Services.Billing.DataProtectionBillingCredentialProtector>();
        services.AddHostedService<Taboor_Infrastructure.Services.Support.SupportScheduledOperationsService>();
        services.AddHostedService<Taboor_Infrastructure.Services.Settings.PlatformOperationsBackgroundService>();
        services.AddSingleton<Taboor_Infrastructure.Services.Billing.BillingAutomationBackgroundService>();
        services.AddHostedService(sp => sp.GetRequiredService<Taboor_Infrastructure.Services.Billing.BillingAutomationBackgroundService>());

        return services;
    }
}
