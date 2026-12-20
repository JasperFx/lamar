using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace Lamar.Testing.IoC.Acceptance;

// Lamar 17: IServiceProviderIsService answers from the registrations, as MS DI does, whatever was resolved
// before, and asking it never changes what Lamar resolves. ASP.NET Core asks it about every minimal API
// and [ApiController] parameter to decide whether to bind it from the container or the request.
// See docs/guide/migration-16-to-17.md
public class is_service_answers_follow_ms_di
{
    public interface IWidget
    {
    }

    public class AWidget : IWidget
    {
    }

    public class Plain
    {
    }

    public class UsesPlain
    {
        public UsesPlain(Plain plain)
        {
            Plain = plain;
        }

        public Plain Plain { get; }
    }

    public class UsesText
    {
        public UsesText(string text = "default")
        {
            Text = text;
        }

        public string Text { get; }
    }

    private static IServiceProviderIsService isServiceFor(IContainer container)
    {
        return container.GetInstance<IServiceProviderIsService>();
    }

    [Fact]
    public void an_unregistered_concrete_type_is_not_a_service_but_lamar_still_builds_it()
    {
        var container = Container.For(services => services.AddTransient<UsesPlain>());

        isServiceFor(container).IsService(typeof(Plain)).ShouldBeFalse();

        // Asking did not stop Lamar from building it, directly or as a dependency
        container.GetInstance<Plain>().ShouldNotBeNull();
        container.GetService(typeof(Plain)).ShouldNotBeNull();
        container.GetInstance<UsesPlain>().Plain.ShouldNotBeNull();
    }

    [Fact]
    public void resolving_an_unregistered_concrete_type_does_not_make_it_a_service()
    {
        var container = Container.For(_ => { });

        container.GetInstance<Plain>().ShouldNotBeNull();

        isServiceFor(container).IsService(typeof(Plain)).ShouldBeFalse();
    }

    [Theory]
    [InlineData(typeof(int[]))]
    [InlineData(typeof(string[]))]
    [InlineData(typeof(Plain[]))]
    [InlineData(typeof(List<int>))]
    [InlineData(typeof(IList<Plain>))]
    [InlineData(typeof(IReadOnlyList<string>))]
    [InlineData(typeof(IReadOnlyCollection<Guid>))]
    public void a_collection_of_something_that_is_not_a_service_is_not_a_service(Type collectionType)
    {
        var container = Container.For(_ => { });

        isServiceFor(container).IsService(collectionType).ShouldBeFalse();

        // and resolving it first does not change the answer
        container.GetService(collectionType);
        isServiceFor(container).IsService(collectionType).ShouldBeFalse();
    }

    [Theory]
    [InlineData(typeof(IWidget[]))]
    [InlineData(typeof(List<IWidget>))]
    [InlineData(typeof(IList<IWidget>))]
    [InlineData(typeof(IReadOnlyList<IWidget>))]
    public void a_collection_of_a_service_that_has_only_keyed_registrations_is_not_a_service(Type collectionType)
    {
        var container = Container.For(services => services.AddKeyedTransient<IWidget, AWidget>("a"));

        isServiceFor(container).IsService(collectionType).ShouldBeFalse();
    }

    [Theory]
    [InlineData(typeof(IWidget[]))]
    [InlineData(typeof(List<IWidget>))]
    [InlineData(typeof(IList<IWidget>))]
    [InlineData(typeof(IReadOnlyList<IWidget>))]
    [InlineData(typeof(IReadOnlyCollection<IWidget>))]
    [InlineData(typeof(ICollection<IWidget>))]
    public void lamar_collections_of_a_registered_service_are_services(Type collectionType)
    {
        var container = Container.For(services => services.AddTransient<IWidget, AWidget>());

        isServiceFor(container).IsService(collectionType).ShouldBeTrue();
        container.GetService(collectionType).ShouldBeAssignableTo<IEnumerable<IWidget>>().Single()
            .ShouldBeOfType<AWidget>();
    }

    [Fact]
    public void ienumerable_is_always_a_service()
    {
        var container = Container.For(_ => { });

        isServiceFor(container).IsService(typeof(IEnumerable<Plain>)).ShouldBeTrue();
        isServiceFor(container).IsService(typeof(IEnumerable<int>)).ShouldBeTrue();
    }

    [Fact]
    public void asking_about_a_simple_type_does_not_break_resolving_it_later()
    {
        var container = Container.For(services => services.AddTransient<UsesText>());

        isServiceFor(container).IsService(typeof(string)).ShouldBeFalse();

        container.GetInstance<UsesText>().Text.ShouldBe("default");
    }

    [Fact]
    public void configure_changes_the_answer()
    {
        var container = Container.For(_ => { });

        isServiceFor(container).IsService(typeof(IWidget)).ShouldBeFalse();
        isServiceFor(container).IsService(typeof(IWidget[])).ShouldBeFalse();

        container.Configure(services => services.AddTransient<IWidget, AWidget>());

        isServiceFor(container).IsService(typeof(IWidget)).ShouldBeTrue();
        isServiceFor(container).IsService(typeof(IWidget[])).ShouldBeTrue();
    }

    [Fact]
    public void a_registered_concrete_type_is_a_service()
    {
        var container = Container.For(services => services.AddTransient<Plain>());

        isServiceFor(container).IsService(typeof(Plain)).ShouldBeTrue();
        isServiceFor(container).IsService(typeof(Plain[])).ShouldBeTrue();
    }
}
