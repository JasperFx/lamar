# Lamar benchmarks

BenchmarkDotNet comparison of Lamar with Microsoft.Extensions.DependencyInjection (MS DI). The project is
in `Lamar.sln` so it keeps compiling, but it is not a test project and the build script never runs it.

Run it in Release:

```bash
dotnet run -c Release -f net10.0 --project src/Lamar.Benchmarks -- --filter '*'
```

Every benchmark resolves through `IServiceProvider` / `IKeyedServiceProvider`, the path ASP.NET Core and most
libraries use, against the same service collection (`Services.cs`). Every resolver is built in the setup,
so the numbers are steady state resolution, not first use.

| Benchmark | What it does |
|---|---|
| Singleton, Transient | resolve from the root container |
| Scoped | resolve a scoped service again from a scope that already built it |
| DeepGraph | a transient with 20 objects in four levels, mixing singleton, scoped and transient, in a scope |
| Enumerable | `IEnumerable<T>` with five transient registrations |
| OpenGeneric | `IRepository<Customer>` closed from an open generic registration |
| KeyedSingleton, KeyedTransient, KeyedScoped | `GetKeyedService()` with a string key |
| CreateAndDisposeScope | create an empty scope and dispose it |
| Request | create a scope, resolve two scoped services (one disposable), two disposable transients and the deep graph, dispose it |
| ParallelRequests | the same request on eight threads at once, reported per request |

## Results

Apple M5 Max (18 cores), macOS 26.4.1, .NET SDK 11.0.100, .NET 10.0.14 Arm64 RyuJIT, BenchmarkDotNet 0.15.8
default job. Each cell is mean time / allocated bytes per operation. The three Lamar columns were built
from three separate worktrees and run one after the other on the same machine (2026-12-20):

* **phase 1** is `b806263`: Lamar 17 retargeted to net10.0;net11.0 on JasperFx 3, before the MS DI
  specification work.
