using System;
using System.Collections.Generic;
using System.Linq;
using Lamar.IoC;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace Lamar.Testing.IoC.Acceptance;

// Lamar 17 keyed service behaviour that the MS DI specification suites do not cover: Lamar's own
// API, non-string keys through Lamar's code generation, and the Lamar 16 behaviours that changed.
// See docs/guide/migration-16-to-17.md
public class keyed_services_in_lamar_17
{
    public interface IGreeter
    {
        string Greet();
    }

    public class Hello : IGreeter
    {
        public string Greet() => "hello";
    }

    public class Hola : IGreeter
    {
        public string Greet() => "hola";
    }

    public class Bonjour : IGreeter
    {
        public string Greet() => "bonjour";
    }

    public enum Language
    {
        English,
        Spanish
    }

    public class GreeterConsumer
    {
        public GreeterConsumer(IGreeter greeter)
        {
            Greeter = greeter;
        }

        public IGreeter Greeter { get; }
    }

    [Fact]
    public void a_keyed_registration_is_never_the_default_GH_424()
    {
        var container = Container.For(services =>
        {
            services.AddKeyedSingleton<IGreeter, Hola>("spanish");
            services.AddKeyedSingleton<IGreeter, Bonjour>("french");
        });

        container.TryGetInstance<IGreeter>().ShouldBeNull();
        container.GetService<IGreeter>().ShouldBeNull();
        container.IsService(typeof(IGreeter)).ShouldBeFalse();
        container.Model.For<IGreeter>().Default.ShouldBeNull();

        container.GetKeyedService<IGreeter>("spanish").ShouldBeOfType<Hola>();
    }

    [Fact]
    public void the_unkeyed_registration_is_the_default_even_when_keyed_ones_come_after_it_GH_424()
    {
        #region sample_keyed_services_are_never_the_default

        var container = Container.For(services =>
        {
            services.AddSingleton<IGreeter, Hello>();
            services.AddKeyedSingleton<IGreeter, Hola>("spanish");
            services.AddKeyedSingleton<IGreeter, Bonjour>("french");
            services.AddTransient<GreeterConsumer>();
        });

        container.GetInstance<IGreeter>().ShouldBeOfType<Hello>();
        container.GetInstance<GreeterConsumer>().Greeter.ShouldBeOfType<Hello>();

        // The unkeyed IEnumerable<T> leaves the keyed registrations out (GH-432, part 1)
        container.GetInstance<IEnumerable<IGreeter>>().Single().ShouldBeOfType<Hello>();

        // Use KeyedService.AnyKey to get every keyed registration (GH-432, part 2)
        container.GetKeyedServices<IGreeter>(KeyedService.AnyKey).Select(x => x.GetType())
            .ShouldBe(new[] { typeof(Hola), typeof(Bonjour) });

        #endregion
    }

    [Fact]
    public void enumerate_every_keyed_registration_with_AnyKey_GH_432()
    {
        var container = Container.For(services =>
        {
            services.AddKeyedSingleton<IGreeter, Hello>("english");
            services.AddKeyedSingleton<IGreeter, Hola>("spanish");
            services.AddKeyedSingleton<IGreeter, Bonjour>("french");
        });

        container.GetKeyedServices<IGreeter>(KeyedService.AnyKey)
            .Select(x => x.Greet())
            .ShouldBe(new[] { "hello", "hola", "bonjour" });

        container.GetServices<IGreeter>().ShouldBeEmpty();
    }

    [Fact]
    public void a_lamar_named_instance_answers_a_keyed_request_with_a_string_key()
    {
        var container = Container.For(services =>
        {
            services.For<IGreeter>().Add<Hola>().Named("spanish");
            services.For<IGreeter>().Use<Hello>();
        });

        container.GetKeyedService<IGreeter>("spanish").ShouldBeOfType<Hola>();
        container.GetRequiredKeyedService<IGreeter>("spanish").ShouldBeOfType<Hola>();
        container.IsKeyedService(typeof(IGreeter), "spanish").ShouldBeTrue();

        // A named instance is still an unkeyed registration
        container.GetInstance<IGreeter>().ShouldBeOfType<Hello>();
        container.GetAllInstances<IGreeter>().Count.ShouldBe(2);
    }

    [Fact]
    public void lamar_named_lookup_finds_a_keyed_registration_by_its_key_and_the_last_one_wins()
    {
        var container = Container.For(services =>
        {
            services.AddKeyedSingleton<IGreeter, Hello>("greeter");
            services.AddKeyedSingleton<IGreeter, Hola>("greeter");
        });

        container.GetInstance<IGreeter>("greeter").ShouldBeOfType<Hola>();
        container.GetKeyedService<IGreeter>("greeter").ShouldBeOfType<Hola>();
        container.GetKeyedServices<IGreeter>("greeter").Select(x => x.GetType())
            .ShouldBe(new[] { typeof(Hello), typeof(Hola) });
    }

