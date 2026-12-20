using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace Lamar.Testing.IoC.Acceptance;

// Lamar 17: GetAllInstances(), GetAllInstances(Type) and QuickBuildAll() resolve exactly what an
// unkeyed IEnumerable<T> resolves, which the MS DI specification defines. Lamar 16 included keyed
// registrations. See docs/guide/migration-16-to-17.md
public class get_all_instances_matches_ienumerable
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

    public class Bonjour : IGreeter
    {
    }

    public class Hallo : IGreeter
    {
    }

    public class Ciao : IGreeter
    {
    }

    [Fact]
    public void get_all_instances_resolves_what_ienumerable_resolves()
    {
        #region sample_get_all_instances_leaves_keyed_registrations_out

        var container = Container.For(services =>
        {
            services.AddSingleton<IGreeter, Hello>();
            services.AddKeyedSingleton<IGreeter, Hola>("spanish");
            services.AddKeyedSingleton<IGreeter, Bonjour>(KeyedService.AnyKey);

            // A Lamar named instance is not keyed
            services.For<IGreeter>().Add<Hallo>().Named("german").Singleton();

            // A null key means unkeyed
            services.AddKeyedSingleton<IGreeter, Ciao>(null);
        });

        // The unkeyed registrations in registration order, the same services as IEnumerable<T>
        var unkeyed = new[] { typeof(Hello), typeof(Hallo), typeof(Ciao) };

        container.GetAllInstances<IGreeter>().Select(x => x.GetType()).ShouldBe(unkeyed);
        container.GetServices<IGreeter>().Select(x => x.GetType()).ShouldBe(unkeyed);

        // Ask for keyed registrations by key, or for all of them with KeyedService.AnyKey
        container.GetKeyedServices<IGreeter>("spanish").Single().ShouldBeOfType<Hola>();
        container.GetKeyedServices<IGreeter>(KeyedService.AnyKey).Single().ShouldBeOfType<Hola>();

        #endregion

        container.GetAllInstances(typeof(IGreeter)).Cast<IGreeter>().Select(x => x.GetType()).ShouldBe(unkeyed);
        container.QuickBuildAll<IGreeter>().Select(x => x.GetType()).ShouldBe(unkeyed);

        // The same singleton objects
        container.GetAllInstances<IGreeter>().ShouldBe(container.GetServices<IGreeter>());
        container.GetAllInstances(typeof(IGreeter)).Cast<IGreeter>().ShouldBe(container.GetServices<IGreeter>());
    }

    [Fact]
    public void a_service_type_with_only_keyed_registrations_has_nothing_to_get()
    {
        var container = Container.For(services =>
        {
            services.AddKeyedTransient<IGreeter, Hello>("english");
            services.AddKeyedTransient<IGreeter, Hola>(KeyedService.AnyKey);
            services.AddKeyedTransient<IGreeter, Bonjour>(Language.French);
        });

        container.GetAllInstances<IGreeter>().ShouldBeEmpty();
        container.GetAllInstances(typeof(IGreeter)).Cast<object>().ShouldBeEmpty();
        container.QuickBuildAll<IGreeter>().ShouldBeEmpty();
        container.GetServices<IGreeter>().ShouldBeEmpty();

        container.GetKeyedServices<IGreeter>(KeyedService.AnyKey).Select(x => x.GetType())
            .ShouldBe(new[] { typeof(Hello), typeof(Bonjour) });
    }

    public enum Language
    {
        French
    }

    [Fact]
    public void decorated_keyed_registrations_stay_out()
    {
        var container = Container.For(services =>
        {
            services.AddTransient<IGreeter, Hello>();
            services.AddKeyedTransient<IGreeter, Hola>("spanish");
            services.For<IGreeter>().DecorateAllWith<LoudGreeter>();
        });

        var all = container.GetAllInstances<IGreeter>();
        all.Single().ShouldBeOfType<LoudGreeter>().Inner.ShouldBeOfType<Hello>();
        container.GetServices<IGreeter>().Single().ShouldBeOfType<LoudGreeter>().Inner.ShouldBeOfType<Hello>();
    }

    public class LoudGreeter : IGreeter
    {
        public LoudGreeter(IGreeter inner)
        {
            Inner = inner;
        }

        public IGreeter Inner { get; }
    }

    [Fact]
    public void scoped_services_come_from_the_nested_container_as_they_do_for_ienumerable()
    {
        var container = Container.For(services =>
        {
            services.AddScoped<IGreeter, Hello>();
            services.AddKeyedScoped<IGreeter, Hola>("spanish");
            services.AddScoped<IGreeter, Hallo>();
        });

        using var nested = container.GetNestedContainer();

        var all = nested.GetAllInstances<IGreeter>();
        all.Select(x => x.GetType()).ShouldBe(new[] { typeof(Hello), typeof(Hallo) });
        all.ShouldBe(nested.GetServices<IGreeter>());

        using var other = container.GetNestedContainer();
        other.GetAllInstances<IGreeter>().First().ShouldNotBeSameAs(all.First());
    }

    [Fact]
    public void a_null_from_a_factory_is_kept_as_ienumerable_keeps_it()
    {
        var container = Container.For(services =>
        {
            services.AddTransient<IGreeter>(_ => null);
            services.AddTransient<IGreeter, Hello>();
        });

        container.GetServices<IGreeter>().Select(x => x?.GetType()).ShouldBe(new[] { null, typeof(Hello) });
        container.GetAllInstances<IGreeter>().Select(x => x?.GetType()).ShouldBe(new[] { null, typeof(Hello) });
        container.GetAllInstances(typeof(IGreeter)).Cast<IGreeter>().Select(x => x?.GetType())
            .ShouldBe(new[] { null, typeof(Hello) });
    }

    [Fact]
    public void registrations_added_by_configure_follow_the_same_rule()
    {
        var container = Container.For(services => { services.AddTransient<IGreeter, Hello>(); });

        container.GetAllInstances<IGreeter>().Single().ShouldBeOfType<Hello>();

        container.Configure(services =>
        {
            services.AddKeyedTransient<IGreeter, Hola>("spanish");
            services.AddTransient<IGreeter, Hallo>();
        });

        container.GetAllInstances<IGreeter>().Select(x => x.GetType())
            .ShouldBe(new[] { typeof(Hello), typeof(Hallo) });
        container.GetServices<IGreeter>().Select(x => x.GetType())
            .ShouldBe(new[] { typeof(Hello), typeof(Hallo) });
    }

    [Fact]
    public void ienumerable_dependencies_and_get_all_instances_agree()
    {
        var container = Container.For(services =>
        {
            services.AddSingleton<IGreeter, Hello>();
            services.AddKeyedSingleton<IGreeter, Hola>("spanish");
            services.AddSingleton<IGreeter, Hallo>();
            services.AddTransient<UsesAllGreeters>();
        });

        container.GetInstance<UsesAllGreeters>().Greeters
            .ShouldBe(container.GetAllInstances<IGreeter>());
    }

    public class UsesAllGreeters
    {
        public UsesAllGreeters(IEnumerable<IGreeter> greeters)
        {
            Greeters = greeters.ToArray();
        }

        public IGreeter[] Greeters { get; }
    }
}