* **master** is `3b3f540`: after the MS DI specification work (#438).
* **this PR** adds the changes listed below.

| Benchmark | MS DI | Lamar, phase 1 (b806263) | Lamar, master (3b3f540) | Lamar, this PR | This PR vs master | This PR vs MS DI |
|---|---:|---:|---:|---:|---:|---:|
| Singleton | 2.5 ns / 0 B | 5.5 ns / 40 B | 5.3 ns / 40 B | 2.3 ns / 0 B | 0.42x | 0.90x |
| Transient | 5.2 ns / 24 B | 7.8 ns / 64 B | 8.0 ns / 64 B | 4.4 ns / 24 B | 0.55x | 0.85x |
| Scoped | 10.1 ns / 0 B | 6.5 ns / 40 B | 7.1 ns / 40 B | 4.0 ns / 0 B | 0.56x | 0.39x |
| DeepGraph | 20.6 ns / 112 B | 18.6 ns / 152 B | 18.9 ns / 152 B | 15.3 ns / 112 B | 0.81x | 0.74x |
| Enumerable | 18.9 ns / 184 B | 30.6 ns / 320 B | 30.3 ns / 320 B | 17.8 ns / 184 B | 0.59x | 0.95x |
| OpenGeneric | 5.1 ns / 24 B | 7.9 ns / 64 B | 8.2 ns / 64 B | 4.6 ns / 24 B | 0.57x | 0.92x |
| KeyedSingleton | 4.2 ns / 0 B | 12.4 ns / 24 B | 5.9 ns / 0 B | 6.5 ns / 0 B | 1.10x | 1.54x |
| KeyedTransient | 6.9 ns / 24 B | 12.5 ns / 48 B | 7.5 ns / 24 B | 8.8 ns / 24 B | 1.18x | 1.28x |
| KeyedScoped | 12.9 ns / 0 B | 11.4 ns / 24 B | 7.1 ns / 0 B | 7.4 ns / 0 B | 1.05x | 0.58x |
| CreateAndDisposeScope | 11.7 ns / 128 B | 604.5 ns / 368 B | 10.6 ns / 96 B | 10.2 ns / 96 B | 0.96x | 0.87x |
| Request | 111.2 ns / 608 B | 666.5 ns / 1456 B | 185.7 ns / 992 B | 117.0 ns / 488 B | 0.63x | 1.05x |
| ParallelRequests | 60.1 ns / 610 B | 1145.5 ns / 1458 B | 229.2 ns / 994 B | 54.2 ns / 490 B | 0.24x | 0.90x |

MS DI is the run made with this PR. Its numbers from the three runs show the run-to-run noise:

| Benchmark | run 1 | run 2 | run 3 |
|---|---:|---:|---:|
| Singleton | 2.5 ns | 2.5 ns | 2.5 ns |
| Transient | 4.8 ns | 5.5 ns | 5.2 ns |
| Scoped | 9.5 ns | 10.0 ns | 10.1 ns |
| DeepGraph | 20.3 ns | 21.1 ns | 20.6 ns |
| Enumerable | 19.1 ns | 18.8 ns | 18.9 ns |
| OpenGeneric | 5.1 ns | 5.0 ns | 5.1 ns |
| KeyedSingleton | 4.3 ns | 4.4 ns | 4.2 ns |
| KeyedTransient | 6.9 ns | 6.9 ns | 6.9 ns |
| KeyedScoped | 13.0 ns | 12.9 ns | 12.9 ns |
| CreateAndDisposeScope | 11.6 ns | 11.8 ns | 11.7 ns |
| Request | 112.0 ns | 112.2 ns | 111.2 ns |
| ParallelRequests | 59.8 ns | 60.1 ns | 60.1 ns |

## What changed, and what it bought

The four changes went in together, so the table measures them together. Where a number can be tied to
one change, it is below.

* **No closure on every resolution.** `ServiceGraph.FindResolver()` had a lambda in its slow path that
  captured the `serviceType` parameter. The compiler allocates the closure for a captured parameter when
  the method is entered, so every unkeyed `GetService()`, `GetInstance()` and `TryGetInstance()`
  allocated 40 bytes, cache hits included. The slow path is now its own method. That is the 40 B that
  disappears from Singleton, Transient, Scoped, DeepGraph and OpenGeneric, and 200 B of Request (five
  resolutions). Singleton, which does nothing else, went from 5.3 ns / 40 B to 2.3 ns / 0 B.
* **Disposal without extra collections.** Disposing a scope copied its tracked disposables into a HashSet,
  a List and an array to reverse and de-duplicate them. It now reverses the list it already owns and
  removes duplicates in place (a linear search for up to 32 objects). That is the other 304 B of Request,
  which went from 992 B to 488 B and from 186 ns to 117 ns with the closure change.
* **A per-scope lock for scoped services.** Every scope shared one lock per scoped service, so concurrent
  requests contended for it on the first resolution of each scoped service. A nested scope now builds its
  scoped services under its own lock; the root scope keeps the per-service locks, as MS DI does. On eight
  threads a request went from 229 ns to 54 ns, now faster than MS DI. Single threaded it went from 186 ns
  to 117 ns, so the rest of the 4x on eight threads comes from no longer contending for that lock.
* **`IEnumerable<T>` as an array.** `IEnumerable<T>` was built as a `List<T>`, two allocations; it is now a
  `T[]`, as in MS DI. Enumerable went from 30.3 ns / 320 B to 17.8 ns / 184 B, the same allocation as MS
  DI; 40 B of that is the closure.

Unchanged: CreateAndDisposeScope and the keyed benchmarks, which never went through `FindResolver()`.
The keyed rows differ between the master and PR columns, so the keyed benchmarks were run twice more on
each build, alternating builds. Over the three runs per build:

| Benchmark | master: runs | master: mean | this PR: runs | this PR: mean |
|---|---|---:|---|---:|
| KeyedSingleton | 5.9, 6.4, 6.7 ns | 6.3 ns | 6.5, 7.2, 6.5 ns | 6.7 ns |
| KeyedTransient | 7.5, 8.9, 8.0 ns | 8.1 ns | 8.8, 8.3, 8.9 ns | 8.7 ns |
| KeyedScoped | 7.1, 6.8, 6.5 ns | 6.8 ns | 7.4, 7.1, 6.8 ns | 7.1 ns |

The PR averages 0.3 to 0.6 ns higher, inside the spread of either build. Nothing on the keyed path
changed, so this is treated as noise, but it is the one place to look first if a later run disagrees.

## Phase 2 (#438) compared with phase 1

Nothing regressed. The specification work replaced each scope's `ConcurrentBag` of disposables with a
lazily allocated list, which took CreateAndDisposeScope from 605 ns / 368 B to 11 ns / 96 B, Request from
667 ns to 186 ns and ParallelRequests from 1146 ns to 229 ns. The keyed resolver cache it added took
KeyedSingleton from 12.4 ns / 24 B to 5.9 ns / 0 B. The unkeyed resolution numbers stayed within run-to-run noise; the
largest move was Scoped, 6.5 ns to 7.1 ns.

## Where Lamar is still behind MS DI

* Keyed singleton and transient resolution, by about 2 ns. Lamar looks the key up in two maps (type, then
  key), and a keyed singleton then goes through the root scope's cache. Caching the built singleton on the
  keyed resolver, as `FindResolver()` already does for unkeyed singletons, is the obvious next step; it was
  not done here because the gain is about the size of the run-to-run noise.
