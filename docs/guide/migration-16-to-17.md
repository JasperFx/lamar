# Migrating from Lamar 16 to Lamar 17

Lamar 17 follows the Microsoft.Extensions.DependencyInjection specification wherever Lamar's old
behaviour differed from it. Lamar passes Microsoft's official specification suites, and where the
specification implies a rule without testing it, such as `GetAllInstances()` returning the same services as
`IEnumerable<T>`, Lamar 17 follows the rule too. Most of this page lists what that changed.

## Supported frameworks

Lamar 17 targets **.NET 10 and .NET 11 only**. Support for `net8.0` and `net9.0` is gone. If your
application still runs on .NET 8 or .NET 9, stay on Lamar 16 until you move to .NET 10.

| Lamar | Target frameworks |
|---|---|
| 16.x | `net9.0`, `net10.0` |
| 17.x | `net10.0`, `net11.0` |

On .NET 11, `Microsoft.Extensions.DependencyInjection.Abstractions` ships in the shared framework,
so Lamar no longer brings that package in there. On .NET 10 Lamar still references it.

## JasperFx 3

Lamar 17 moves from JasperFx 1.x to **JasperFx 3**, the same line as the rest of the 2027 Critter
Stack (Wolverine 7, Marten 10, Polecat 6). That matters to you in three ways:

* **Version alignment.** Lamar 16 was built against JasperFx 1.x. An application that also uses
  Wolverine 7 or Marten 10 pulls in JasperFx 3, so use Lamar 17 there.
* **Command line.** `RunJasperFxCommands(args)` and the `lamar-services`, `lamar-scanning` and
  `lamar-validate` commands work as before.
* **Generated code naming.** JasperFx 3 names some variables in generated code differently. A closed
  generic type now folds its type arguments into the variable name, for example
  `genericServiceUsingMethodOfStringValue` where Lamar 16 wrote `genericServiceUsingMethod`. This is
  cosmetic. It only matters if you compare generated source text, for example in snapshot tests.

## Microsoft DI specification compliance

Lamar now runs Microsoft's official `Microsoft.Extensions.DependencyInjection.Specification.Tests`
suites, core and keyed, on both target frameworks, and passes all of them. Getting there changed some
behaviour, mostly for keyed services. Each change is listed below with what it means for you.

### A keyed registration is never the default

