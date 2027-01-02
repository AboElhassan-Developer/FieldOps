using System.Reflection;
using Microsoft.EntityFrameworkCore;

namespace FieldOps.IntegrationTests.Infrastructure;

/// <summary>The modules of the application, so conventions are checked for every module, including new ones.</summary>
internal static class ModuleAssemblies
{
    public static IReadOnlyList<Assembly> All { get; } =
    [
        Modules.Identity.AssemblyReference.Assembly,
        Modules.Identity.Contracts.AssemblyReference.Assembly,
        Modules.Customers.AssemblyReference.Assembly,
        Modules.Customers.Contracts.AssemblyReference.Assembly,
        Modules.Operations.AssemblyReference.Assembly,
        Modules.Operations.Contracts.AssemblyReference.Assembly,
        Modules.Billing.AssemblyReference.Assembly,
        Modules.Billing.Contracts.AssemblyReference.Assembly,
    ];

    /// <summary>Every module DbContext; each owns a schema and its migrations.</summary>
    public static IReadOnlyList<Type> DbContextTypes { get; } =
    [
        .. All.SelectMany(assembly => assembly.GetTypes())
            .Where(type => type is { IsClass: true, IsAbstract: false } && type.IsSubclassOf(typeof(DbContext)))
            .OrderBy(type => type.Name),
    ];
}
