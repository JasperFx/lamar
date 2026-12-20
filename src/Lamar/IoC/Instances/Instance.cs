using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using ImTools;
using JasperFx.CodeGeneration.Model;
using JasperFx.Core;
using JasperFx.Core.Reflection;
using Lamar.IoC.Frames;
using Lamar.Scanning.Conventions;
using Microsoft.Extensions.DependencyInjection;

namespace Lamar.IoC.Instances;

public abstract class Instance
{
    public readonly IList<string> ErrorMessages = new List<string>();
    private string _name = "default";

    protected Instance(Type serviceType, Type implementationType, ServiceLifetime lifetime)
    {
        if (!CanBeCastTo(implementationType, serviceType))
        {
            throw new ArgumentOutOfRangeException(nameof(implementationType),
                $"{implementationType.FullNameInCode()} cannot be cast to {serviceType.FullNameInCode()}");
        }

        ServiceType = serviceType;
        Lifetime = lifetime;
        ImplementationType = implementationType;
        Name = "default";
    }

    public bool IsOnlyOneOfServiceType { get; set; }

    public bool IsExplicitlyNamed { get; set; }

    // Set when ServiceCollectionExtensions.Add wraps the Instance in a
    // LamarServiceDescriptor. Together they let the Lifetime setter (below) keep the
    // descriptor's surface-area Lifetime in sync with this Instance — needed because
    // the MS-DI ServiceDescriptor is immutable, so any Lifetime change requires
    // replacing the descriptor in the registry.
    internal IServiceCollection ServiceCollection { get; set; }
    internal LamarServiceDescriptor LamarDescriptor { get; set; }


    public Type ServiceType { get; }
    public Type ImplementationType { get; }

    /// <summary>
    ///     The key of this instance's slot in a scope's object cache. It is unique per service type and
    ///     name for the life of the process, so two different services can never share a cached object
    /// </summary>
    public int Hash { get; set; }

    private int _id;

    private ServiceLifetime _lifetime = ServiceLifetime.Transient;

    /// <summary>
    ///     Intended lifetime of this Instance. Mutating this value also refreshes
    ///     the backing LamarServiceDescriptor in the registry so IServiceCollection
    ///     consumers (Wolverine code-gen, MS-DI validation, etc.) see the current
    ///     lifetime. All Lifetime mutations — fluent .Scoped()/.Transient()/.Singleton(),
    ///     ReferencedInstance.createPlan's Lifetime = _inner.Lifetime, internal
    ///     adjustments — route through this single setter.
    /// </summary>
    public ServiceLifetime Lifetime
    {
        get => _lifetime;
        set
        {
            if (_lifetime == value) return;
            _lifetime = value;
            this.ReplaceLamarDescriptor();
        }
    }

    public string Name
    {
        get => _name;
        set
        {
            _name = value;
            _id = HashCode(ServiceType, value);
            Hash = _id;
        }
    }

    /// <summary>
    ///     The service key of a keyed registration (AddKeyedSingleton() and friends), compared with
    ///     Equals(). Null for an unkeyed registration, including Lamar's own named instances.
    ///     <see cref="KeyedService.AnyKey" /> marks a registration that answers any non-null key
    /// </summary>
    public object ServiceKey { get; internal set; }

    /// <summary>
    ///     Is this a keyed registration? A keyed registration is never the default of its service
    ///     type and is not part of the unkeyed IEnumerable&lt;T&gt;
    /// </summary>
    public bool IsKeyedService => ServiceKey != null;

    /// <summary>
    ///     Is this a <see cref="KeyedService.AnyKey" /> registration? It is never resolved directly;
    ///     Lamar builds a copy of it for each requested key
    /// </summary>
    public bool IsAnyKeyRegistration => ServiceKey != null && ReferenceEquals(ServiceKey, KeyedService.AnyKey);

    // Set on a closed generic instance that came from an open generic registration. An exact
    // closed registration wins over these as the default, as in MS DI
    internal bool IsClosedFromOpenGeneric { get; set; }

    internal bool InlineIsLimitedToExactNameMatch { get; set; }

    public bool HasPlanned { get; protected internal set; }

    public bool PlanningSucceeded { get; protected internal set; }

    public Instance[] ImmediateDependencies { get; private set; }


    public Instance[] Dependencies { get; protected set; } = new Instance[0];

    public bool IsDefault { get; set; } = false;

    /// <summary>
    ///     Only used to track naming within inline dependencies
    /// </summary>
    internal Instance Parent { get; set; }

    public abstract Func<Scope, object> ToResolver(Scope topScope);

    public ServiceDescriptor ToDescriptor()
    {
        return new ServiceDescriptor(ServiceType, this);
    }

    public string DefaultArgName()
    {
        var argName = ServiceType.IsGenericType
            ? genericArgName(ServiceType)
            : Variable.DefaultArgName(ServiceType);

        return IsOnlyOneOfServiceType ? argName : argName + Math.Abs(HashCode(ServiceType, Name)).ToString().Replace("-", "_");
    }

