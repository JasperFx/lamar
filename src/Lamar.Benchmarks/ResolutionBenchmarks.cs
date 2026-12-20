using System;
using System.Collections.Generic;
using BenchmarkDotNet.Attributes;
using Microsoft.Extensions.DependencyInjection;

namespace Lamar.Benchmarks;

/// <summary>
///     Resolving through IServiceProvider, the path ASP.NET Core and most libraries use. Every resolver is
///     built in the setup, so this measures steady state resolution
/// </summary>
[MemoryDiagnoser]
public class ResolutionBenchmarks
{
    private IServiceProvider _root;
    private IServiceScope _scope;
    private IServiceProvider _scoped;
    private IKeyedServiceProvider _keyedRoot;
    private IKeyedServiceProvider _keyedScoped;

    [Params(ContainerKind.MsDi, ContainerKind.Lamar)]
    public ContainerKind Container { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _root = Registrations.Build(Container);
        Registrations.WarmUp(_root);

        _scope = _root.CreateScope();
        _scoped = _scope.ServiceProvider;
        _keyedRoot = (IKeyedServiceProvider)_root;
        _keyedScoped = (IKeyedServiceProvider)_scoped;

        // The scoped services are created once per scope, so create them here
        _scoped.GetService(typeof(IScopedService));
        _keyedScoped.GetKeyedService(typeof(IKeyedThing), "c");
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _scope.Dispose();
        (_root as IDisposable)?.Dispose();
    }

    [Benchmark]
    public object Singleton() => _root.GetService(typeof(ISingletonService));

    [Benchmark]
    public object Transient() => _root.GetService(typeof(ITransientService));

    [Benchmark]
    public object Scoped() => _scoped.GetService(typeof(IScopedService));

    [Benchmark]
    public object DeepGraph() => _scoped.GetService(typeof(ComplexRoot));

    [Benchmark]
    public object Enumerable() => _scoped.GetService(typeof(IEnumerable<IHandler>));

    [Benchmark]
    public object OpenGeneric() => _scoped.GetService(typeof(IRepository<Customer>));

    [Benchmark]
    public object KeyedSingleton() => _keyedRoot.GetKeyedService(typeof(IKeyedThing), "a");

    [Benchmark]
    public object KeyedTransient() => _keyedRoot.GetKeyedService(typeof(IKeyedThing), "b");

    [Benchmark]
    public object KeyedScoped() => _keyedScoped.GetKeyedService(typeof(IKeyedThing), "c");
}
