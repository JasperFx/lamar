using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Specification;

namespace Lamar.SpecificationTests;

/// <summary>
/// Runs the official Microsoft.Extensions.DependencyInjection specification against Lamar
/// </summary>
public class LamarDependencyInjectionSpecificationTests : DependencyInjectionSpecificationTests
{
    protected override IServiceProvider CreateServiceProvider(IServiceCollection serviceCollection)
    {
        return new Container(serviceCollection);
    }
}

/// <summary>
/// Runs the official keyed service specification against Lamar
/// </summary>
public class LamarKeyedDependencyInjectionSpecificationTests : KeyedDependencyInjectionSpecificationTests
{
    protected override IServiceProvider CreateServiceProvider(IServiceCollection collection)
    {
        return new Container(collection);
    }
}
