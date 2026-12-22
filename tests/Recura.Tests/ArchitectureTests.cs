using System.Reflection;

namespace Recura.Tests;

public sealed class ArchitectureTests
{
    [Fact]
    public void DomainAssemblyShouldNotReferenceInfrastructureOrWeb()
    {
        Assembly domainAssembly = typeof(Recura.Domain.AssemblyReference).Assembly;
        string[] referencedNames = domainAssembly
            .GetReferencedAssemblies()
            .Select(a => a.Name ?? string.Empty)
            .ToArray();

        Assert.DoesNotContain(referencedNames, name =>
            name.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(referencedNames, name =>
            name.StartsWith("Microsoft.AspNetCore", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(referencedNames, name =>
            name.StartsWith("Npgsql", StringComparison.OrdinalIgnoreCase));
    }
}
