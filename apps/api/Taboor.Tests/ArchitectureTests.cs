using System.Reflection;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NetArchTest.Rules;
using Taboor_Application.Common.Interfaces;
using Taboor_Domain.Entities;
using Taboor_Infrastructure.DB;
using Xunit;

namespace Taboor.Tests;

public class ArchitectureTests
{
    private static readonly Assembly DomainAssembly = typeof(Tenant).Assembly;
    private static readonly Assembly ApplicationAssembly = typeof(IApplicationDbContext).Assembly;
    private static readonly Assembly InfrastructureAssembly = typeof(ApplicationDbContext).Assembly;
    private static readonly Assembly ApiAssembly = typeof(Program).Assembly;

    private static readonly HashSet<string> LegacyIdentityEntities = new(StringComparer.Ordinal)
    {
        nameof(ApplicationUser),
        nameof(ApplicationRole),
        nameof(RefreshToken),
        nameof(OtpCode)
    };

    private static void AssertSuccess(TestResult result, string ruleDescription)
    {
        var failing = result.FailingTypeNames ?? [];
        Assert.True(
            result.IsSuccessful,
            $"{ruleDescription}\nFailing types:\n - {string.Join("\n - ", failing)}");
    }

    // ── Group 1: Layer Dependency Rules ──────────────────────────────────────

    [Fact]
    public void Domain_ShouldNotDependOn_HigherLayers_MediatR_EfCore_Or_AspNetCoreMvc()
    {
        var result = Types.InAssembly(DomainAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "Taboor_Application",
                "Taboor_Infrastructure",
                "Taboor_API",
                "MediatR",
                "Microsoft.EntityFrameworkCore",
                "Microsoft.AspNetCore.Mvc")
            .GetResult();

        AssertSuccess(result, "Taboor_Domain must not depend on higher layers, MediatR, EF Core, or ASP.NET Core MVC.");
    }

    [Fact]
    public void Application_ShouldNotDependOn_Infrastructure_Api_Or_AspNetCoreMvc()
    {
        var result = Types.InAssembly(ApplicationAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "Taboor_Infrastructure",
                "Taboor_API",
                "Microsoft.AspNetCore.Mvc")
            .GetResult();

        AssertSuccess(result, "Taboor_Application must not depend on Taboor_Infrastructure, Taboor_API, or ASP.NET Core MVC.");
    }

    [Fact]
    public void Infrastructure_ShouldNotDependOn_Api()
    {
        var result = Types.InAssembly(InfrastructureAssembly)
            .ShouldNot()
            .HaveDependencyOn("Taboor_API")
            .GetResult();

        AssertSuccess(result, "Taboor_Infrastructure must not depend on Taboor_API.");
    }

    // ── Group 2: Forbidden Legacy Anti-Patterns ──────────────────────────────

    [Fact]
    public void Solution_ShouldNotContain_ForbiddenLegacyPatterns()
    {
        var allAssemblies = new[] { DomainAssembly, ApplicationAssembly, InfrastructureAssembly, ApiAssembly };
        var forbiddenTypes = allAssemblies
            .SelectMany(a => a.GetTypes())
            .Where(t =>
                !t.IsNestedPrivate &&
                (t.Name.EndsWith("Repository", StringComparison.Ordinal) ||
                 t.Name.EndsWith("UnitOfWork", StringComparison.Ordinal) ||
                 t.Name.EndsWith("Specification", StringComparison.Ordinal) ||
                 t.Name.EndsWith("SpecificationEvaluator", StringComparison.Ordinal)))
            .Select(t => t.FullName ?? t.Name)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();

        Assert.True(
            forbiddenTypes.Count == 0,
            $"Repository, UnitOfWork, and Specification patterns are forbidden.\nFailing types:\n - {string.Join("\n - ", forbiddenTypes)}");
    }

    [Fact]
    public void ApplicationHandlers_ShouldNotDependOn_ConcreteApplicationDbContext()
    {
        var result = Types.InAssembly(ApplicationAssembly)
            .ShouldNot()
            .HaveDependencyOn("Taboor_Infrastructure.DB.ApplicationDbContext")
            .GetResult();

        AssertSuccess(result, "Taboor_Application must depend on IApplicationDbContext, never concrete ApplicationDbContext.");
    }