    public class LanguageGreeter : IGreeter
    {
        public LanguageGreeter([ServiceKey] Language language)
        {
            Language = language;
        }

        public Language Language { get; }

        public string Greet() => Language.ToString();
    }

    public class Translator
    {
        public Translator(
            [FromKeyedServices(Language.English)] IGreeter english,
            [FromKeyedServices(Language.Spanish)] IGreeter spanish,
            [FromKeyedServices(Language.Spanish)] IEnumerable<IGreeter> allSpanish)
        {
            English = english;
            Spanish = spanish;
            AllSpanish = allSpanish.ToArray();
        }

        public IGreeter English { get; }
        public IGreeter Spanish { get; }
        public IGreeter[] AllSpanish { get; }
    }

    [Fact]
    public void non_string_keys_are_kept_as_the_key_object()
    {
        #region sample_keyed_services_with_object_keys

        var container = Container.For(services =>
        {
            services.AddKeyedSingleton<IGreeter, LanguageGreeter>(Language.English);
            services.AddKeyedSingleton<IGreeter, Hola>(Language.Spanish);
            services.AddKeyedSingleton<IGreeter, LanguageGreeter>(Language.Spanish);
            services.AddTransient<Translator>();
        });

        container.GetKeyedService<IGreeter>(Language.English).ShouldBeOfType<LanguageGreeter>()
            .Language.ShouldBe(Language.English);

        container.GetKeyedService<IGreeter>("English").ShouldBeNull();

        var translator = container.GetInstance<Translator>();
        translator.English.Greet().ShouldBe("English");
        translator.Spanish.Greet().ShouldBe("Spanish");
        translator.AllSpanish.Select(x => x.GetType()).ShouldBe(new[] { typeof(Hola), typeof(LanguageGreeter) });

        container.IsKeyedService(typeof(IGreeter), Language.Spanish).ShouldBeTrue();
        container.IsKeyedService(typeof(IGreeter), "Spanish").ShouldBeFalse();

        #endregion
    }

    public class IntKeyed : IGreeter
    {
        public IntKeyed([ServiceKey] int id)
        {
            Id = id;
        }

        public int Id { get; }

        public string Greet() => Id.ToString();
    }

    [Fact]
    public void an_AnyKey_registration_is_built_for_each_requested_key_and_passes_container_validation()
    {
        #region sample_keyed_services_with_any_key

        var container = Container.For(services =>
        {
            services.AddKeyedSingleton<IGreeter, IntKeyed>(KeyedService.AnyKey);
        });

        container.AssertConfigurationIsValid();

        var five = container.GetKeyedService<IGreeter>(5).ShouldBeOfType<IntKeyed>();
        five.Id.ShouldBe(5);
        container.GetKeyedService<IGreeter>(5).ShouldBeSameAs(five);
        container.GetKeyedService<IGreeter>(6).ShouldBeOfType<IntKeyed>().Id.ShouldBe(6);

        // The key does not fit the [ServiceKey] parameter
        Should.Throw<InvalidOperationException>(() => container.GetKeyedService<IGreeter>("five"));

        // AnyKey registrations are not services by themselves
        container.GetAllInstances<IGreeter>().ShouldBeEmpty();
        container.GetKeyedServices<IGreeter>(KeyedService.AnyKey).ShouldBeEmpty();

        #endregion
    }

    public interface IWrapped
    {
    }

    public class Inner : IWrapped
    {
    }

    public class Decorated : IWrapped
    {
        public Decorated(IWrapped inner)
        {
            Inner = inner;
        }

        public IWrapped Inner { get; }
    }

    [Fact]
    public void a_decorated_keyed_registration_stays_keyed()
    {
        var container = Container.For(services =>
        {
            services.AddKeyedSingleton<IWrapped, Inner>("key");
            services.For<IWrapped>().DecorateAllWith<Decorated>();
        });

        container.TryGetInstance<IWrapped>().ShouldBeNull();
        container.GetKeyedService<IWrapped>("key").ShouldBeOfType<Decorated>().Inner.ShouldBeOfType<Inner>();
    }

