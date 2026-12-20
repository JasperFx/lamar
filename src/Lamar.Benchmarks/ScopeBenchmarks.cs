using System;
using System.Threading.Tasks;
using BenchmarkDotNet.Attributes;
using Microsoft.Extensions.DependencyInjection;

namespace Lamar.Benchmarks;

/// <summary>
///     Creating and disposing scopes, the per request work of an ASP.NET Core application
/// </summary>
[MemoryDiagnoser]
public class ScopeBenchmarks
{
    private const int ParallelWorkers = 8;
    private const int RequestsPerWorker = 250;

    private IServiceProvider _root;
    private IServiceScopeFactory _scopes;

    [Params(ContainerKind.MsDi, ContainerKind.Lamar)]
    public ContainerKind Container { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _root = Registrations.Build(Container);
        Registrations.WarmUp(_root);
        _scopes = _root.GetRequiredService<IServiceScopeFactory>();
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        (_root as IDisposable)?.Dispose();
    }

    /// <summary>
    ///     An empty scope: create it and dispose it
    /// </summary>
    [Benchmark]
    public void CreateAndDisposeScope()
    {
        using var scope = _scopes.CreateScope();
    }

    /// <summary>
    ///     One request: a scope that resolves two scoped services (one disposable), two disposable
    ///     transients and the deep object graph, then is disposed
    /// </summary>
    [Benchmark]
    public object Request()
    {
        return request(_scopes);
    }

    /// <summary>
    ///     The same request on eight threads at once, reported per request
    /// </summary>
    [Benchmark(OperationsPerInvoke = ParallelWorkers * RequestsPerWorker)]
    public void ParallelRequests()
    {
        Parallel.For(0, ParallelWorkers, new ParallelOptions { MaxDegreeOfParallelism = ParallelWorkers }, _ =>
        {
            for (var i = 0; i < RequestsPerWorker; i++)
            {
                request(_scopes);
            }
        });
    }

    private static object request(IServiceScopeFactory scopes)
    {
        using var scope = scopes.CreateScope();
        var services = scope.ServiceProvider;

        services.GetService(typeof(IScopedService));
        services.GetService(typeof(IScopedDisposable));
        services.GetService(typeof(ITransientDisposable));
        services.GetService(typeof(ITransientDisposable));

        return services.GetService(typeof(ComplexRoot));
    }
}
