using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using ImTools;
using JasperFx.CodeGeneration;
using JasperFx.Core;
using JasperFx.Core.Reflection;
using Lamar.IoC;
using Lamar.IoC.Enumerables;
using Lamar.IoC.Instances;
using Lamar.IoC.Lazy;
using Lamar.IoC.Resolvers;
using Lamar.IoC.Setters;
using Lamar.Scanning.Conventions;
using Lamar.Util;
using Microsoft.Extensions.DependencyInjection;

namespace Lamar;

public class ServiceGraph : IDisposable, IAsyncDisposable
{
    private readonly Stack<Instance> _chain = new();
    private readonly object _familyLock = new();

    private readonly IList<Type> _lookingFor = new List<Type>();
    private readonly ServiceRegistry _services;
    private Assembly[] _allAssemblies;
    private ImHashMap<Type, Func<Scope, object>> _byType = ImHashMap<Type, Func<Scope, object>>.Empty;

    private ImHashMap<Type, ServiceFamily> _families = ImHashMap<Type, ServiceFamily>.Empty;

    private bool _inPlanning;


    private ServiceGraph(IServiceCollection services, Scope rootScope, AssemblyScanner[] scanners)
    {
        _services = services as ServiceRegistry ?? new ServiceRegistry(services);
        Scanners = scanners;
        RootScope = rootScope;
        organize(_services);
    }

    public ServiceGraph(IServiceCollection services, Scope rootScope)
    {
        var (registry, scanners) = ScanningExploder.ExplodeSynchronously(services);

        Scanners = scanners;

        _services = registry;

        RootScope = rootScope;

        organize(_services);
    }

    public Scope RootScope { get; }

    private ISetterPolicy[] setterPolicies { get; set; }

    public IDecoratorPolicy[] DecoratorPolicies { get; private set; } = new IDecoratorPolicy[0];

    public IInstancePolicy[] InstancePolicies { get; set; }

    public IFamilyPolicy[] FamilyPolicies { get; private set; }

    public IServiceCollection Services => _services;

    public IReadOnlyDictionary<Type, ServiceFamily> Families => _families.ToDictionary();

    internal AssemblyScanner[] Scanners { get; private set; } = new AssemblyScanner[0];

    // Lamar 17 follows MS DI: the container never disposes an object it did not create. Objects
    // registered with AddSingleton(instance), For<T>().Use(object) or For<T>().Add(object) are the
    // caller's to dispose. Lamar 16 disposed them here with the root container, which broke any object
    // shared between two containers, such as two WebApplicationFactory hosts in one test run
    public ValueTask DisposeAsync()
    {
        return ValueTask.CompletedTask;
    }

    public void Dispose()
    {
    }


    public static async Task<ServiceGraph> BuildAsync(IServiceCollection services, Scope rootScope)
    {
        var (registry, scanners) = await ScanningExploder.Explode(services);

        return new ServiceGraph(registry, rootScope, scanners);
    }

    private void organize(ServiceRegistry services)
    {
        DecoratorPolicies = services.FindAndRemovePolicies<IDecoratorPolicy>();

        FamilyPolicies = services.FindAndRemovePolicies<IFamilyPolicy>()
            .Concat(new IFamilyPolicy[]
            {
                new EnumerablePolicy(),
                new FuncOrLazyPolicy(),
                new CloseGenericFamilyPolicy(),
                new ConcreteFamilyPolicy(),
                new EmptyFamilyPolicy()
            })
            .ToArray();


        setterPolicies = services.FindAndRemovePolicies<ISetterPolicy>();
        InstancePolicies = services.FindAndRemovePolicies<IInstancePolicy>();

        var policies = services.FindAndRemovePolicies<IRegistrationPolicy>();
        foreach (var policy in policies) policy.Apply(services);


        services.Add(new ScopeInstance<Scope>());
        services.Add(new ScopeInstance<IServiceProvider>());
        services.Add(new ScopeInstance<IServiceContext>());

        services.Add(new ScopeInstance<IContainer>());
        services.Add(new RootScopeInstance<IServiceScopeFactory>());

        // Built in MS DI services that ActivatorUtilities, minimal APIs and others look for
        services.Add(new ScopeInstance<IServiceProviderIsService>());
        services.Add(new ScopeInstance<IServiceProviderIsKeyedService>());
    }