    [Fact]
    public void configure_after_a_keyed_lookup_sees_the_new_registration()
    {
        var container = Container.For(services =>
        {
            services.AddKeyedSingleton<IGreeter, Hello>("english");
        });

        container.GetKeyedService<IGreeter>("spanish").ShouldBeNull();

        container.Configure(services => services.AddKeyedSingleton<IGreeter, Hola>("spanish"));

        container.GetKeyedService<IGreeter>("spanish").ShouldBeOfType<Hola>();
        container.GetKeyedServices<IGreeter>(KeyedService.AnyKey).Count().ShouldBe(2);
    }

    public class NeedsKeyedGreeter
    {
        public NeedsKeyedGreeter([FromKeyedServices("spanish")] IGreeter greeter)
        {
            Greeter = greeter;
        }

        public IGreeter Greeter { get; }
    }

    [Fact]
    public void an_unregistered_concrete_type_with_keyed_dependencies_is_not_built_on_the_fly()
    {
        var container = Container.For(services =>
        {
            services.AddKeyedSingleton<IGreeter, Hola>("spanish");
        });

        container.GetService<NeedsKeyedGreeter>().ShouldBeNull();

        var registered = Container.For(services =>
        {
            services.AddKeyedSingleton<IGreeter, Hola>("spanish");
            services.AddTransient<NeedsKeyedGreeter>();
        });

        registered.GetInstance<NeedsKeyedGreeter>().Greeter.ShouldBeOfType<Hola>();
    }

    [Fact]
    public void a_missing_keyed_dependency_does_not_fall_back_to_the_unkeyed_service()
    {
        var container = Container.For(services =>
        {
            services.AddSingleton<IGreeter, Hello>();
            services.AddTransient<NeedsKeyedGreeter>();
        });

        // Lamar's own API throws LamarException, which is now an InvalidOperationException
        Should.Throw<LamarException>(() => container.GetInstance<NeedsKeyedGreeter>());

        // The MS DI facing API throws exactly InvalidOperationException, with Lamar's exception inside
        var ex = Should.Throw<InvalidOperationException>(() => container.GetService<NeedsKeyedGreeter>());
        ex.GetType().ShouldBe(typeof(InvalidOperationException));
        ex.InnerException.ShouldBeAssignableTo<LamarException>();
    }

    [Fact]
    public void missing_required_keyed_service_throws_invalid_operation_exception()
    {
        var container = Container.Empty();

        var ex = Should.Throw<InvalidOperationException>(() =>
            container.GetRequiredKeyedService<IGreeter>(Language.English));
        ex.Message.ShouldContain(typeof(Language).FullName);

        Should.Throw<InvalidOperationException>(() => container.GetKeyedService<IGreeter>(KeyedService.AnyKey));
    }

    public class Tracked : IDisposable
    {
        private readonly List<object> _disposed;

        public Tracked(List<object> disposed)
        {
            _disposed = disposed;
        }

        public void Dispose()
        {
            _disposed.Add(this);
        }
    }

    public class TrackedA : Tracked
    {
        public TrackedA(List<object> disposed) : base(disposed)
        {
        }
    }

    public class TrackedB : Tracked
    {
        public TrackedB(List<object> disposed, TrackedA a) : base(disposed)
        {
        }
    }

    [Fact]
    public void a_scope_disposes_in_reverse_order_of_creation()
    {
        var disposed = new List<object>();
        var container = Container.For(services =>
        {
            services.AddSingleton(disposed);
            services.AddScoped<TrackedA>();
            services.AddScoped<TrackedB>();
        });

        object a, b;
        using (var scope = container.GetNestedContainer())
        {
            b = scope.GetInstance<TrackedB>();
            a = scope.GetInstance<TrackedA>();
        }

        disposed.ShouldBe(new[] { b, a });
    }

    public struct Money
    {
        public Money()
        {
            Amount = 100;
        }

        public decimal Amount { get; }
    }

    public class Account
    {
        public Account(Money balance = default, int limit = 5)
        {
            Balance = balance;
            Limit = limit;
        }

        public Money Balance { get; }
        public int Limit { get; }
    }

    [Fact]
    public void value_types_are_not_built_on_the_fly()
    {
        var container = Container.Empty();

        container.GetService(typeof(Money)).ShouldBeNull();
        container.IsService(typeof(Money)).ShouldBeFalse();

        var account = container.GetInstance<Account>();
        account.Balance.Amount.ShouldBe(0);
        account.Limit.ShouldBe(5);
    }

    [Fact]
    public void a_registered_value_type_resolves()
    {
        var container = Container.For(services =>
        {
            services.AddTransient(typeof(Money));
            services.AddTransient<Account>();
        });

        container.GetInstance<Money>().Amount.ShouldBe(100);
        container.GetInstance<Account>().Balance.Amount.ShouldBe(100);
    }
}
