using System.Linq;
using Shouldly;
using Xunit;

namespace Lamar.Testing.Bugs;

public class Bug_224_and_343_reregistering_a_name_overrides_it
{
    #region sample_reregistering_a_named_instance

    [Fact]
    public void the_last_registration_of_a_name_wins()
    {
        var container = new Container(x =>
        {
            x.For<IWidget>().Use<RedWidget>().Named("A");
            x.For<IWidget>().Use<BlueWidget>().Named("A");
        });

        // A lookup by name finds the last registration with that name
        container.GetInstance<IWidget>("A").ShouldBeOfType<BlueWidget>();

        // The earlier registration is still there, under a new name, just as
        // an overridden default is still part of IEnumerable<T>
        container.GetAllInstances<IWidget>().Select(x => x.GetType())
            .ShouldBe(new[] { typeof(RedWidget), typeof(BlueWidget) });
    }

    #endregion

    [Fact]
    public void the_last_registry_to_register_a_name_wins()
    {
        var container = new Container(x =>
        {
            x.IncludeRegistry<RedRegistry>();
            x.IncludeRegistry<BlueRegistry>();
        });

        container.GetInstance<IWidget>("A").ShouldBeOfType<BlueWidget>();
        container.GetInstance<IWidget>("A1").ShouldBeOfType<RedWidget>();
    }

    [Fact]
    public void a_decorated_named_instance_keeps_its_name()
    {
        var container = new Container(x =>
        {
            x.For<IWidget>().Use<RedWidget>().Named("A");
            x.For<IWidget>().Use<BlueWidget>().Named("A");
            x.For<IWidget>().DecorateAllWith<WidgetDecorator>();
        });

        container.GetInstance<IWidget>("A").ShouldBeOfType<WidgetDecorator>()
            .Inner.ShouldBeOfType<BlueWidget>();
    }

    [Fact]
    public void a_referenced_named_instance_can_be_overridden()
    {
        // #343: overriding a name that a constructor argument refers to used to break the reference
        var container = new Container(x =>
        {
            x.For<IWidget>().Use<RedWidget>().Named("A");
            x.For<WidgetHolder>().Use<WidgetHolder>().Ctor<IWidget>().IsNamedInstance("A");

            // An override, as in OverrideServices()
            x.For<IWidget>().Use<BlueWidget>().Named("A");
        });

        container.GetInstance<WidgetHolder>().Widget.ShouldBeOfType<BlueWidget>();
    }

    [Fact]
    public void a_name_added_by_configure_overrides_the_earlier_one()
    {
        var container = new Container(x =>
        {
            x.For<IWidget>().Use<RedWidget>().Named("A").Singleton();
        });

        var red = container.GetInstance<IWidget>("A");
        red.ShouldBeOfType<RedWidget>();

        var more = new ServiceRegistry();
        more.For<IWidget>().Use<BlueWidget>().Named("A").Singleton();
        container.Configure(more);

        // The new registration must not be handed the singleton built for the old one
        container.GetInstance<IWidget>("A").ShouldBeOfType<BlueWidget>();
    }

    [Fact]
    public void registrations_named_by_lamar_are_still_all_renamed()
    {
        var container = new Container(x =>
        {
            x.For<IWidget>().Use<RedWidget>().Singleton();
            x.For<IWidget>().Use<RedWidget>();
        });

        container.GetInstance<IWidget>().ShouldNotBeSameAs(container.GetInstance<IWidget>());
        container.Model.For<IWidget>().Instances.Select(x => x.Name).ShouldBe(new[] { "redWidget1", "redWidget2" });
    }

    [Fact]
    public void renaming_never_collides_with_another_name()
    {
        var container = new Container(x =>
        {
            x.For<IWidget>().Use<GreenWidget>().Named("A1");
            x.For<IWidget>().Use<RedWidget>().Named("A");
            x.For<IWidget>().Use<BlueWidget>().Named("A");
        });

        container.GetInstance<IWidget>("A1").ShouldBeOfType<GreenWidget>();
        container.GetInstance<IWidget>("A").ShouldBeOfType<BlueWidget>();
        container.GetInstance<IWidget>("A2").ShouldBeOfType<RedWidget>();
    }

    public class RedRegistry : ServiceRegistry
    {
        public RedRegistry()
        {
            For<IWidget>().Use<RedWidget>().Named("A");
        }
    }

    public class BlueRegistry : ServiceRegistry
    {
        public BlueRegistry()
        {
            For<IWidget>().Use<BlueWidget>().Named("A");
        }
    }

    public class WidgetDecorator : IWidget
    {
        public WidgetDecorator(IWidget inner)
        {
            Inner = inner;
        }

        public IWidget Inner { get; }
    }

    public interface IWidget
    {
    }

    public class RedWidget : IWidget
    {
    }

    public class BlueWidget : IWidget
    {
    }

    public class GreenWidget : IWidget
    {
    }

    public class WidgetHolder
    {
        public WidgetHolder(IWidget widget)
        {
            Widget = widget;
        }

        public IWidget Widget { get; }
    }
}
