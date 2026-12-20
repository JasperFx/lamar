using System;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace Lamar.Testing.Bugs;

public class Bug_258_parallel_scoped_resolution_in_one_scope
{
    private static readonly Type[] ScopedTypes =
    {
        typeof(Scoped<int>), typeof(Scoped<long>), typeof(Scoped<string>), typeof(Scoped<Guid>),
        typeof(Scoped<DateTime>), typeof(Scoped<decimal>), typeof(Scoped<double>), typeof(Scoped<byte>),
        typeof(Scoped<short>), typeof(Scoped<char>), typeof(Scoped<bool>), typeof(Scoped<float>),
        typeof(Scoped<Uri>), typeof(Scoped<Type>), typeof(Scoped<object>), typeof(Scoped<TimeSpan>)
    };

    [Fact]
    public void different_scoped_services_resolved_in_parallel_in_one_scope_are_each_built_once()
    {
        // ASP.NET Core's health checks resolve different scoped services from one scope on many threads.
        // Each is built under its own lock, and the scope's cache used to be replaced with a plain
        // assignment, so one thread could drop another's entry and a scoped service was built twice
        var container = new Container(x => x.AddScoped(typeof(Scoped<>)));

        for (var attempt = 0; attempt < 200; attempt++)
        {
            using var scope = container.GetNestedContainer();

            var first = new object[ScopedTypes.Length];
            Parallel.For(0, ScopedTypes.Length, new ParallelOptions { MaxDegreeOfParallelism = ScopedTypes.Length },
                i => first[i] = scope.GetInstance(ScopedTypes[i]));

            for (var i = 0; i < ScopedTypes.Length; i++)
            {
                scope.GetInstance(ScopedTypes[i]).ShouldBeSameAs(first[i]);
            }
        }
    }

    [Fact]
    public void different_singletons_resolved_in_parallel_are_each_built_once()
    {
        // The root scope builds each singleton under that singleton's own lock, so the root cache
        // has to survive two different singletons being stored at the same moment too
        for (var attempt = 0; attempt < 50; attempt++)
        {
            using var container = new Container(x => x.AddSingleton(typeof(Scoped<>)));

            var first = new object[ScopedTypes.Length];
            Parallel.For(0, ScopedTypes.Length, new ParallelOptions { MaxDegreeOfParallelism = ScopedTypes.Length },
                i => first[i] = container.GetInstance(ScopedTypes[i]));

            for (var i = 0; i < ScopedTypes.Length; i++)
            {
                container.GetInstance(ScopedTypes[i]).ShouldBeSameAs(first[i]);
            }
        }
    }

    public class Scoped<T>
    {
    }
}
