# Migrating from Lamar 16 to Lamar 17

::: warning DRAFT
Lamar 17 is not released yet. This page grows as the Lamar 17 work lands, so expect more entries
before 17.0.0 ships.
:::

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
* `GetAllInstances<T>()` leaves `AnyKey` registrations out. It still includes the other keyed
  registrations, unlike `IEnumerable<T>`.

### Keyed `IEnumerable<T>`

`GetKeyedServices<T>(key)`, and a `[FromKeyedServices(key)] IEnumerable<T>` constructor parameter, give
every registration of `T` with that key in registration order. Lamar 16 threw
`LamarMissingRegistrationException`. The array is a singleton when every element is one.

The unkeyed `IEnumerable<T>` (and `T[]`, `IList<T>` and the other collection types) only contains
unkeyed registrations. That was already true in Lamar 16 and it is what Microsoft DI does; use
`GetKeyedServices<T>(KeyedService.AnyKey)` to get the keyed ones.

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

## ASP.NET Core note

This is not a Lamar change, but ASP.NET Core 11 removed `IMvcBuilder.SetCompatibilityVersion()`.
Delete those calls when you move an application to .NET 11.