    internal bool ShouldBeSet(PropertyInfo property)
    {
        return property.HasAttribute<SetterPropertyAttribute>() || setterPolicies.Any(x => x.Matches(property));
    }

    internal void Inject(Type serviceType, object @object)
    {
        _byType = _byType.AddOrUpdate(serviceType, s => @object);
    }


    public void Initialize()
    {
        organizeIntoFamilies(_services);
        buildOutMissingResolvers();
        rebuildReferencedAssemblyArray();
    }


    private void rebuildReferencedAssemblyArray()
    {
        _allAssemblies = AllInstances().SelectMany(x => x.ReferencedAssemblies())
            .Distinct().ToArray();
    }


    private void buildOutMissingResolvers()
    {
        if (_inPlanning)
        {
            return;
        }

        _inPlanning = true;

        try
        {
            planResolutionStrategies();
        }
        finally
        {
            _inPlanning = false;
        }
    }


    internal GeneratedAssembly ToGeneratedAssembly(string @namespace = null)
    {
        // TODO -- will need to get at the GenerationRules from somewhere
        var generatedAssembly = new GeneratedAssembly(new GenerationRules(@namespace ?? "Lamar.Generated"));

        generatedAssembly.Rules.Assemblies.Fill(_allAssemblies);

        return generatedAssembly;
    }

    private void resetInstancePlanning()
    {
        foreach (var instance in AllInstances()) instance.Reset();
    }

    private void planResolutionStrategies()
    {
        while (AllInstances().Where(x => !x.ServiceType.IsOpenGeneric()).Any(x => !x.HasPlanned))
        {
            foreach (var instance in AllInstances().Where(x => !x.HasPlanned).ToArray()) instance.CreatePlan(this);
        }
    }

    internal Instance FindInstance(ParameterInfo parameter)
    {
        return FindInstance(parameter, null);
    }

    /// <summary>
    ///     Finds the instance for a constructor parameter, honoring [FromKeyedServices] and Lamar's [Named]
    /// </summary>
    /// <param name="parameter"></param>
    /// <param name="parentKey">The service key of the instance being built, for [FromKeyedServices] with no key</param>
    /// <returns></returns>
    internal Instance FindInstance(ParameterInfo parameter, object parentKey)
    {
        if (TryFindServiceKeyForParameter(parameter, parentKey, out var key))
        {
            return FindKeyedInstance(parameter.ParameterType, key);
        }

        if (parameter.TryGetAttribute<NamedAttribute>(out var att))
        {
            if (att.TypeName.IsNotEmpty())
            {
                var family = _families.Enumerate().ToArray()
                    .FirstOrDefault(x => x.Value.FullNameInCode == att.TypeName);
                return family?.Value.InstanceFor(att.Name);
            }

            return FindInstance(parameter.ParameterType, att.Name);
        }

        return FindDefault(parameter.ParameterType);
    }

    /// <summary>
    ///     The service key a [FromKeyedServices] parameter asks for. False when the parameter is not keyed,
    ///     or when its lookup resolves to the null key, which means the unkeyed service
    /// </summary>
    internal static bool TryFindServiceKeyForParameter(ParameterInfo parameter, object parentKey, out object key)
    {
        key = null;
        if (!parameter.TryGetAttribute<FromKeyedServicesAttribute>(out var att))
        {
            return false;
        }

        key = att.LookupMode switch
        {
            ServiceKeyLookupMode.InheritKey => parentKey,
            ServiceKeyLookupMode.ExplicitKey => att.Key,
            _ => null
        };

        return key != null;
    }