    // ── Group 3: CQRS & Vertical Slice Conventions ───────────────────────────

    [Fact]
    public void FeatureCommandsAndQueries_ShouldImplement_MediatRRequest()
    {
        var failing = ApplicationAssembly.GetTypes()
            .Where(t =>
                t.IsClass &&
                !t.IsAbstract &&
                t.Namespace is not null &&
                t.Namespace.StartsWith("Taboor_Application.Features", StringComparison.Ordinal) &&
                (t.Name.EndsWith("Command", StringComparison.Ordinal) ||
                 t.Name.EndsWith("Query", StringComparison.Ordinal)) &&
                !typeof(IBaseRequest).IsAssignableFrom(t))
            .Select(t => t.FullName ?? t.Name)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();

        Assert.True(
            failing.Count == 0,
            $"Feature *Command and *Query types must implement MediatR IRequest/IRequest<T>.\nFailing types:\n - {string.Join("\n - ", failing)}");
    }

    [Fact]
    public void FeatureCommandAndQueryHandlers_ShouldImplement_MediatRRequestHandler()
    {
        var failing = ApplicationAssembly.GetTypes()
            .Where(t =>
                t.IsClass &&
                !t.IsAbstract &&
                t.Namespace is not null &&
                t.Namespace.StartsWith("Taboor_Application.Features", StringComparison.Ordinal) &&
                (t.Name.EndsWith("CommandHandler", StringComparison.Ordinal) ||
                 t.Name.EndsWith("QueryHandler", StringComparison.Ordinal)) &&
                !ImplementsRequestHandler(t))
            .Select(t => t.FullName ?? t.Name)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();

        Assert.True(
            failing.Count == 0,
            $"Feature *CommandHandler and *QueryHandler types must implement IRequestHandler.\nFailing types:\n - {string.Join("\n - ", failing)}");
    }

    [Fact]
    public void Validators_ShouldResideInApplication_AndEndWithValidator()
    {
        var allAssemblies = new[] { DomainAssembly, ApplicationAssembly, InfrastructureAssembly, ApiAssembly };
        var failing = allAssemblies
            .SelectMany(a => a.GetTypes())
            .Where(t =>
                t.IsClass &&
                !t.IsAbstract &&
                InheritsAbstractValidator(t) &&
                (t.Assembly != ApplicationAssembly || !t.Name.EndsWith("Validator", StringComparison.Ordinal)))
            .Select(t => t.FullName ?? t.Name)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();

        Assert.True(
            failing.Count == 0,
            $"All FluentValidation validators must reside in Taboor_Application and end with 'Validator'.\nFailing types:\n - {string.Join("\n - ", failing)}");
    }

    [Fact]
    public void MediatRHandlers_ShouldResideOnlyInApplication()
    {
        var nonApplicationAssemblies = new[] { DomainAssembly, InfrastructureAssembly, ApiAssembly };
        var failing = nonApplicationAssemblies
            .SelectMany(a => a.GetTypes())
            .Where(t => t.IsClass && !t.IsAbstract && ImplementsRequestHandler(t))
            .Select(t => t.FullName ?? t.Name)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();

        Assert.True(
            failing.Count == 0,
            $"MediatR handlers must reside only in Taboor_Application.\nFailing types:\n - {string.Join("\n - ", failing)}");
    }

    // ── Group 4: Controller Standards ────────────────────────────────────────

    [Fact]
    public void ApiControllers_ShouldInheritControllerBase_HaveApiControllerAttribute_AndEndWithController()
    {
        var controllers = ApiAssembly.GetTypes()
            .Where(t =>
                t.IsClass &&
                !t.IsAbstract &&
                t.Namespace is not null &&
                t.Namespace.StartsWith("Taboor_API.Controllers", StringComparison.Ordinal) &&
                typeof(ControllerBase).IsAssignableFrom(t))
            .ToList();

        Assert.NotEmpty(controllers);

        var failing = controllers
            .Where(t =>
                !t.Name.EndsWith("Controller", StringComparison.Ordinal) ||
                t.GetCustomAttribute<ApiControllerAttribute>() is null)
            .Select(t => t.FullName ?? t.Name)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();

        Assert.True(
            failing.Count == 0,
            $"API controllers must end with 'Controller' and carry [ApiController].\nFailing types:\n - {string.Join("\n - ", failing)}");
    }

