using System;
using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;

namespace Lamar.Benchmarks;

public enum ContainerKind
{
    MsDi,
    Lamar
}

/// <summary>
///     The one service collection every benchmark uses, built by either container
/// </summary>
public static class Registrations
{
    public static IServiceCollection Create()
    {
        var services = new ServiceCollection();

        services.AddSingleton<ISingletonService, SingletonService>();
        services.AddTransient<ITransientService, TransientService>();
        services.AddScoped<IScopedService, ScopedService>();

        services.AddTransient<ITransientDisposable, TransientDisposable>();
        services.AddScoped<IScopedDisposable, ScopedDisposable>();

        // A deep object graph: 20 objects, four levels deep, mixed lifetimes
        services.AddTransient<ComplexRoot>();
        services.AddTransient<IFirst, First>();
        services.AddTransient<ISecond, Second>();
        services.AddTransient<IThird, Third>();
        services.AddTransient<ISubA, SubA>();
        services.AddTransient<ISubB, SubB>();
        services.AddTransient<ISubC, SubC>();
        services.AddTransient<ILeaf1, Leaf1>();
        services.AddTransient<ILeaf2, Leaf2>();
        services.AddSingleton<ILeaf3, Leaf3>();

        // IEnumerable<T> with five registrations
        services.AddTransient<IHandler, Handler1>();
        services.AddTransient<IHandler, Handler2>();
        services.AddTransient<IHandler, Handler3>();
        services.AddTransient<IHandler, Handler4>();
        services.AddTransient<IHandler, Handler5>();

        // Open generic, closed at resolution time
        services.AddTransient(typeof(IRepository<>), typeof(Repository<>));

        // Keyed services
        services.AddKeyedSingleton<IKeyedThing, KeyedA>("a");
        services.AddKeyedTransient<IKeyedThing, KeyedB>("b");
        services.AddKeyedScoped<IKeyedThing, KeyedC>("c");

        return services;
    }

    public static IServiceProvider Build(ContainerKind kind)
    {
        var services = Create();
        return kind == ContainerKind.Lamar
            ? new Container(services)
            : services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = false });
    }

    /// <summary>
    ///     Resolves everything once, so neither container is measured compiling or planning a resolver
    /// </summary>
    public static void WarmUp(IServiceProvider root)
    {
        root.GetRequiredService<ISingletonService>();
        root.GetRequiredService<ITransientService>();
        root.GetRequiredKeyedService<IKeyedThing>("a");
        root.GetRequiredKeyedService<IKeyedThing>("b");

        using var scope = root.CreateScope();
        var sp = scope.ServiceProvider;
        sp.GetRequiredService<IScopedService>();
        sp.GetRequiredService<IScopedDisposable>();
        sp.GetRequiredService<ITransientDisposable>();
        sp.GetRequiredService<ComplexRoot>();
        sp.GetRequiredService<IEnumerable<IHandler>>();
        sp.GetRequiredService<IRepository<Customer>>();
        sp.GetRequiredKeyedService<IKeyedThing>("c");
    }
}

public interface ISingletonService;
public class SingletonService : ISingletonService;

public interface ITransientService;
public class TransientService : ITransientService;

public interface IScopedService;
public class ScopedService : IScopedService;

public interface ITransientDisposable;
public class TransientDisposable : ITransientDisposable, IDisposable
{
    public void Dispose()
    {
    }
}

public interface IScopedDisposable;
public class ScopedDisposable : IScopedDisposable, IDisposable
{
    public void Dispose()
    {
    }
}

public interface IFirst;
public interface ISecond;
public interface IThird;
public interface ISubA;
public interface ISubB;
public interface ISubC;
public interface ILeaf1;
public interface ILeaf2;
public interface ILeaf3;

public class ComplexRoot(IFirst first, ISecond second, IThird third)
{
    public IFirst First { get; } = first;
    public ISecond Second { get; } = second;
    public IThird Third { get; } = third;
}

public class First(ISubA a, ISubB b, ISingletonService singleton) : IFirst;
public class Second(ISubB b, ISubC c, IScopedService scoped) : ISecond;
public class Third(ISubA a, ISubC c, ITransientService transient) : IThird;
public class SubA(ILeaf1 one, ILeaf2 two) : ISubA;
public class SubB(ILeaf2 two, ILeaf3 three) : ISubB;
public class SubC(ILeaf1 one, ILeaf3 three) : ISubC;
public class Leaf1 : ILeaf1;
public class Leaf2 : ILeaf2;
public class Leaf3 : ILeaf3;

public interface IHandler;
public class Handler1 : IHandler;
public class Handler2 : IHandler;
public class Handler3 : IHandler;
public class Handler4 : IHandler;
public class Handler5 : IHandler;

public class Customer;
public interface IRepository<T>;
public class Repository<T>(ISingletonService singleton) : IRepository<T>;

public interface IKeyedThing;
public class KeyedA : IKeyedThing;
public class KeyedB : IKeyedThing;
public class KeyedC : IKeyedThing;