    private void organizeIntoFamilies(IServiceCollection services)
    {
        var serviceFamilies = services
            .Where(x => !x.ServiceType.HasAttribute<JasperFxIgnoreAttribute>())
            .GroupBy(x => x.ServiceType)
            .Select(group => buildFamilyForInstanceGroup(services, group));

        foreach (var family in serviceFamilies)
        {
            _families = _families.AddOrUpdate(family.ServiceType, family);
            _registeredServiceTypes.Add(family.ServiceType);
        }
    }

    private ServiceFamily buildFamilyForInstanceGroup(IServiceCollection services,
        IGrouping<Type, ServiceDescriptor> group)
    {
        if (group.Key.IsGenericType && !group.Key.IsOpenGeneric())
        {
            return buildClosedGenericType(group.Key, services);
        }

        var instances = group
            .Select(Instance.For)
            .ToArray();

        return new ServiceFamily(group.Key, DecoratorPolicies, instances);
    }

    private ServiceFamily buildClosedGenericType(Type serviceType, IServiceCollection services)
    {
        var arguments = serviceType.GetGenericArguments();

        // Registration order across closed and open generic registrations, as MS DI does for
        // IEnumerable<T>. ServiceFamily still prefers an exact closed registration as the default
        var instances = new List<Instance>();
        foreach (var descriptor in services)
        {
            if (descriptor.ServiceType == serviceType)
            {
                if (isKeyedServiceSupported(descriptor))
                {
                    instances.Add(Instance.For(descriptor));
                }
            }
            else if (descriptor.ServiceType.IsOpenGeneric() && serviceType.Closes(descriptor.ServiceType))
            {
                var template = Instance.For(descriptor);

                Instance closed;
                try
                {
                    closed = template.CloseType(serviceType, arguments);
                }
                catch (Exception)
                {
                    closed = null;
                }

                if (closed == null)
                {
                    continue;
                }

                template.CopyKeyTo(closed);
                closed.IsClosedFromOpenGeneric = true;
                instances.Add(closed);
            }
        }

        return new ServiceFamily(serviceType, DecoratorPolicies, instances.ToArray());
    }

    private static bool isKeyedServiceSupported(ServiceDescriptor serviceDescriptor)
    {
        #if NET8_0_OR_GREATER
         return serviceDescriptor.IsKeyedService
                    ? !serviceDescriptor.KeyedImplementationType.IsOpenGeneric()
                    : !serviceDescriptor.ImplementationType.IsOpenGeneric();
        #endif

        return !serviceDescriptor.ImplementationType.IsOpenGeneric();
    }

    public IEnumerable<Instance> AllInstances()
    {
        var serviceFamilies = _families.Enumerate().Select(x => x.Value).Where(x => x != null).ToArray();
        return serviceFamilies.SelectMany(x => x.All).ToArray();
    }

    public bool HasFamily(Type serviceType)
    {
        return _families.Contains(serviceType);
    }

    /// <summary>
    ///     Lamar's named instance lookup: a keyed registration with this string key, else an instance
    ///     with this name, else an AnyKey registration
    /// </summary>
    public Instance FindInstance(Type serviceType, string name)
    {
        var family = ResolveFamily(serviceType);
        var instance = family?.InstanceFor(name);
        if (instance != null || name == null || family == null || !family.HasAnyKeyRegistration)
        {
            return instance;
        }

        lock (_familyLock)
        {
            return family.AnyKeyInstanceFor(name, this);
        }
    }

    /// <summary>
    ///     Finds the instance that answers a keyed request with MS DI semantics. A null key is the unkeyed
    ///     default. Otherwise: the last keyed registration with an equal key, then (for a string key) a Lamar
    ///     named instance, then the last AnyKey registration, then a keyed IEnumerable&lt;T&gt; of the
    ///     element type
    /// </summary>
    public Instance FindKeyedInstance(Type serviceType, object serviceKey)
    {
        if (serviceKey == null)
        {
            return FindDefault(serviceType);
        }

        if (serviceType.IsGenericTypeDefinition)
        {
            return null;
        }

        var family = ResolveFamily(serviceType);

        var instance = family?.KeyedInstanceFor(serviceKey);
        if (instance != null)
        {
            return instance;
        }

        if (serviceKey is string name)
        {
            instance = family?.ExplicitlyNamedInstanceFor(name);
            if (instance != null)
            {
                return instance;
            }
        }

        if (family != null && family.HasAnyKeyRegistration)
        {
            lock (_familyLock)
            {
                instance = family.AnyKeyInstanceFor(serviceKey, this);
                if (instance != null)
                {
                    return instance;
                }
            }
        }

        return findKeyedEnumerable(serviceType, serviceKey);
    }