In Lamar 16 the last registration of a service type was its default even when it was keyed, so an
unkeyed request (`GetService<T>()`, `GetInstance<T>()`, constructor injection) could quietly get a
keyed service ([#424](https://github.com/JasperFx/lamar/issues/424)). In Lamar 17 the default is the
last **unkeyed** registration, as in Microsoft DI:

```cs
services.AddSingleton<IGreeter, Hello>();
services.AddKeyedSingleton<IGreeter, Hola>("spanish");

container.GetInstance<IGreeter>();                  // Hello, Lamar 16 gave you Hola
container.GetKeyedService<IGreeter>("spanish");     // Hola
```

A service type with only keyed registrations has no default at all. `GetService<T>()` returns null,
`GetInstance<T>()` throws, `IsService()` is false, and a constructor that takes it unkeyed cannot be
used. Ask for it by key, with `[FromKeyedServices("key")]` on the parameter or `GetKeyedService<T>(key)`.

### Service keys are objects, compared with `Equals()`

Lamar 16 turned every key into a string instance name. Lamar 17 keeps the key object:

* Any key type works: enums, numbers, `Type`, your own key objects. `GetKeyedService<T>(1)` no longer
  matches a registration keyed with `"1"`.
* `IsKeyedService()` no longer throws for a key that is not a string.
* A `[ServiceKey]` constructor parameter receives the key object itself, so an `int` key goes into an
  `int` parameter. Lamar 16 passed the string name. If the key cannot be assigned to the parameter, that
  constructor cannot be used.
* Registering the same key twice keeps both registrations. `GetKeyedService<T>(key)` returns the last
  one, and `GetKeyedServices<T>(key)` returns all of them in registration order.

### A null key means unkeyed

`AddKeyedSingleton<T>(null, ...)` is an unkeyed registration, as in Microsoft DI: it can be the default
and it is part of `IEnumerable<T>`. `GetKeyedService<T>(null)` is the same as `GetService<T>()`. Both
threw a `NullReferenceException` in Lamar 16.

### `KeyedService.AnyKey`

* A registration keyed with `KeyedService.AnyKey` answers any key that has no registration of its own.
  Lamar builds it once per requested key (a singleton per key for a singleton registration), and a
  keyed factory or a `[ServiceKey]` parameter gets the key that was asked for.
* `GetKeyedServices<T>(KeyedService.AnyKey)` returns every keyed registration of `T` in registration
  order, without the `AnyKey` registrations themselves
  ([#432](https://github.com/JasperFx/lamar/issues/432)). It threw in Lamar 16.
* `GetKeyedService<T>(KeyedService.AnyKey)` throws an `InvalidOperationException`. `AnyKey` only asks
  for a list.
* `GetAllInstances<T>()` leaves `AnyKey` registrations out, along with every other keyed registration.
  See [`GetAllInstances()` matches `IEnumerable<T>`](#getallinstances-matches-ienumerable-t).

### Keyed `IEnumerable<T>`

`GetKeyedServices<T>(key)`, and a `[FromKeyedServices(key)] IEnumerable<T>` constructor parameter, give
every registration of `T` with that key in registration order. Lamar 16 threw
`LamarMissingRegistrationException`. The array is a singleton when every element is one.

The unkeyed `IEnumerable<T>` (and `T[]`, `IList<T>` and the other collection types) only contains
unkeyed registrations. That was already true in Lamar 16 and it is what Microsoft DI does; use
`GetKeyedServices<T>(KeyedService.AnyKey)` to get the keyed ones.

### `GetAllInstances()` matches `IEnumerable<T>`

`GetAllInstances<T>()`, `GetAllInstances(Type)` and `QuickBuildAll<T>()` now return exactly the services
an unkeyed `IEnumerable<T>` resolves: the **unkeyed** registrations of `T` in registration order. Lamar 16
also returned every keyed registration except `AnyKey` ones.

```cs
services.AddSingleton<IGreeter, Hello>();
services.AddKeyedSingleton<IGreeter, Hola>("spanish");
services.For<IGreeter>().Add<Hallo>().Named("german");

container.GetAllInstances<IGreeter>();                         // Hello, Hallo. Lamar 16 gave you Hello, Hola, Hallo
container.GetKeyedServices<IGreeter>(KeyedService.AnyKey);     // Hola
```

* A Lamar named instance (`Named("german")`) is not keyed, so it is still included.
* A registration with a `null` key is unkeyed, so it is included.
* Use `GetKeyedServices<T>(key)` for the registrations with one key, or
  `GetKeyedServices<T>(KeyedService.AnyKey)` for every keyed registration.
* A factory that returns `null` now gives a `null` element, as it does in `IEnumerable<T>`. Lamar 16
  dropped it.

### `[FromKeyedServices]`

* `[FromKeyedServices]` with no key uses the key of the service being built (`InheritKey`), and
  `[FromKeyedServices(null)]` asks for the unkeyed service (`NullKey`). Both threw in Lamar 16.
* A keyed dependency that is not registered no longer falls back to anything. Lamar 16 could drop the
  argument or use the unkeyed registration. Now that constructor cannot be used, unless the parameter
  has a default value, which is used instead.
* Lamar does not build an **unregistered** concrete type on the fly when the constructor it would use
  takes `[FromKeyedServices]` parameters. Register the type. Microsoft DI never builds an unregistered
  type.

### Lamar named instances and keyed lookups

* `GetKeyedService<T>("name")` still finds an instance named with Lamar's `Named("name")` when no
  keyed registration has that key, as it did in Lamar 16. Named instances stay unkeyed: they are in
  `IEnumerable<T>` and can be the default.
* `GetKeyedServices<T>("name")`, and a `[FromKeyedServices("name")] IEnumerable<T>` parameter, now
  contain that named instance too. Lamar 16 returned nothing. In Microsoft DI, `GetKeyedService(key)`
  is always the last element of `GetKeyedServices(key)`, and Lamar 17 keeps that rule for named
  instances. When a keyed registration has the key, both use only the keyed registrations, and
  `GetKeyedServices<T>(KeyedService.AnyKey)` never includes named instances.

```cs
services.For<IGreeter>().Use<Hello>().Named("english");

container.GetKeyedService<IGreeter>("english");     // Hello, as in Lamar 16
container.GetKeyedServices<IGreeter>("english");    // [Hello]. Lamar 16 gave you an empty list
```
* `GetInstance<T>("name")` now looks for a keyed registration with that string key first (the last
  one wins), then for an instance with that name, then for an `AnyKey` registration.

### Exceptions

* `LamarException`, and so `LamarMissingRegistrationException`, now derives from
  `InvalidOperationException`. A `catch (InvalidOperationException)` now catches them.
* The Microsoft DI methods `GetService()`, `GetKeyedService()` and `GetRequiredKeyedService()` throw
  exactly `InvalidOperationException` when a registered service cannot be built, with Lamar's
  exception as the `InnerException`. `GetRequiredKeyedService()` also throws a plain
  `InvalidOperationException` when nothing is registered for the key. Lamar's own `GetInstance()`
  methods keep throwing `LamarException` and `LamarMissingRegistrationException`.

### `IServiceProviderIsService` and `IServiceProviderIsKeyedService`

* The container resolves both itself now, so `ActivatorUtilities`, minimal APIs and anything else
  that asks for them gets an answer without `UseLamar()` registering them.
* An open generic type such as `IEnumerable<>` is never a service. `IsService(typeof(IEnumerable<>))`
  threw in Lamar 16, and `IsKeyedService()` could return true for an open generic registered with that
  key.
* `IsKeyedService(typeof(IEnumerable<T>), key)` is always true, because a keyed `IEnumerable<T>` can
  always be built, even if it is empty. Lamar 16 returned false when `T` was not registered.
* The answers come from the registrations and no longer depend on what was resolved before. In Lamar 16,
  resolving an unregistered concrete type made `IsService()` true for it, and asking `IsService()` about
  it first made Lamar stop building it, so a constructor that took it could no longer be used. Now
  `IsService()` is false for an unregistered concrete type, as in Microsoft DI, and Lamar still builds
  one when you ask for it.
* An array, `List<T>`, `IList<T>`, `ICollection<T>`, `IReadOnlyList<T>` or `IReadOnlyCollection<T>` is a
  service only when `T` is. Lamar 16 said every array was a service, so ASP.NET Core took an `int[]` or `Customer[]`
  parameter of a minimal API or `[ApiController]` action from the container, as an empty array, instead
  of reading it from the request body. `IEnumerable<T>` is always a service, as in Microsoft DI.

### Objects you registered are yours to dispose

Lamar 17 never disposes an object it did not create, as Microsoft DI documents. An object registered
with `AddSingleton(instance)`, `AddKeyedSingleton(key, instance)`, `For<T>().Use(object)` or
`For<T>().Add(object)` is no longer disposed when the root container is disposed. Lamar 16 disposed
it, which broke any object shared between two containers: for example, two `WebApplicationFactory` or
Alba hosts in one test run that share a pre-built client or cache, where the first host to shut down
disposed it for the other.

```cs
var cache = new MemoryCache(new MemoryCacheOptions());
services.AddSingleton<IMemoryCache>(cache);

await container.DisposeAsync();   // cache is NOT disposed. Lamar 16 disposed it
```

If you relied on the container disposing such an object, either dispose it yourself when the
application stops, or register it with a factory. The container disposes whatever a factory returns:

```cs
services.AddSingleton<IMemoryCache>(_ => cache);   // disposed with the container, in Lamar and Microsoft DI
```

Objects created by Lamar, including singletons built by type or by a factory, are disposed exactly as
before.

### Disposal order

A container or nested container disposes what it tracks in **reverse order of creation**, so a
service is disposed before its dependencies. Lamar 16 disposed them in no particular order.

`Scope.Disposables` changed type from `ConcurrentBag<IDisposable>` to `IReadOnlyList<IDisposable>`, a
snapshot in creation order. Code that called `Disposables.Add()` should call `TryAddDisposable()`.

Within one compiled resolver, Lamar now creates objects depth first in constructor parameter order,
as Microsoft DI does. Singletons a resolver depends on are still created when the resolver is first
built, before the transient and scoped objects it creates each time it runs.

### Generics

`IEnumerable<T>` of a closed generic type follows registration order across closed registrations and
open generic registrations. Lamar 16 put the open generic ones first. The default is unchanged: an
exact closed registration still wins over an open generic one.

### Value types

Lamar no longer builds an unregistered struct on the fly. `GetService(typeof(SomeStruct))` returns
null, which lets `ActivatorUtilities` use the parameter's default value. A registered struct still
resolves.

## Named instances

### Registering a name again overrides it

When the same name is registered more than once for a service type, the last registration now wins
a lookup by that name ([#224](https://github.com/JasperFx/lamar/issues/224),
[#343](https://github.com/JasperFx/lamar/issues/343)):

```cs
services.For<IWidget>().Use<RedWidget>().Named("A");
services.For<IWidget>().Use<BlueWidget>().Named("A");

container.GetInstance<IWidget>("A");   // BlueWidget. Lamar 16 threw, because it renamed both to A1 and A2
```

* The earlier registrations are renamed (`A1`, `A2`, ...) and stay in `IEnumerable<T>` and
  `GetAllInstances<T>()`, the same way an overridden default does.
* A constructor argument that refers to the name with `IsNamedInstance("A")` gets the last
  registration, so a named instance can be overridden in `OverrideServices()`.
* A new name is never one that is already taken: if `A1` is already registered, the earlier `A`
  becomes `A2`.
* This applies to names given with `Named()`, including on a decorated instance. Registrations that
  Lamar named itself, after the implementation type, are all renamed as before (`redWidget1`,
  `redWidget2`), and keyed registrations are looked up by their key, not their name.

### `Use<T>().For<T>()`

Forwarding an implementation type to itself in the inverse registration syntax,
`Use<D>().Singleton().For<D>()`, no longer recurses until the stack overflows
([#409](https://github.com/JasperFx/lamar/issues/409)). `For<D>()` adds nothing, because `Use<D>()`
already registers `D`.

## Instance ids replace hash codes

Lamar caches singletons and scoped services in each scope under the `Hash` of their `Instance`.
Lamar 16 computed that from `Type.GetHashCode()` and `string.GetHashCode()`, which .NET randomizes per
process, so two different services could get the same 32-bit hash. When that happened the second
one resolved was given the first one's object, and `MitigateInstanceHashCollisions()` could not
catch it for closed generic types that Lamar creates at runtime
([#433](https://github.com/JasperFx/lamar/issues/433)).

Lamar 17 gives every service type and name its own sequential id instead, so two different services
never share a cache slot.

* `Instance.Hash`, `Instance.GetHashCode()` and `Instance.HashCode(type, name)` return these ids.
  They are stable for the life of the process, not across processes.
* `ServiceRegistry.MitigateInstanceHashCollisions()` is marked `[Obsolete]`. It still works, but there
  is nothing left for it to do. Delete the call.
* Variable names in generated code that carried a hash now carry the id, for example `widget12`
  instead of `widget1748291374`. This is cosmetic.

## `IEnumerable<T>` of singletons is cached

When every element of an unkeyed `IEnumerable<T>` or `T[]` is a singleton, the array is now a singleton
too, as in Microsoft DI: every request, from any scope, gets the same array. Lamar 16 built a new array
each time. A keyed `IEnumerable<T>` of singletons was already cached. If any element is scoped or
transient, you still get a new array each time.

`List<T>`, `IList<T>` and the other list types Lamar resolves are still new lists every time, because
whoever receives one can change it. Do not cast an injected `IEnumerable<T>` or `T[]` and change its
contents: the array is shared. `Configure()` starts a fresh cached array that includes any new
registrations.

## `IEnumerable<T>` is an array

An `IEnumerable<T>` dependency, or `GetService(typeof(IEnumerable<T>))`, is now built as a `T[]`, as
Microsoft DI does. Lamar 16 built a `List<T>`. An array is one allocation instead of two. If your code
casts an injected `IEnumerable<T>` to `List<T>`, ask for `IList<T>` or `List<T>` instead, which are
still built as lists. Generated code shows the change too: `var widgetArray = new IWidget[]{...}`
where Lamar 16 wrote `var widgetList = new List<IWidget>{...}`.

## Thread safety

* Two different singletons or scoped services built at the same moment on two threads could make Lamar
  lose one of them from the scope's cache, so that service was built a second time in the same scope
  ([#258](https://github.com/JasperFx/lamar/issues/258)). Lamar 17 cannot lose a cached service.
* A nested container (an ASP.NET Core request scope) now builds its scoped services under its own
  lock. In Lamar 16 every scope shared one lock per scoped service, so concurrent requests waited on
  each other. The root container still locks per service, as it does for singletons.

## Where Lamar still differs from Microsoft DI

These Lamar features go beyond what Microsoft DI does. The specification does not test them, they do
not change what a Microsoft DI-only application sees, and Lamar 17 keeps them on purpose:

* **Unregistered concrete types are built.** `GetService(typeof(SomeConcreteClass))` builds one even
  though it was never registered, and a constructor that takes one can be used. Microsoft DI returns null.
  `IsService()` says false for these types, as Microsoft DI does, so ASP.NET Core still binds them from
  the request. See [auto resolving concrete types](/guide/ioc/resolving/requesting-a-concrete-type).
* **Extra service shapes.** `Func<T>`, `Lazy<T>`, `Func<string, T>`, `T[]`, `List<T>`, `IList<T>`,
  `ICollection<T>`, `IReadOnlyList<T>` and `IReadOnlyCollection<T>` resolve in Lamar. See
  [lazy resolution](/guide/ioc/lazy-resolution) and
  [working with enumerable types](/guide/ioc/working-with-enumerable-types).
* **`IAsyncDisposable`-only services and a synchronous `Dispose()`.** Microsoft DI throws an
  `InvalidOperationException`. Lamar calls `DisposeAsync()` and waits for it. See
  [disposing](/guide/ioc/disposing).

## ASP.NET Core note

This is not a Lamar change, but ASP.NET Core 11 removed `IMvcBuilder.SetCompatibilityVersion()`.
Delete those calls when you move an application to .NET 11.
