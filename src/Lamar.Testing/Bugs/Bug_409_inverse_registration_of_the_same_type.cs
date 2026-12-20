using Shouldly;
using Xunit;

namespace Lamar.Testing.Bugs;

public class Bug_409_inverse_registration_of_the_same_type
{
    [Fact]
    public void forwarding_a_type_to_itself_does_not_recurse_forever()
    {
        // Use<D>().For<D>() used to register D as a lambda that resolved D, which was itself
        var container = new Container(x =>
        {
            x.Use<D>().Singleton().For<D>();
        });

        container.GetInstance<D>().ShouldBeSameAs(container.GetInstance<D>());
    }

    [Fact]
    public void forwarding_to_itself_and_to_an_interface_shares_one_singleton()
    {
        var container = new Container(x =>
        {
            x.Use<D>().Singleton().For<D>().For<ID>();
        });

        container.GetInstance<ID>().ShouldBeSameAs(container.GetInstance<D>());
    }

    [Fact]
    public void forwarding_a_named_type_to_itself()
    {
        var container = new Container(x =>
        {
            x.Use<D>().Named("one").For<D>().For<ID>();
        });

        container.GetInstance<D>("one").ShouldBeOfType<D>();
        container.GetInstance<ID>("one").ShouldBeOfType<D>();
    }

    public interface ID
    {
    }

    public class D : ID
    {
    }
}