    private ImHashMap<Type, ImHashMap<object, Instance>> _keyedEnumerables =
        ImHashMap<Type, ImHashMap<object, Instance>>.Empty;

    private Instance findKeyedEnumerable(Type serviceType, object serviceKey)
    {
        if (!isKeyedEnumerableType(serviceType, out var elementType))
        {
            return null;
        }

        if (_keyedEnumerables.TryFind(serviceType, out var byKey) && byKey.TryFind(serviceKey, out var instance))
        {
            return instance;
        }

        lock (_familyLock)
        {
            if (_keyedEnumerables.TryFind(serviceType, out byKey) && byKey.TryFind(serviceKey, out instance))
            {
                return instance;
            }

            var elementFamily = ResolveFamily(elementType);
            var elements = elementFamily?.KeyedInstancesFor(serviceKey) ?? Array.Empty<Instance>();

            // GetKeyedService<T>("name") falls back to a Lamar named instance when nothing is keyed with
            // "name", so GetKeyedServices<T>("name") holds that instance too. That keeps the MS DI rule
            // that GetKeyedService(key) is the last element of GetKeyedServices(key)
            if (elements.Length == 0 && serviceKey is string name &&
                elementFamily?.ExplicitlyNamedInstanceFor(name) is { } named)
            {
                elements = new[] { named };
            }

            var lifetime = elements.All(x => x.Lifetime == ServiceLifetime.Singleton)
                ? ServiceLifetime.Singleton
                : ServiceLifetime.Transient;

            var instanceType = typeof(ArrayInstance<>).MakeGenericType(elementType);
            instance = (Instance)Activator.CreateInstance(instanceType,
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null,
                new object[] { serviceType, elements, lifetime }, null);

            instance.ServiceKey = serviceKey;
            instance.Name = "keyed_" + Instance.NameForKey(serviceKey) + "_" + Interlocked.Increment(ref _keyedEnumerableCount);
            instance.CreatePlan(this);

            byKey ??= ImHashMap<object, Instance>.Empty;
            _keyedEnumerables = _keyedEnumerables.AddOrUpdate(serviceType, byKey.AddOrUpdate(serviceKey, instance));

            return instance;
        }
    }

    private int _keyedEnumerableCount;

    private static bool isKeyedEnumerableType(Type serviceType, out Type elementType)
    {
        elementType = null;
        if (serviceType.IsArray)
        {
            elementType = serviceType.GetElementType();
            return true;
        }

        if (!serviceType.IsConstructedGenericType)
        {
            return false;
        }

        var definition = serviceType.GetGenericTypeDefinition();
        if (definition == typeof(IEnumerable<>) || definition == typeof(IReadOnlyCollection<>) ||
            definition == typeof(IReadOnlyList<>))
        {
            elementType = serviceType.GetGenericArguments()[0];
            return true;
        }

        return false;
    }

    private ImHashMap<Type, ImHashMap<object, Func<Scope, object>>> _byKey =
        ImHashMap<Type, ImHashMap<object, Func<Scope, object>>>.Empty;