    // JasperFx 3's Variable.DefaultArgName() already folds the generic arguments into the
    // name (serviceOfWidget), so build Lamar's established "service_of_IWidget" form from the
    // generic type definition's name instead of appending to that
    private static string genericArgName(Type serviceType)
    {
        var baseName = serviceType.Name.Split('`')[0];
        baseName = char.ToLowerInvariant(baseName[0]) + baseName.Substring(1);

        return baseName + "_of_" + serviceType.GetGenericArguments().Select(t => t.NameInCode().Sanitize()).Join("_");
    }

    internal IEnumerable<Assembly> ReferencedAssemblies()
    {
        yield return ServiceType.Assembly;
        yield return ImplementationType.Assembly;

        if (ServiceType.IsGenericType)
        {
            foreach (var type in ServiceType.GetGenericArguments()) yield return type.Assembly;
        }

        if (ImplementationType.IsGenericType)
        {
            foreach (var type in ImplementationType.GetGenericArguments()) yield return type.Assembly;
        }
    }

    public static Instance For(ServiceDescriptor service)
    {
        // A null key is not a keyed registration in MS DI (ServiceDescriptor.IsKeyedService is false),
        // so AddKeyedSingleton(null, ...) lands in the unkeyed branch below
        if (service.IsKeyedService)
        {
            var key = service.ServiceKey;
            Instance instance;

            if (service.KeyedImplementationInstance != null)
            {
                instance = new ObjectInstance(service.ServiceType, service.KeyedImplementationInstance);
            }
            else if (service.KeyedImplementationFactory != null)
            {
                instance = new KeyedLambdaInstance(service.ServiceType, service.KeyedImplementationFactory, key,
                    service.Lifetime);
            }
            else
            {
                instance = new ConstructorInstance(service.ServiceType, service.KeyedImplementationType,
                    service.Lifetime);
            }

            instance.ServiceKey = key;
            instance.Name = NameForKey(key) ?? instance.Name;

            return instance;
        }

        var lamarInstance = service.LamarInstance();
        if (lamarInstance != null)
        {
            return lamarInstance;
        }

        if (service.ImplementationInstance != null)
        {
            return new ObjectInstance(service.ServiceType, service.ImplementationInstance);
        }

        if (service.ImplementationFactory != null)
        {
            return new LambdaInstance(service.ServiceType, service.ImplementationFactory, service.Lifetime);
        }

        return new ConstructorInstance(service.ServiceType, service.ImplementationType, service.Lifetime);
    }

    /// <summary>
    ///     The instance name Lamar gives a keyed registration. The key itself is kept in <see cref="ServiceKey" />;
    ///     the name only has to be unique within the service family
    /// </summary>
    internal static string NameForKey(object key)
    {
        var name = key as string ?? key?.ToString();
        return name.IsEmpty() ? null : name;
    }

    /// <summary>
    ///     Copies the keyed identity of this instance onto a copy of it, such as a closed generic
    ///     made from an open generic registration or a decorator wrapping it
    /// </summary>
    internal void CopyKeyTo(Instance other)
    {
        if (other == null || ServiceKey == null)
        {
            return;
        }

        other.ServiceKey = ServiceKey;
        other.Name = Name;
    }

    /// <summary>
    ///     Builds a copy of this <see cref="KeyedService.AnyKey" /> registration for one requested key, or
    ///     null if this kind of Instance cannot be copied
    /// </summary>
    internal Instance CloneForKey(object key, string name)
    {
        var clone = cloneForKey(key);
        if (clone == null)
        {
            return null;
        }

        clone.ServiceKey = key;
        clone.Name = name;

        return clone;
    }

    protected virtual Instance cloneForKey(object key)
    {
        return null;
    }

    public static bool CanBeCastTo(Type implementationType, Type serviceType)
    {
        if (implementationType == null)
        {
            return false;
        }

        if (implementationType == serviceType)
        {
            return true;
        }


        if (serviceType.IsOpenGeneric())
        {
            return GenericsPluginGraph.CanBeCast(serviceType, implementationType);
        }

        if (implementationType.IsOpenGeneric())
        {
            return false;
        }


        return serviceType.GetTypeInfo().IsAssignableFrom(implementationType.GetTypeInfo());
    }

    public abstract object Resolve(Scope scope);

    /// <summary>
    ///     Resolve the service as if it were only going to ever be resolved once
    /// </summary>
    /// <param name="scope"></param>
    /// <returns></returns>
    public virtual object QuickResolve(Scope scope)
    {
        return Resolve(scope);
    }

    public virtual string WhyRequireServiceProvider(IMethodVariables method)
    {
        var text = "";
        foreach (var dependency in Dependencies)
        {
            if (dependency.RequiresServiceProvider(method))
            {
                text += Environment.NewLine;
                text += "Dependency: " + dependency + Environment.NewLine;
                text += dependency.WhyRequireServiceProvider(method);
                text += Environment.NewLine;
            }
        }

        return text;
    }

