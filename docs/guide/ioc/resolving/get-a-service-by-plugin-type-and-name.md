# Get a Service by Service Type and Name

You can also request a named configuration for a given service type by using the overloads of `IContainer.GetInstance()` that take in a name like this:

<!-- snippet: sample_GetInstance-by-name -->
<a id='snippet-sample_getinstance-by-name'></a>
```cs
[Fact]
public void get_a_named_instance()
{
    var container = new Container(x =>
    {
        x.For<IWidget>().Add<AWidget>().Named("A");
        x.For<IWidget>().Add<BWidget>().Named("B");
        x.For<IWidget>().Add<CWidget>().Named("C");
    });

    container.GetInstance<IWidget>("A").ShouldBeOfType<AWidget>();
    container.GetInstance<IWidget>("B").ShouldBeOfType<BWidget>();
    container.GetInstance<IWidget>("C").ShouldBeOfType<CWidget>();

    // or

    container.GetInstance(typeof(IWidget), "A").ShouldBeOfType<AWidget>();
    container.GetInstance(typeof(IWidget), "B").ShouldBeOfType<BWidget>();
    container.GetInstance(typeof(IWidget), "C").ShouldBeOfType<CWidget>();
}
```
<sup><a href='https://github.com/JasperFx/lamar/blob/master/src/Lamar.Testing/IoC/Acceptance/get_all_instances.cs#L44-L67' title='Snippet source file'>snippet source</a> | <a href='#snippet-sample_getinstance-by-name' title='Start of snippet'>anchor</a></sup>
<a id='snippet-sample_getinstance-by-name-1'></a>
```cs
[Fact]
public void get_a_named_instance()
{
    var container = new Container(x =>
    {
        x.For<IWidget>().Add<AWidget>().Named("A");
        x.For<IWidget>().Add<BWidget>().Named("B");
        x.For<IWidget>().Add<CWidget>().Named("C");
    });

    container.GetInstance<IWidget>("A").ShouldBeOfType<AWidget>();
    container.GetInstance<IWidget>("B").ShouldBeOfType<BWidget>();
    container.GetInstance<IWidget>("C").ShouldBeOfType<CWidget>();

    // or

    container.GetInstance(typeof(IWidget), "A").ShouldBeOfType<AWidget>();
    container.GetInstance(typeof(IWidget), "B").ShouldBeOfType<BWidget>();
    container.GetInstance(typeof(IWidget), "C").ShouldBeOfType<CWidget>();
}
```
<sup><a href='https://github.com/JasperFx/lamar/blob/master/src/StructureMap.Testing/Examples/Resolving/SimpleScenarios.cs#L26-L48' title='Snippet source file'>snippet source</a> | <a href='#snippet-sample_getinstance-by-name-1' title='Start of snippet'>anchor</a></sup>
<!-- endSnippet -->

## .NET Core Keyed Services