    /// <summary>
    ///     The cached resolver for a keyed request, or null if nothing answers it. serviceKey must not be null
    /// </summary>
    public Func<Scope, object> FindKeyedResolver(Type serviceType, object serviceKey)
    {
        if (_byKey.TryFind(serviceType, out var byKey) && byKey.TryFind(serviceKey, out var resolver))
        {
            return resolver;
        }

        lock (_familyLock)
        {
            if (_byKey.TryFind(serviceType, out byKey) && byKey.TryFind(serviceKey, out resolver))
            {
                return resolver;
            }

            var instance = FindKeyedInstance(serviceType, serviceKey);
            resolver = instance?.ToResolver(RootScope);

            byKey ??= ImHashMap<object, Func<Scope, object>>.Empty;
            _byKey = _byKey.AddOrUpdate(serviceType, byKey.AddOrUpdate(serviceKey, resolver));

            return resolver;
        }
    }

    /// <summary>
    ///     IServiceProviderIsKeyedService semantics
    /// </summary>
    public bool IsKeyedService(Type serviceType, object serviceKey)
    {
        if (serviceKey == null)
        {
            return IsService(serviceType);
        }

        // Open generics are not resolvable
        if (serviceType.IsGenericTypeDefinition)
        {
            return false;
        }

        var family = findFamilyByNetCoreRules(serviceType);
        if (family != null)
        {
            if (family.KeyedInstanceFor(serviceKey) != null)
            {
                return true;
            }

            if (!ReferenceEquals(serviceKey, KeyedService.AnyKey) && family.HasAnyKeyRegistration)
            {
                return true;
            }

            if (serviceKey is string name && family.ExplicitlyNamedInstanceFor(name) != null)
            {
                return true;
            }
        }

        // IEnumerable<T> can always be built, as MS DI does
        return serviceType.IsConstructedGenericType && serviceType.GetGenericTypeDefinition() == typeof(IEnumerable<>);
    }

    /// <summary>
    ///     IServiceProviderIsService semantics
    /// </summary>
    public bool IsService(Type serviceType)
    {
        // Open generics are not resolvable
        if (serviceType.IsGenericTypeDefinition)
        {
            return false;
        }

        return CanBeServiceByNetCoreRules(serviceType);
    }

    // The families that answer IServiceProviderIsService and IServiceProviderIsKeyedService, cached apart
    // from _families. Asking whether a type is a service must not change what Lamar resolves for it, and
    // the answer must not depend on what was resolved before it was asked
    private ImHashMap<Type, ServiceFamily> _netCoreFamilies = ImHashMap<Type, ServiceFamily>.Empty;

    // Every service type with a registration of its own, guarded by _familyLock
    private readonly HashSet<Type> _registeredServiceTypes = new();

    private ServiceFamily findFamilyByNetCoreRules(Type serviceType)
    {
        if (_netCoreFamilies.TryFind(serviceType, out var family))
        {
            return family;
        }

        lock (_familyLock)
        {
            if (_netCoreFamilies.TryFind(serviceType, out family))
            {
                return family;
            }

            family = buildFamilyByNetCoreRules(serviceType);
            _netCoreFamilies = _netCoreFamilies.AddOrUpdate(serviceType, family);

            return family;
        }
    }

    // MS DI answers from the registrations alone, so an unregistered concrete type is not a service even
    // though Lamar can build one. A collection Lamar builds (T[], List<T>, IList<T>, ICollection<T>,
    // IReadOnlyList<T>, IReadOnlyCollection<T>) is a service only when its element type is
    private ServiceFamily buildFamilyByNetCoreRules(Type serviceType)
    {
        if (_registeredServiceTypes.Contains(serviceType))
        {
            return ResolveFamily(serviceType);
        }

        if (isLamarCollectionType(serviceType, out var elementType))
        {
            return CanBeServiceByNetCoreRules(elementType) ? ResolveFamily(serviceType) : null;
        }

        return TryToCreateMissingFamilyWithNetCoreRules(serviceType);
    }

    // The collection types EnumerablePolicy builds, other than IEnumerable<T>, which is always a service
    private static bool isLamarCollectionType(Type serviceType, out Type elementType)
    {
        if (serviceType.IsArray)
        {
            elementType = serviceType.GetElementType();
            return true;
        }

        if (serviceType.IsConstructedGenericType && serviceType.GetGenericTypeDefinition() != typeof(IEnumerable<>) &&
            serviceType.IsEnumerable())
        {
            elementType = serviceType.GetGenericArguments()[0];
            return true;
        }

        elementType = null;
        return false;
    }

