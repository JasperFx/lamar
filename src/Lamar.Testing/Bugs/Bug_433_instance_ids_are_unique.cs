using System;
using System.Collections.Generic;
using System.Linq;
using Lamar.IoC.Instances;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace Lamar.Testing.Bugs;

public class Bug_433_instance_ids_are_unique
{
    private static Type[] manyTypes()
    {
        return typeof(string).Assembly.GetExportedTypes()
            .Where(x => x.IsClass && !x.IsAbstract && !x.IsGenericTypeDefinition && !x.IsByRefLike)
            .Take(1000)
            .ToArray();
    }

    [Fact]
    public void every_service_type_and_name_gets_its_own_id()
    {
        var ids = new HashSet<int>();

        foreach (var type in manyTypes())
        {
            ids.Add(Instance.HashCode(type)).ShouldBeTrue();
            ids.Add(Instance.HashCode(type, "other")).ShouldBeTrue();
            ids.Add(Instance.HashCode(typeof(IOpenGenericThing<>).MakeGenericType(type))).ShouldBeTrue();
        }
    }

    [Fact]
    public void the_same_service_type_and_name_always_get_the_same_id()
    {
        Instance.HashCode(typeof(IThing), "red").ShouldBe(Instance.HashCode(typeof(IThing), "red"));
        Instance.HashCode(typeof(IThing)).ShouldBe(Instance.HashCode(typeof(IThing), "default"));

        var one = new ConstructorInstance(typeof(IThing), typeof(Thing), ServiceLifetime.Singleton).Named("red");
        var two = new ConstructorInstance(typeof(IThing), typeof(Thing), ServiceLifetime.Singleton).Named("red");

        one.Hash.ShouldBe(two.Hash);
        one.GetHashCode().ShouldBe(two.GetHashCode());
    }

    [Fact]
    public void closed_generics_built_at_runtime_never_share_a_cached_object()
    {
        // The closed generic instances below are created by Lamar at resolution time, so the registry
        // never sees them. In Lamar 16 two of them could get the same 32-bit hash and so the same slot
        // in the object cache, and the second one resolved was then given the first one's object
        var container = new Container(x =>
        {
            x.AddSingleton(typeof(IOpenGenericThing<>), typeof(OpenGenericThing<>));
            x.AddScoped(typeof(IScopedGenericThing<>), typeof(ScopedGenericThing<>));
        });

        var types = manyTypes();

        using var nested = container.GetNestedContainer();

        foreach (var type in types)
        {
            var singletonType = typeof(IOpenGenericThing<>).MakeGenericType(type);
            container.GetInstance(singletonType).ShouldBeOfType(typeof(OpenGenericThing<>).MakeGenericType(type));

            var scopedType = typeof(IScopedGenericThing<>).MakeGenericType(type);
            nested.GetInstance(scopedType).ShouldBeOfType(typeof(ScopedGenericThing<>).MakeGenericType(type));
        }

        // And again, now served from the cache
        foreach (var type in types)
        {
            var singletonType = typeof(IOpenGenericThing<>).MakeGenericType(type);
            container.GetInstance(singletonType).ShouldBeSameAs(container.GetInstance(singletonType));

            var scopedType = typeof(IScopedGenericThing<>).MakeGenericType(type);
            nested.GetInstance(scopedType).ShouldBeOfType(typeof(ScopedGenericThing<>).MakeGenericType(type));
        }
    }

    public interface IOpenGenericThing<T>
    {
    }

    public class OpenGenericThing<T> : IOpenGenericThing<T>
    {
    }

    public interface IScopedGenericThing<T>
    {
    }

    public class ScopedGenericThing<T> : IScopedGenericThing<T>
    {
    }

    public interface IThing
    {
    }

    public class Thing : IThing
    {
    }
}