    public virtual bool RequiresServiceProvider(IMethodVariables method)
    {
        if (Lifetime == ServiceLifetime.Singleton)
        {
            return false;
        }

        foreach (var dependency in ImmediateDependencies)
        {
            // Always no if a singleton
            if (dependency.Lifetime == ServiceLifetime.Singleton)
            {
                continue;
            }

            if (dependency.ServiceType == typeof(IContainer) ||
                dependency.ServiceType == typeof(IServiceProvider))
            {
                return true;
            }

            // This is for variables that might be created outside of the container
            if (method.TryFindVariable(dependency.ServiceType, VariableSource.NotServices) != null)
            {
                continue;
            }

            if (dependency.RequiresServiceProvider(method))
            {
                return true;
            }
        }

        return false;
    }

    public void CreatePlan(ServiceGraph services)
    {
        if (HasPlanned)
        {
            return;
        }

        try
        {
            services.StartingToPlan(this);
        }
        catch (Exception e)
        {
            ErrorMessages.Add(e.Message);

            services.FinishedPlanning();
            HasPlanned = true;
            return;
        }

        // Can't do the planning on open generic types 'cause bad stuff happens
        if (!ServiceType.IsOpenGeneric())
        {
            foreach (var policy in services.InstancePolicies) policy.Apply(this);

            var atts = ImplementationType.GetAllAttributes<LamarAttribute>();
            foreach (var att in atts)
            {
                att.Alter(this);
                if (this is IConfiguredInstance)
                {
                    att.Alter(this.As<IConfiguredInstance>());
                }
            }

            var dependencies = createPlan(services) ?? Enumerable.Empty<Instance>();

            ImmediateDependencies = dependencies.ToArray();

            if (ImmediateDependencies.Any(x => x.Dependencies.Contains(this)))
            {
                throw new InvalidOperationException("Bi-directional dependencies detected to " + ToString());
            }

            Dependencies = ImmediateDependencies.Concat(ImmediateDependencies.SelectMany(x => x.Dependencies))
                .Distinct().ToArray();
        }

        services.ClearPlanning();

        PlanningSucceeded = ErrorMessages.Count == 0;
        HasPlanned = true;
    }

    public virtual void Reset()
    {
        HasPlanned = false;
        PlanningSucceeded = false;
        ErrorMessages.Clear();
    }


    public abstract Variable CreateVariable(BuildMode mode, ResolverVariables variables, bool isRoot);

    public virtual Variable CreateInlineVariable(ResolverVariables variables)
    {
        return CreateVariable(BuildMode.Dependency, variables, false);
    }

    protected virtual IEnumerable<Instance> createPlan(ServiceGraph services)
    {
        return Enumerable.Empty<Instance>();
    }

    /// <summary>
    ///     Is this instance known to be dependent upon the dependencyType?
    /// </summary>
    /// <param name="dependencyType"></param>
    /// <returns></returns>
    public bool DependsOn(Type dependencyType)
    {
        return Dependencies.Any(x => x.ServiceType == dependencyType || x.ImplementationType == dependencyType);
    }

    protected bool tryGetService(Scope scope, out object service)
    {
        return scope.Services.TryFind(Hash, out service);
    }

    protected void store(Scope scope, object service)
    {
        scope.StoreService(Hash, service);
    }

    /// <summary>
    ///     Tries to describe how this instance would be resolved at runtime
    /// </summary>
    /// <param name="rootScope"></param>
    internal virtual string GetBuildPlan(Scope rootScope)
    {
        return ToString();
    }


    public sealed override int GetHashCode()
    {
        return _id;
    }

    // Lamar 16 combined Type.GetHashCode() and string.GetHashCode(), which are randomized per process,
    // so two different services could share a 32-bit hash and so a cache slot, and one of them was
    // then served the other's object (#433). Every distinct (service type, name) now gets its own
    // sequential id instead. The table is weak on the type so a collectible assembly can be unloaded
    private static readonly ConditionalWeakTable<Type, ConcurrentDictionary<string, int>> _ids = new();
    private static int _lastId;

    // Gives this instance a slot in the object cache that nothing else has used
    internal void MoveToNewCacheSlot()
    {
        Hash = Interlocked.Increment(ref _lastId);
    }

    /// <summary>
    ///     The id of a service type and instance name: the same for the same type and name, and different
    ///     for any other type or name, for the life of the process
    /// </summary>
    public static int HashCode(Type serviceType, string name = null)
    {
        var byName = _ids.GetValue(serviceType, static _ => new ConcurrentDictionary<string, int>());
        return byName.GetOrAdd(name ?? "default", static _ => Interlocked.Increment(ref _lastId));
    }

    public virtual Instance CloseType(Type serviceType, Type[] templateTypes)
    {
        return null;
    }

    public bool IsInlineDependency()
    {
        return Parent != null;
    }

    protected string inlineSetterName()
    {
        var name = Name;
        var parent = Parent;
        while (parent != null)
        {
            name = parent.Name + "_" + name;
            parent = parent.Parent;
        }

        return "func_" + name.Sanitize();
    }
}