# Get all Services by Service Type

::: warning
The functionality respects the order in which the actual instances are configured in the Container -- which is compliant with the
expected behavior inside of ASP.Net Core.  Be warned that some other IoC tools make different assumptions if you are coming from a different tool.
:::

Please see [working with Enumerable Types](/guide/ioc/working-with-enumerable-types) for a lot more information about what's going on behind the
scenes.

Once in a while you might want to get an enumerable of all the configured objects for a ServiceType.  That's done with the `GetAllInstances()` method shown below:

<!-- snippet: sample_get-all-instances -->
<a id='snippet-sample_get-all-instances'></a>
```cs
[Fact]
public void get_all_instances()
{
    var container = new Container(x =>
    {
        x.For<IWidget>().Add<AWidget>().Named("A");
        x.For<IWidget>().Add<BWidget>().Named("B");
        x.For<IWidget>().Add<CWidget>().Named("C");
    });

    container.QuickBuildAll<IWidget>()
        .Select(x => x.GetType())
        .ShouldHaveTheSameElementsAs(typeof(AWidget), typeof(BWidget), typeof(CWidget));

    container.GetAllInstances<IWidget>()
        .Select(x => x.GetType())
        .ShouldHaveTheSameElementsAs(typeof(AWidget), typeof(BWidget), typeof(CWidget));

    // or

    container.GetAllInstances(typeof(IWidget))
        .OfType<IWidget>() // returns an IEnumerable, so I'm casting here
        .Select(x => x.GetType())
        .ShouldHaveTheSameElementsAs(typeof(AWidget), typeof(BWidget), typeof(CWidget));
}
```
<sup><a href='https://github.com/JasperFx/lamar/blob/master/src/Lamar.Testing/IoC/Acceptance/get_all_instances.cs#L69-L97' title='Snippet source file'>snippet source</a> | <a href='#snippet-sample_get-all-instances' title='Start of snippet'>anchor</a></sup>
<a id='snippet-sample_get-all-instances-1'></a>
```cs
[Fact]
public void get_all_instances()
{
    var container = new Container(x =>
    {
        x.For<IWidget>().Add<AWidget>().Named("A");
        x.For<IWidget>().Add<BWidget>().Named("B");
        x.For<IWidget>().Add<CWidget>().Named("C");
    });

    container.GetAllInstances<IWidget>()
        .Select(x => x.GetType())
        .ShouldHaveTheSameElementsAs(typeof(AWidget), typeof(BWidget), typeof(CWidget));

    // or

    container.GetAllInstances(typeof(IWidget))
        .OfType<IWidget>() // returns an IEnumerable, so I'm casting here
        .Select(x => x.GetType())
        .ShouldHaveTheSameElementsAs(typeof(AWidget), typeof(BWidget), typeof(CWidget));
}
```
<sup><a href='https://github.com/JasperFx/lamar/blob/master/src/StructureMap.Testing/Examples/Resolving/SimpleScenarios.cs#L50-L73' title='Snippet source file'>snippet source</a> | <a href='#snippet-sample_get-all-instances-1' title='Start of snippet'>anchor</a></sup>
<!-- endSnippet -->

## Keyed registrations

`GetAllInstances<T>()`, `GetAllInstances(Type)` and `QuickBuildAll<T>()` return the same services as an unkeyed
`IEnumerable<T>`: the **unkeyed** registrations of `T` in registration order, as the Microsoft DI specification
defines it. Keyed registrations are left out. Lamar named instances are not keyed, so they are included.
Ask for keyed registrations with `GetKeyedServices<T>(key)`, or for all of them with
`GetKeyedServices<T>(KeyedService.AnyKey)`:

<!-- snippet: sample_get_all_instances_leaves_keyed_registrations_out -->
<a id='snippet-sample_get_all_instances_leaves_keyed_registrations_out'></a>
```cs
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
```
<sup><a href='https://github.com/JasperFx/lamar/blob/master/src/Lamar.Testing/IoC/Acceptance/get_all_instances_matches_ienumerable.cs#L42-L67' title='Snippet source file'>snippet source</a> | <a href='#snippet-sample_get_all_instances_leaves_keyed_registrations_out' title='Start of snippet'>anchor</a></sup>
<!-- endSnippet -->

Lamar 16 also returned keyed registrations here. See the [migration guide](/guide/migration-16-to-17).