    public ServiceFamily ResolveFamily(Type serviceType)
    {
        if (_families.TryFind(serviceType, out var family))
        {
            return family;
        }

        lock (_familyLock)
        {
            if (_families.TryFind(serviceType, out family))
            {
                return family;
            }

            return addMissingFamily(serviceType);
        }
    }

    private ServiceFamily addMissingFamily(Type serviceType)
    {
        var family = TryToCreateMissingFamily(serviceType);

        _families = _families.AddOrUpdate(serviceType, family);

        if (!_inPlanning)
        {
            buildOutMissingResolvers();

            if (family != null)
            {
                rebuildReferencedAssemblyArray();
            }
        }

        return family;
    }

    public Func<Scope, object> FindResolver(Type serviceType)
    {
        return _byType.TryFind(serviceType, out var resolver) ? resolver : buildResolver(serviceType);
    }

    // Kept out of FindResolver() on purpose: the singleton resolver below is a lambda that captures
    // serviceType, and the compiler allocates the closure for a captured parameter when the method is
    // entered, so FindResolver() allocated it on every call, cache hits included
    private Func<Scope, object> buildResolver(Type serviceType)
    {
        Func<Scope, object> resolver;

        lock (_familyLock)
        {
            if (_byType.TryFind(serviceType, out resolver))
            {
                return resolver;
            }

            var family = ResolveFamily(serviceType);

            var instance = family.Default;
            if (instance == null)
            {
                resolver = null;
            }
            else if (instance.Lifetime == ServiceLifetime.Singleton)
            {
                var inner = instance.ToResolver(RootScope);
                resolver = s =>
                {
                    var value = inner(s);
                    Inject(serviceType, value);

                    return value;
                };
            }
            else
            {
                resolver = instance.ToResolver(RootScope);
            }

            _byType = _byType.AddOrUpdate(serviceType, resolver);

            return resolver;
        }
    }

    public Instance FindDefault(Type serviceType)
    {
        if (serviceType.ShouldIgnore())
        {
            return null;
        }

        return ResolveFamily(serviceType)?.Default;
    }

    /// <summary>
    ///     Every registration of the service type in registration order, keyed ones included
    /// </summary>
    public Instance[] FindAll(Type serviceType)
    {
        return ResolveFamily(serviceType)?.All ?? Array.Empty<Instance>();
    }

    /// <summary>
    ///     The unkeyed registrations of the service type in registration order. This is what an
    ///     unkeyed IEnumerable&lt;T&gt; contains and what GetAllInstances() returns, as MS DI defines it
    /// </summary>
    public Instance[] FindAllUnkeyed(Type serviceType)
    {
        return ResolveFamily(serviceType)?.Unkeyed ?? Array.Empty<Instance>();
    }

    public bool CouldBuild(Type concreteType, out string message)
    {
        return CouldBuild(concreteType, out message, out _);
    }

    internal bool CouldBuild(Type concreteType, out string message, out ConstructorInfo constructor)
    {
        var constructorInstance = new ConstructorInstance(concreteType, concreteType, ServiceLifetime.Transient);
        foreach (var policy in InstancePolicies) policy.Apply(constructorInstance);

        constructor = constructorInstance.DetermineConstructor(this, out message);


        return constructor != null && message.IsEmpty();
    }

    internal void StartingToPlan(Instance instance)
    {
        if (_chain.Contains(instance))
        {
            throw new InvalidOperationException("Bi-directional dependencies detected:" + Environment.NewLine +
                                                _chain.Select(x => x.ToString()).Join(Environment.NewLine));
        }

        _chain.Push(instance);
    }

    internal void FinishedPlanning()
    {
        _chain.Pop();
    }

    public static ServiceGraph Empty()
    {
        return Scope.Empty().ServiceGraph;
    }

