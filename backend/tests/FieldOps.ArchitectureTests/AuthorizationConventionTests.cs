using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Assembly = System.Reflection.Assembly;

namespace FieldOps.ArchitectureTests;

public sealed class AuthorizationConventionTests
{
    private static readonly Assembly[] ApplicationAssemblies =
    [
        typeof(Program).Assembly,
        Modules.Identity.AssemblyReference.Assembly,
        Modules.Customers.AssemblyReference.Assembly,
        Modules.Operations.AssemblyReference.Assembly,
        Modules.Billing.AssemblyReference.Assembly,
    ];

    /// <summary>
    /// <c>[Authorize(Roles = ...)]</c> replaces the default policy instead of adding to it, so it would skip
    /// checks every endpoint needs (such as the temporary password check). Role checks must use named policies.
    /// </summary>
    [Fact]
    public void Controllers_DoNotAuthorizeByRolesDirectly()
    {
        var violations = ApplicationAssemblies
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => typeof(ControllerBase).IsAssignableFrom(type) && !type.IsAbstract)
            .SelectMany(controller => controller
                .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Cast<MemberInfo>()
                .Prepend(controller))
            .Where(member => member.GetCustomAttributes<AuthorizeAttribute>().Any(attribute => !string.IsNullOrEmpty(attribute.Roles)))
            .Select(member => member is Type type ? type.Name : $"{member.DeclaringType!.Name}.{member.Name}")
            .ToList();

        Assert.True(violations.Count == 0, "Use [Authorize(Policy = ...)] instead of Roles: " + string.Join(", ", violations));
    }
}