    [Fact]
    public void ApiControllers_ShouldNotDependOn_Infrastructure_Or_EfCore()
    {
        var result = Types.InAssembly(ApiAssembly)
            .That()
            .Inherit(typeof(ControllerBase))
            .ShouldNot()
            .HaveDependencyOnAny("Taboor_Infrastructure", "Microsoft.EntityFrameworkCore")
            .GetResult();

        AssertSuccess(result, "Controllers must not depend on Taboor_Infrastructure or EF Core.");
    }

    [Fact]
    public void ApiControllers_ShouldNotDependOn_IApplicationDbContext()
    {
        var result = Types.InAssembly(ApiAssembly)
            .That()
            .Inherit(typeof(ControllerBase))
            .ShouldNot()
            .HaveDependencyOn(typeof(IApplicationDbContext).FullName!)
            .GetResult();

        AssertSuccess(result, "Controllers must not inject or depend on IApplicationDbContext directly; dispatch via ISender.");
    }

    // ── Group 5: Domain Entity Encapsulation ─────────────────────────────────

    [Fact]
    public void DomainEntities_ShouldNotExpose_PublicSetters()
    {
        var failing = GetEncapsulatedEntityCandidates()
            .SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(p => p.SetMethod is { IsPublic: true } && !IsInitOnly(p.SetMethod))
                .Select(p => $"{t.Name}.{p.Name}"))
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();

        Assert.True(
            failing.Count == 0,
            $"Domain entities must use private setters (excluding legacy Identity types).\nFailing properties:\n - {string.Join("\n - ", failing)}");
    }

    [Fact]
    public void DomainEntities_ShouldNotExpose_PublicParameterlessConstructors()
    {
        var failing = GetEncapsulatedEntityCandidates()
            .Where(t =>
            {
                var publicParameterless = t.GetConstructor(BindingFlags.Public | BindingFlags.Instance, Type.EmptyTypes);
                return publicParameterless is not null;
            })
            .Select(t => t.FullName ?? t.Name)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();

        Assert.True(
            failing.Count == 0,
            $"Domain entities must use private/protected parameterless constructors and static factory methods.\nFailing types:\n - {string.Join("\n - ", failing)}");
    }

    // ── Group 6: EF Core Migration Integrity ─────────────────────────────────

    [Fact]
    public void EfCoreModel_ShouldHaveZeroPendingModelChanges()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=localhost;Database=Taboor_ModelCheck;Trusted_Connection=True;")
            .Options;

        using var db = new ApplicationDbContext(options);
        Assert.False(
            db.Database.HasPendingModelChanges(),
            "EF Core model has pending changes without a corresponding migration.");
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static IEnumerable<Type> GetEncapsulatedEntityCandidates() =>
        DomainAssembly.GetTypes()
            .Where(t =>
                t.IsClass &&
                !t.IsAbstract &&
                !t.IsNested &&
                t.Namespace is not null &&
                t.Namespace.StartsWith("Taboor_Domain.Entities", StringComparison.Ordinal) &&
                !LegacyIdentityEntities.Contains(t.Name));

    private static bool IsInitOnly(MethodInfo setMethod) =>
        setMethod.ReturnParameter
            .GetRequiredCustomModifiers()
            .Any(m => m.FullName == "System.Runtime.CompilerServices.IsExternalInit");

    private static bool ImplementsRequestHandler(Type type) =>
        type.GetInterfaces().Any(i =>
            i.IsGenericType &&
            (i.GetGenericTypeDefinition() == typeof(IRequestHandler<,>) ||
             i.GetGenericTypeDefinition() == typeof(IRequestHandler<>)));

    private static bool InheritsAbstractValidator(Type type)
    {
        var current = type.BaseType;
        while (current is not null && current != typeof(object))
        {
            if (current.IsGenericType && current.GetGenericTypeDefinition() == typeof(AbstractValidator<>))
            {
                return true;
            }
            current = current.BaseType;
        }
        return false;
    }
}
