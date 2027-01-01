using FluentValidation;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Taboor_Application.Common.Behaviors;
using Taboor_Application.Features.Features.Common;
using Taboor_Application.Features.Features.Registry;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.Settings.Registry;
using Taboor_Application.Features.Settings.Services;
using Taboor_Application.Features.Settings.Validation;
using Taboor_Application.Services;

namespace Taboor_Application.Config
{
    public static class ServiceContainer
    {
        public static IServiceCollection AddApplicationServices(
            this IServiceCollection services)
        {
            var applicationAssembly = typeof(ServiceContainer).Assembly;

            // Register MediatR and Pipeline Behaviors
            services.AddMediatR(cfg =>
            {
                cfg.RegisterServicesFromAssembly(applicationAssembly);
                cfg.AddBehavior(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
            });

            // Register all FluentValidation validators found in Taboor_Application
            services.AddValidatorsFromAssembly(applicationAssembly);

            // Auto-register all application services matching their interfaces (Scoped)
            services.Scan(scan => scan
                .FromAssembliesOf(typeof(TokenService))
                .AddClasses(classes => classes.InNamespaces("Taboor_Application.Services"))
                .AsImplementedInterfaces()
                .WithScopedLifetime());

            // History registry & localization
            services.AddSingleton<IHistoryEventRegistry>(HistoryEventRegistry.Default);
            services.AddScoped<IHistoryLocalizer, HistoryLocalizer>();

            // Feature registry, localization & resolution
            services.AddSingleton<IFeatureRegistry>(FeatureRegistry.Default);
            services.AddScoped<IFeatureLocalizer, FeatureLocalizer>();
            services.AddScoped<IFeatureResolutionService, FeatureResolutionService>();

            // Reports & Exports
            services.AddScoped<Taboor_Application.Features.Reports.Common.IReportLocalizer, Taboor_Application.Features.Reports.Common.ReportLocalizer>();
            services.Scan(scan => scan
                .FromAssemblies(applicationAssembly)
                .AddClasses(classes => classes.AssignableTo<Taboor_Application.Features.Exports.Common.IExportDatasetProvider>())
                .AsImplementedInterfaces()
                .WithScopedLifetime());

            // Platform Settings Infrastructure (Phase 10)
            services.AddSingleton<IPlatformSettingsRegistry>(PlatformSettingsRegistry.Default);
            services.AddSingleton<IPlatformSettingsCache, PlatformSettingsCache>();
            services.AddScoped<IPlatformSettingValidator, PlatformSettingValidator>();
            services.AddScoped<Taboor_Application.Features.Settings.Authentication.IAuthenticationPolicyService, Taboor_Application.Features.Settings.Authentication.AuthenticationPolicyService>();
            services.AddScoped<Taboor_Application.Features.Settings.Security.IDynamicPasswordPolicyService, Taboor_Application.Features.Settings.Security.DynamicPasswordValidator>();
            services.AddScoped<Taboor_Application.Features.Settings.Security.ISecurityRuntimeService, Taboor_Application.Features.Settings.Security.SecurityRuntimeService>();
            services.AddScoped<Taboor_Application.Features.Settings.Email.IEmailTemplateEngine, Taboor_Application.Features.Settings.Email.EmailTemplateEngine>();
            services.AddScoped<Taboor_Application.Features.Settings.Email.IEmailManagementService, Taboor_Application.Features.Settings.Email.EmailManagementService>();
            services.AddScoped<Taboor_Application.Features.Settings.Notifications.INotificationPolicyService, Taboor_Application.Features.Settings.Notifications.NotificationPolicyService>();
            services.AddScoped<Taboor_Application.Features.Settings.Announcements.IAnnouncementService, Taboor_Application.Features.Settings.Announcements.AnnouncementService>();
            services.AddScoped<Taboor_Application.Features.Settings.Maintenance.IMaintenanceRuntimeService, Taboor_Application.Features.Settings.Maintenance.MaintenanceRuntimeService>();
            services.AddScoped<Taboor_Application.Features.Settings.Legal.ILegalDocumentsService, Taboor_Application.Features.Settings.Legal.LegalDocumentsService>();
            services.AddSingleton<Taboor_Application.Features.Settings.SystemHealth.SystemHealthTelemetry>();
            services.AddScoped<Taboor_Application.Features.Settings.SystemHealth.ISystemHealthService, Taboor_Application.Features.Settings.SystemHealth.SystemHealthService>();
            services.AddScoped<Taboor_Application.Features.Settings.MobileApp.IMobileAppPolicyService, Taboor_Application.Features.Settings.MobileApp.MobileAppPolicyService>();
            services.AddScoped<IPlatformSettingsService, PlatformSettingsService>();

            return services;
        }
    }
}
