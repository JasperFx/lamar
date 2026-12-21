using System;
using System.Collections.Generic;
using System.Linq;
using JasperFx.CodeGeneration.Frames;
using JasperFx.CodeGeneration.Model;
using JasperFx.Core.Reflection;
using Lamar.IoC.Frames;
using Lamar.IoC.Instances;
using Microsoft.Extensions.DependencyInjection;

namespace Lamar.IoC.Enumerables;

internal interface IEnumerableInstance
{
    Instance[] Elements { get; }
    Type ServiceType { get; }
}

/// <summary>
///     Instance type to represent .Net arrays
/// </summary>
/// <typeparam name="T"></typeparam>
public class ArrayInstance<T> : GeneratedInstance, IEnumerableInstance
{
    public ArrayInstance(Type serviceType) : base(serviceType, typeof(T[]), ServiceLifetime.Transient)
    {
        Name = Variable.DefaultArgName<T[]>();
    }

    private readonly Instance[] _keyedElements;

    // A keyed IEnumerable<T> (GetKeyedServices<T>(key)). The elements are the keyed registrations
    // for the key, and the array is a singleton when every element is one, as in MS DI
    internal ArrayInstance(Type serviceType, Instance[] keyedElements, ServiceLifetime lifetime) : base(serviceType,
        typeof(T[]), lifetime)
    {
        _keyedElements = keyedElements;
        Name = Variable.DefaultArgName<T[]>();
    }

    public IList<Instance> InlineDependencies { get; } = new List<Instance>();

    public Instance[] Elements { get; private set; }

    public override Frame CreateBuildFrame()
    {
        var variables = new ResolverVariables();
        var elements = Elements.Select(x => variables.Resolve(x, BuildMode.Dependency)).ToArray();

        variables.MakeNamesUnique();

        return new ArrayAssignmentFrame<T>(this, elements)
        {
            ReturnCreated = true
        };
    }

    protected override Variable generateVariableForBuilding(ResolverVariables variables, BuildMode mode, bool isRoot)
    {
        // This is goofy, but if the current service is the top level root of the resolver
        // being created here, make the dependencies all be Dependency mode
        var dependencyMode = isRoot && mode == BuildMode.Build ? BuildMode.Dependency : mode;

        var elements = Elements.Select(x => variables.Resolve(x, dependencyMode)).ToArray();

        return new ArrayAssignmentFrame<T>(this, elements).Variable;
    }

    protected override IEnumerable<Instance> createPlan(ServiceGraph services)
    {
        if (_keyedElements != null)
        {
            Elements = _keyedElements;
        }
        else if (InlineDependencies.Any())
        {
            Elements = InlineDependencies.ToArray();
        }
        else
        {
            // MS DI's IServiceProvider.GetServices(T) (and by extension T[] resolution) returns
            // only non-keyed registrations; keyed registrations are looked up explicitly via
            // GetKeyedService(T, key). Match that here so a keyed-mirror registration of the
            // same service type doesn't end up as a T[] element. Otherwise inlining the
            // mirror's Singleton via QuickResolve invokes the mirror's factory, which calls
            // sp.GetServices(T) again and recursively re-enters codegen — stack overflow.
            Elements = services.FindAllUnkeyed(typeof(T));

            // As in MS DI, an IEnumerable<T> or T[] whose elements are all singletons is itself a
            // singleton, so every request gets the same cached array. Lamar 16 built a new one each time
            Lifetime = Elements.All(x => x.Lifetime == ServiceLifetime.Singleton)
                ? ServiceLifetime.Singleton
                : ServiceLifetime.Transient;
        }

        return Elements;
    }

    public override void Reset()
    {
        base.Reset();

        // Configure() re-plans every instance. A singleton array cached by QuickResolve() before the
        // re-plan must not be served for the new plan, so it moves to a new slot of the object cache
        if (_keyedElements == null && Lifetime == ServiceLifetime.Singleton)
        {
            MoveToNewCacheSlot();
        }
    }

    private readonly object _singletonLock = new();

    public override object QuickResolve(Scope scope)
    {
        if (Lifetime != ServiceLifetime.Singleton)
        {
            return buildArray(scope);
        }

        // A singleton array lives in the root scope's cache, under the same slot its compiled
        // resolver uses, so a dependency built here gets the same array as GetService()
        var root = scope.Root;
        if (tryGetService(root, out var cached))
        {
            return cached;
        }

        lock (_singletonLock)
        {
            if (tryGetService(root, out cached))
            {
                return cached;
            }

            var array = buildArray(root);
            store(root, array);
            return array;
        }
    }

    private T[] buildArray(Scope scope)
    {
        return Elements.Select(x => x.QuickResolve(scope).As<T>()).ToArray();
    }

    /// <summary>
    ///     Adds an inline dependency
    /// </summary>
    /// <param name="instance"></param>
    public void AddInline(Instance instance)
    {
        instance.Parent = this;
        InlineDependencies.Add(instance);
    }
}