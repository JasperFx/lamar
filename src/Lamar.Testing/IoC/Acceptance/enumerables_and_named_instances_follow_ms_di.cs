using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace Lamar.Testing.IoC.Acceptance;

// Lamar 17: an unkeyed IEnumerable<T> of singletons is cached as MS DI caches it, and
// GetKeyedServices<T>("name") agrees with GetKeyedService<T>("name") about Lamar named instances.
// See docs/guide/migration-16-to-17.md
public class enumerables_and_named_instances_follow_ms_di
{
    public interface IGreeter
    {
    }

    public class Hello : IGreeter
    {
    }

    public class Hola : IGreeter
    {
    }

    public class Hallo : IGreeter
    {
    }

    public class UsesGreeters
    {
        public UsesGreeters(IEnumerable<IGreeter> greeters)
        {
            Greeters = greeters;
        }

        public IEnumerable<IGreeter> Greeters { get; }
    }

    public class UsesEnglishGreeters
    {
        public UsesEnglishGreeters([FromKeyedServices("english")] IEnumerable<IGreeter> greeters)
        {
            Greeters = greeters;
        }

        public IEnumerable<IGreeter> Greeters { get; }
    }

    [Fact]
    public void ienumerable_of_singletons_is_the_same_array_every_time()
    {
        var container = Container.For(services =>
        {
            services.AddSingleton<IGreeter, Hello>();
            services.AddSingleton<IGreeter, Hola>();
        });

        var first = container.GetService<IEnumerable<IGreeter>>();
        first.Select(x => x.GetType()).ShouldBe(new[] { typeof(Hello), typeof(Hola) });

        container.GetService<IEnumerable<IGreeter>>().ShouldBeSameAs(first);
        container.GetServices<IGreeter>().ShouldBeSameAs(first);
    }

    [Fact]
    public void array_of_singletons_is_the_same_array_every_time()
    {
        var container = Container.For(services =>
        {
            services.AddSingleton<IGreeter, Hello>();
            services.AddSingleton<IGreeter, Hola>();
        });

        var first = container.GetInstance<IGreeter[]>();
        container.GetInstance<IGreeter[]>().ShouldBeSameAs(first);
    }

    [Fact]
    public void ienumerable_of_singletons_is_shared_with_nested_containers_and_dependencies()
    {
        var container = Container.For(services =>
        {
            services.AddSingleton<IGreeter, Hello>();
            services.AddSingleton<IGreeter, Hola>();
            services.AddTransient<UsesGreeters>();
        });

        var root = container.GetService<IEnumerable<IGreeter>>();

        using var nested = container.GetNestedContainer();
        nested.GetService<IEnumerable<IGreeter>>().ShouldBeSameAs(root);

        container.GetInstance<UsesGreeters>().Greeters.ShouldBeSameAs(root);
        nested.GetInstance<UsesGreeters>().Greeters.ShouldBeSameAs(root);
    }

    [Fact]
    public void ienumerable_with_any_non_singleton_is_a_new_array_every_time()
    {
        var container = Container.For(services =>
        {
            services.AddSingleton<IGreeter, Hello>();
            services.AddTransient<IGreeter, Hola>();
        });

        var first = container.GetService<IEnumerable<IGreeter>>();
        container.GetService<IEnumerable<IGreeter>>().ShouldNotBeSameAs(first);
    }

    [Fact]
    public void a_list_of_singletons_is_still_a_new_list_every_time()
    {
        // A List<T> can be changed by whoever gets it, so it is never shared
        var container = Container.For(services =>
        {
            services.AddSingleton<IGreeter, Hello>();
            services.AddSingleton<IGreeter, Hola>();
        });

        var first = container.GetInstance<List<IGreeter>>();
        container.GetInstance<List<IGreeter>>().ShouldNotBeSameAs(first);
        container.GetInstance<IList<IGreeter>>().ShouldNotBeSameAs(first);
    }

    public class GreeterCache
    {
        public GreeterCache(IEnumerable<IGreeter> greeters)
        {
            Greeters = greeters;
        }

        public IEnumerable<IGreeter> Greeters { get; }
    }

    [Fact]
    public void a_singleton_that_depends_on_ienumerable_of_singletons_shares_the_array()
    {
        var container = Container.For(services =>
        {
            services.AddSingleton<IGreeter, Hello>();
            services.AddSingleton<IGreeter, Hola>();
            services.AddSingleton<GreeterCache>();
        });

        var cache = container.GetInstance<GreeterCache>();
        container.GetService<IEnumerable<IGreeter>>().ShouldBeSameAs(cache.Greeters);
    }

    [Fact]
    public void configure_before_first_use_includes_the_new_registrations()
    {
        var container = Container.For(services => { services.AddSingleton<IGreeter, Hello>(); });

        container.Configure(services => services.AddSingleton<IGreeter, Hallo>());

        var greeters = container.GetService<IEnumerable<IGreeter>>();
        greeters.Select(x => x.GetType()).ShouldBe(new[] { typeof(Hello), typeof(Hallo) });
        container.GetService<IEnumerable<IGreeter>>().ShouldBeSameAs(greeters);
    }

    [Fact]
    public void get_keyed_services_includes_a_named_instance()
    {
        var container = Container.For(services =>
        {
            services.For<IGreeter>().Use<Hello>().Named("english").Singleton();
            services.For<IGreeter>().Add<Hola>().Named("spanish");
        });

        var english = container.GetKeyedService<IGreeter>("english");
        english.ShouldBeOfType<Hello>();

        var all = container.GetKeyedServices<IGreeter>("english").ToArray();
        all.Length.ShouldBe(1);
        all.Last().ShouldBeSameAs(english);

        container.GetKeyedServices<IGreeter>("spanish").Single().ShouldBeOfType<Hola>();
        container.GetKeyedServices<IGreeter>("german").ShouldBeEmpty();
    }

    [Fact]
    public void keyed_registrations_win_over_a_named_instance_in_both()
    {
        var container = Container.For(services =>
        {
            services.For<IGreeter>().Use<Hello>().Named("english");
            services.AddKeyedSingleton<IGreeter, Hallo>("english");
        });

        container.GetKeyedService<IGreeter>("english").ShouldBeOfType<Hallo>();
        container.GetKeyedServices<IGreeter>("english").Single().ShouldBeOfType<Hallo>();
    }

    [Fact]
    public void named_instances_are_not_in_the_any_key_enumerable()
    {
        var container = Container.For(services =>
        {
            services.For<IGreeter>().Use<Hello>().Named("english");
            services.AddKeyedSingleton<IGreeter, Hola>("spanish");
        });

        container.GetKeyedServices<IGreeter>(KeyedService.AnyKey).Single().ShouldBeOfType<Hola>();
    }

    [Fact]
    public void keyed_enumerable_dependency_includes_a_named_instance()
    {
        var container = Container.For(services =>
        {
            services.For<IGreeter>().Use<Hello>().Named("english");
            services.AddTransient<UsesEnglishGreeters>();
        });

        container.GetInstance<UsesEnglishGreeters>().Greeters.Single().ShouldBeOfType<Hello>();
    }
}