While Lamar (and StructureMap before that) has supported the idea of named service registrations in production applications since 2004 (!),
.NET finally discovered this usage in .NET 8. Lamar 12.1.0 introduces native support for [keyed services](https://weblogs.asp.net/ricardoperes/net-8-dependency-injection-changes-keyed-services) according to the new .NET standard as shown below:

<!-- snippet: sample_adding_keyed_services -->
<a id='snippet-sample_adding_keyed_services'></a>
```cs
var container = Container.For(services =>
{
    
    services.AddKeyedSingleton<IWidget, AWidget>("one");
    services.AddKeyedScoped<IWidget>("two", (_, _) => new BWidget());
    services.AddKeyedSingleton<IWidget>("three", new CWidget());

    services.AddKeyedSingleton<CWidget>("C1");
    services.AddKeyedSingleton<CWidget>("C2");
    services.AddKeyedSingleton<CWidget>("C3");
});

container.GetInstance<IWidget>("one").ShouldBeOfType<AWidget>();
container.GetKeyedService<IWidget>("one").ShouldBeOfType<AWidget>();

container.GetInstance<IWidget>("two").ShouldBeOfType<BWidget>();
container.GetKeyedService<IWidget>("two").ShouldBeOfType<BWidget>();

container.GetInstance<IWidget>("three").ShouldBeOfType<CWidget>();
container.GetKeyedService<IWidget>("three").ShouldBeOfType<CWidget>();

container.GetInstance<CWidget>("C1").ShouldBeOfType<CWidget>();
container.GetKeyedService<CWidget>("C2").ShouldBeOfType<CWidget>();

container.GetKeyedService<CWidget>("C2")
    .ShouldBeSameAs(container.GetKeyedService<CWidget>("C2"));

container.GetKeyedService<CWidget>("C2")
    .ShouldNotBeSameAs(container.GetKeyedService<CWidget>("C3"));
```
<sup><a href='https://github.com/JasperFx/lamar/blob/master/src/Lamar.Testing/IoC/Acceptance/IKeyedServiceProvider_compliance.cs#L15-L47' title='Snippet source file'>snippet source</a> | <a href='#snippet-sample_adding_keyed_services' title='Start of snippet'>anchor</a></sup>
<!-- endSnippet -->

### Keyed service rules

As of Lamar 17, keyed services follow the Microsoft DI rules exactly, and Lamar passes Microsoft's keyed
specification tests. See the [migration guide](/guide/migration-16-to-17) for what changed from Lamar 16.

* A keyed registration is never the default of its service type, and it is not part of the unkeyed
  `IEnumerable<T>`. The default is the last **unkeyed** registration.
* A null key means unkeyed.
* Repeating a key keeps every registration. A single resolution gets the last one, and
  `GetKeyedServices<T>(key)` gets all of them in registration order.

<!-- snippet: sample_keyed_services_are_never_the_default -->
<a id='snippet-sample_keyed_services_are_never_the_default'></a>
```cs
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
```
<sup><a href='https://github.com/JasperFx/lamar/blob/master/src/Lamar.Testing/IoC/Acceptance/keyed_services_in_lamar_17.cs#L72-L92' title='Snippet source file'>snippet source</a> | <a href='#snippet-sample_keyed_services_are_never_the_default' title='Start of snippet'>anchor</a></sup>
<!-- endSnippet -->

Keys are objects compared with `Equals()`, not strings, so enums, numbers and your own key types work.
A `[ServiceKey]` constructor parameter receives the key, and `[FromKeyedServices]` works on constructor
parameters, including `IEnumerable<T>`. `[FromKeyedServices]` with no key uses the key of the service
being built, and `[FromKeyedServices(null)]` asks for the unkeyed service:

<!-- snippet: sample_keyed_services_with_object_keys -->
<a id='snippet-sample_keyed_services_with_object_keys'></a>
```cs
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
```
<sup><a href='https://github.com/JasperFx/lamar/blob/master/src/Lamar.Testing/IoC/Acceptance/keyed_services_in_lamar_17.cs#L177-L200' title='Snippet source file'>snippet source</a> | <a href='#snippet-sample_keyed_services_with_object_keys' title='Start of snippet'>anchor</a></sup>
<!-- endSnippet -->

A registration keyed with `KeyedService.AnyKey` answers any key that has no registration of its own.
Lamar builds it once per requested key, and the factory or the `[ServiceKey]` parameter gets that key:

<!-- snippet: sample_keyed_services_with_any_key -->
<a id='snippet-sample_keyed_services_with_any_key'></a>
```cs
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
```
<sup><a href='https://github.com/JasperFx/lamar/blob/master/src/Lamar.Testing/IoC/Acceptance/keyed_services_in_lamar_17.cs#L218-L239' title='Snippet source file'>snippet source</a> | <a href='#snippet-sample_keyed_services_with_any_key' title='Start of snippet'>anchor</a></sup>
<!-- endSnippet -->

A string key also finds an instance named with Lamar's own `Named()` when no keyed registration has that
key, and `GetInstance<T>("name")` finds a keyed registration by its string key. `GetKeyedServices<T>("name")`
and a `[FromKeyedServices("name")] IEnumerable<T>` parameter contain that named instance too, so
`GetKeyedService<T>(key)` is always the last element of `GetKeyedServices<T>(key)`, as in Microsoft DI.

A named instance is still an unkeyed registration: it can be the default, and it is part of
`IEnumerable<T>` and `GetAllInstances<T>()`. A keyed registration is in neither. See
[get all services by service type](/guide/ioc/resolving/get-all-services-by-service-type).
