using System.Reflection;
using FluentAssertions;
using TaxMate.Modules.Platform;
using TaxMate.Modules.UltimaBcs;
using TaxMate.Modules._Template;
using Xunit;

namespace TaxMate.Architecture.Tests;

public class ModuleDependencyTests
{
    [Fact]
    public void ReportModules_ShouldNotReferenceEachOther()
    {
        AssertNoProjectReference(typeof(UltimaBcsModuleExtensions).Assembly, "TaxMate.Modules.Platform");
        AssertNoProjectReference(typeof(PlatformModule).Assembly, "TaxMate.Modules.UltimaBcs");
        AssertNoProjectReference(typeof(SampleReportModule).Assembly, "TaxMate.Modules.UltimaBcs");
        AssertNoProjectReference(typeof(SampleReportModule).Assembly, "TaxMate.Modules.Platform");
    }

    [Fact]
    public void UltimaBcs_ShouldNotDependOnTemplate()
    {
        AssertNoProjectReference(typeof(UltimaBcsModuleExtensions).Assembly, "TaxMate.Modules._Template");
    }

    private static void AssertNoProjectReference(Assembly assembly, string forbiddenAssemblyName)
    {
        var refs = assembly.GetReferencedAssemblies().Select(a => a.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        refs.Should().NotContain(forbiddenAssemblyName,
            $"{assembly.GetName().Name} must not reference {forbiddenAssemblyName}");
    }
}