    public static ServiceGraph For(Action<ServiceRegistry> configure)
    {
        var registry = new ServiceRegistry();
        configure(registry);

        return new Scope(registry).ServiceGraph;
    }


    public ServiceFamily TryToCreateMissingFamily(Type serviceType)
    {
        if (_lookingFor.Contains(serviceType))
        {
            throw new InvalidOperationException(
                $"Detected some kind of bi-directional dependency while trying to discover and plan a missing service registration. Examining types: {_lookingFor.Select(x => x.FullNameInCode()).Join(", ")}");
        }

        if (serviceType.ShouldIgnore())
        {
            return new ServiceFamily(serviceType, DecoratorPolicies);
        }

        _lookingFor.Add(serviceType);

        try
        {
            return FamilyPolicies.FirstValue(x => x.Build(serviceType, this));
        }
        finally
        {
            _lookingFor.Remove(serviceType);
        }
    }

    internal ServiceFamily TryToCreateMissingFamilyWithNetCoreRules(Type serviceType)
    {
        if (_lookingFor.Contains(serviceType))
        {
            throw new InvalidOperationException(
                $"Detected some kind of bi-directional dependency while trying to discover and plan a missing service registration. Examining types: {_lookingFor.Select(x => x.FullNameInCode()).Join(", ")}");
        }

        if (serviceType.ShouldIgnore())
        {
            return new ServiceFamily(serviceType, DecoratorPolicies);
        }

        _lookingFor.Add(serviceType);

        try
        {
            // Every way Lamar builds an unregistered service type except building a concrete type, which
            // MS DI never does. The family is only used to answer IsService() and IsKeyedService()
            return FamilyPolicies.Where(x => x is not ConcreteFamilyPolicy)
                .FirstValue(x => x.Build(serviceType, this));
        }
        finally
        {
            _lookingFor.Remove(serviceType);
        }
    }
    
    internal void ClearPlanning()
    {
        _chain.Clear();
    }

    public bool CouldResolve(Type type)
    {
        try
        {
            return FindDefault(type) != null;
        }
        catch (Exception)
        {
            return false;
        }
    }


    public void AppendServices(IServiceCollection services)
    {
        lock (_familyLock)
        {
            var (registry, scanners) = ScanningExploder.ExplodeSynchronously(services);

            Scanners = Scanners.Union(scanners).ToArray();

            var groups = registry
                .Where(x => !x.ServiceType.HasAttribute<JasperFxIgnoreAttribute>())
                .GroupBy(x => x.ServiceType);

            foreach (var group in groups)
            {
                _registeredServiceTypes.Add(group.Key);

                if (_families.TryFind(group.Key, out var family))
                {
                    if (family.Append(group, DecoratorPolicies) == AppendState.NewDefault)
                    {
                        _byType = _byType.Remove(group.Key);
                    }
                }
                else
                {
                    family = buildFamilyForInstanceGroup(services, group);
                    _families = _families.AddOrUpdate(group.Key, family);
                }
            }


            // Keyed lookups are cached by key, so start them over against the new registrations
            _byKey = ImHashMap<Type, ImHashMap<object, Func<Scope, object>>>.Empty;
            _keyedEnumerables = ImHashMap<Type, ImHashMap<object, Instance>>.Empty;

            // and so are the IsService() answers
            _netCoreFamilies = ImHashMap<Type, ServiceFamily>.Empty;

            foreach (var family in _families.Enumerate().Select(x => x.Value).Where(x => x != null))
            {
                family.ResetAnyKeyCopies();
            }

            resetInstancePlanning();

            buildOutMissingResolvers();

            rebuildReferencedAssemblyArray();
        }
    }

    public bool CanBeServiceByNetCoreRules(Type serviceType)
    {
        return findFamilyByNetCoreRules(serviceType)?.Default != null;
    }

    public bool CanBeServiceByNetCoreRules(Type serviceType, string name)
    {
        return IsKeyedService(serviceType, name);
    }
}