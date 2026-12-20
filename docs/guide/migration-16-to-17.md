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
suites, core and keyed, on both target frameworks. The gaps Lamar has today, mostly in keyed
services, are tracked in [lamar#436](https://github.com/JasperFx/lamar/issues/436). Fixing them is
planned for 17.0 and will change some keyed service behaviour. This section will describe those
changes once they land.

## ASP.NET Core note

This is not a Lamar change, but ASP.NET Core 11 removed `IMvcBuilder.SetCompatibilityVersion()`.
Delete those calls when you move an application to .NET 11.
