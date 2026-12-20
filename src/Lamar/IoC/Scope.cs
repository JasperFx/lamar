using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using ImTools;
using JasperFx.CodeGeneration;
using JasperFx.CodeGeneration.Model;
using JasperFx.Core;
using JasperFx.Core.Reflection;
using JasperFx.Core.TypeScanning;
using Lamar.Diagnostics;
using Lamar.IoC.Diagnostics;
using Lamar.IoC.Frames;
using Lamar.IoC.Instances;
using Microsoft.Extensions.DependencyInjection;

namespace Lamar.IoC;

#region sample_Scope-Declarations

public class Scope : IServiceContext, IServiceProviderIsKeyedService

    #endregion

{
    protected bool _hasDisposed;

    // don't build this if you don't need it
    private Dictionary<Type, object> _injected;

    internal ImHashMap<int, object> Services = ImHashMap<int, object>.Empty;

    public Scope(IServiceCollection services)
    {
        Root = this;

        ServiceGraph = new ServiceGraph(services, this);

        ServiceGraph.Initialize();
    }

    protected Scope()
    {
    }

    public Scope(ServiceGraph serviceGraph, Scope root)
    {
        ServiceGraph = serviceGraph;
        Root = root ?? throw new ArgumentNullException(nameof(root));
    }

    public Scope Root { get; protected set; }


    public DisposalLock DisposalLock { get; set; } = DisposalLock.Unlocked;

    internal ServiceGraph ServiceGraph { get; set; }


    // Disposables in order of creation, so they can be disposed in reverse order. Allocated on
    // first use and guarded by its own lock, which is only taken when a disposable is tracked
    private List<IDisposable> _disposables;
    private readonly object _disposablesLock = new();

    /// <summary>
    ///     A snapshot of the disposable objects this scope tracks, in the order they were created.
    ///     They are disposed in reverse order of creation when the scope is disposed
    /// </summary>
    public IReadOnlyList<IDisposable> Disposables
    {
        get
        {
            lock (_disposablesLock)
            {
                return _disposables?.ToArray() ?? Array.Empty<IDisposable>();
            }
        }
    }

    internal IEnumerable<IDisposable> AllDisposables => Disposables;

    internal void AddDisposable(IDisposable disposable)
    {
        lock (_disposablesLock)
        {
            (_disposables ??= new List<IDisposable>()).Add(disposable);
        }
    }

    // Takes the tracked disposables in reverse order of creation, without duplicates, and lets go
    // of them so that nothing the scope tracked is kept alive after it is disposed
    private IDisposable[] takeDisposablesForDisposal()
    {
        List<IDisposable> disposables;
        lock (_disposablesLock)
        {
            disposables = _disposables;
            _disposables = null;
        }

        if (disposables == null || disposables.Count == 0)
        {
            return Array.Empty<IDisposable>();
        }

        var seen = new HashSet<IDisposable>(ReferenceEqualityComparer.Instance);
        var ordered = new List<IDisposable>(disposables.Count);
        for (var i = disposables.Count - 1; i >= 0; i--)
        {
            if (seen.Add(disposables[i]))
            {
                ordered.Add(disposables[i]);
            }
        }

        return ordered.ToArray();
    }

    public IServiceProvider ServiceProvider => this;


    public IModel Model => new QueryModel(this);

    public virtual void Dispose()
    {
        if (DisposalLock == DisposalLock.ThrowOnDispose)
        {
            throw new InvalidOperationException(
                "This Container has DisposalLock = DisposalLock.ThrowOnDispose and cannot be disposed until the lock is cleared");
        }

        if (_hasDisposed)
        {
            return;
        }

        _hasDisposed = true;

        var distinctDisposables = takeDisposablesForDisposal();

        if (DisposalLock == DisposalLock.Ignore)
        {
            return;
        }

        foreach (var disposable in distinctDisposables) disposable.SafeDispose();
    }

    public virtual async ValueTask DisposeAsync()
    {
        if (DisposalLock == DisposalLock.ThrowOnDispose)
        {
            throw new InvalidOperationException(
                "This Container has DisposalLock = DisposalLock.ThrowOnDispose and cannot be disposed until the lock is cleared");
        }

        if (_hasDisposed)
        {
            return;
        }

        _hasDisposed = true;

        var distinctDisposables = takeDisposablesForDisposal();

        if (DisposalLock == DisposalLock.Ignore)
        {
            return;
        }

        foreach (var disposable in distinctDisposables)
        {
            if (disposable is IAsyncDisposable asyncDisposable)
            {
                try
                {
                    await asyncDisposable.DisposeAsync();
                }
                catch (Exception)
                {
                    // Yup, don't let that go out
                }
            }
            else
            {
                disposable.SafeDispose();
            }
        }
    }

    /// <summary>
    ///     IServiceProvider.GetService(). Returns null for a service that is not registered. A registered
    ///     service that cannot be built throws an <see cref="InvalidOperationException" /> as MS DI does, with
    ///     Lamar's own exception as the inner exception
    /// </summary>
    public object GetService(Type serviceType)
    {
        try
        {
            return TryGetInstance(serviceType);
        }
        catch (LamarException e)
        {
            throw asServiceProviderException(e);
        }
    }

    // The MS DI facing methods throw exactly InvalidOperationException, which the MS DI specification
    // asserts. Lamar's own API keeps throwing LamarException (which derives from it)
    private static InvalidOperationException asServiceProviderException(LamarException e)
    {
        return new InvalidOperationException(e.Message, e);
    }

    public T GetInstance<T>()
    {
        return (T)GetInstance(typeof(T));
    }

    public T GetInstance<T>(string name)
    {
        return (T)GetInstance(typeof(T), name);
    }

    public object GetInstance(Type serviceType)
    {
        assertNotDisposed();
        var resolver = ServiceGraph.FindResolver(serviceType);

        if (resolver == null)
        {
            if (ServiceGraph.Families.TryGetValue(serviceType, out var family))
            {
                if (family.CannotBeResolvedMessage.IsNotEmpty())
                {
                    throw new LamarMissingRegistrationException(family);
                }
            }

            throw new LamarMissingRegistrationException(serviceType);
        }

        return resolver(this);
    }

    public object GetInstance(Type serviceType, string name)
    {
        assertNotDisposed();

        var instance = ServiceGraph.FindInstance(serviceType, name);
        if (instance == null)
        {
            throw new LamarMissingRegistrationException(serviceType, name);
        }

        return instance.Resolve(this);
    }

    public T TryGetInstance<T>()
    {
        return (T)(TryGetInstance(typeof(T)) ?? default(T));
    }

    public T TryGetInstance<T>(string name)
    {
        return (T)(TryGetInstance(typeof(T), name) ?? default(T));
    }

    public object TryGetInstance(Type serviceType)
    {
        assertNotDisposed();
        return ServiceGraph.FindResolver(serviceType)?.Invoke(this);
    }

    public object TryGetInstance(Type serviceType, string name)
    {
        assertNotDisposed();
        var instance = ServiceGraph.FindInstance(serviceType, name);
        return instance?.Resolve(this);
    }

    public T QuickBuild<T>()
    {
        return (T)QuickBuild(typeof(T));
    }

    public object QuickBuild(Type objectType)
    {
        assertNotDisposed();

        if (!objectType.IsConcrete())
        {
            throw new InvalidOperationException("Type must be concrete");
        }

        var constructorInstance = new ConstructorInstance(objectType, objectType, ServiceLifetime.Transient);
        var ctor = constructorInstance.DetermineConstructor(ServiceGraph, out var message);
        var setters = constructorInstance.FindSetters(ServiceGraph);

        if (ctor == null)
        {
            throw new InvalidOperationException(message);
        }

        var dependencies = ctor.GetParameters().Select(x =>
        {
            var instance = ServiceGraph.FindInstance(x);

            if (instance == null)
            {
                throw new InvalidOperationException(
                    $"Cannot QuickBuild type {objectType.FullNameInCode()} because Lamar cannot determine how to build required dependency {x.ParameterType.FullNameInCode()}");
            }

            try
            {
                return instance.QuickResolve(this);
            }
            catch (Exception)
            {
                // #sadtrombone, do it the heavy way instead
                return instance.Resolve(this);
            }
        }).ToArray();

        var service = ctor.Invoke(dependencies);
        foreach (var setter in setters) setter.ApplyQuickBuildProperties(service, this);

        return service;
    }

    public IReadOnlyList<T> QuickBuildAll<T>()
    {
        assertNotDisposed();
        return ServiceGraph.FindAll(typeof(T)).Where(x => !x.IsAnyKeyRegistration).Select(x => x.QuickResolve(this))
            .OfType<T>().ToList();
    }

    public IReadOnlyList<T> GetAllInstances<T>()
    {
        assertNotDisposed();
        return ServiceGraph.FindAll(typeof(T)).Where(x => !x.IsAnyKeyRegistration).Select(x => x.Resolve(this))
            .OfType<T>().ToList();
    }

    public IEnumerable GetAllInstances(Type serviceType)
    {
        assertNotDisposed();
        return ServiceGraph.FindAll(serviceType).Where(x => !x.IsAnyKeyRegistration).Select(x => x.Resolve(this))
            .ToArray();
    }


    public string WhatDoIHave(Type serviceType = null, Assembly assembly = null, string @namespace = null,
        string typeName = null)
    {
        assertNotDisposed();

        var writer = new WhatDoIHaveWriter(Model);
        return writer.GetText(new ModelQuery
        {
            Assembly = assembly,
            Namespace = @namespace,
            ServiceType = serviceType,
            TypeName = typeName
        });
    }

    public string HowDoIBuild(Type serviceType = null, Assembly assembly = null, string @namespace = null,
        string typeName = null)
    {
        assertNotDisposed();

        var writer = new WhatDoIHaveWriter(Model);
        return writer.GetText(new ModelQuery
        {
            Assembly = assembly,
            Namespace = @namespace,
            ServiceType = serviceType,
            TypeName = typeName
        }, display: WhatDoIHaveDisplay.BuildPlan);
    }

    /// <summary>
    ///     Returns a textual report of all the assembly scanners used to build up this Container
    /// </summary>
    /// <returns></returns>
    public string WhatDidIScan()
    {
        assertNotDisposed();

        var scanners = Model.Scanners;

        if (!scanners.Any())
        {
            return "No type scanning in this Container";
        }

        using (var writer = new StringWriter())
        {
            writer.WriteLine("All Scanners");
            writer.WriteLine("================================================================");

            scanners.Each(scanner =>
            {
                scanner.Describe(writer);

                writer.WriteLine();
                writer.WriteLine();
            });

            var failed = TypeRepository.FailedAssemblies();
            if (failed.Any())
            {
                writer.WriteLine();
                writer.WriteLine("Assemblies that failed in the call to Assembly.GetExportedTypes()");
                failed.Each(assem => { writer.WriteLine("* " + assem.Record.Name); });
            }
            else
            {
                writer.WriteLine("No problems were encountered in exporting types from Assemblies");
            }

            return writer.ToString();
        }
    }

    public IServiceVariableSource CreateServiceVariableSource()
    {
        return new ServiceVariableSource(ServiceGraph);
    }

    public bool IsService(Type serviceType)
    {
        return ServiceGraph.IsService(serviceType);
    }

    public bool IsKeyedService(Type serviceType, object serviceKey)
    {
        return ServiceGraph.IsKeyedService(serviceType, serviceKey);
    }

    public static Scope Empty()
    {
        return new Scope(new ServiceRegistry());
    }

    /// <summary>
    ///     Asserts that this container is not disposed yet.
    /// </summary>
    /// <exception cref="ObjectDisposedException">If the container is disposed.</exception>
    protected void assertNotDisposed()
    {
        if (!_hasDisposed)
        {
            return;
        }

        throw new ObjectDisposedException("This Container has been disposed");
    }

    public void BuildUp(object target)
    {
        var objectType = target.GetType();
        var constructorInstance = new ConstructorInstance(objectType, objectType, ServiceLifetime.Transient);
        var setters = constructorInstance.FindSetters(ServiceGraph);

        foreach (var setter in setters) setter.ApplyQuickBuildProperties(target, this);
    }

    public string GenerateCodeWithInlineServices(GeneratedAssembly assembly)
    {
        return assembly.GenerateCode(new ServiceVariableSource(ServiceGraph));
    }

    public virtual void Inject(Type serviceType, object @object, bool replace)
    {
        if (!serviceType.IsAssignableFrom(@object.GetType()))
        {
            throw new InvalidOperationException($"{serviceType} is not assignable from {@object.GetType()}");
        }

        if (_injected == null)
        {
            _injected = new Dictionary<Type, object>();
        }

        if (replace)
        {
            _injected[serviceType] = @object;
        }

        else
        {
            _injected.Add(serviceType, @object);
        }
    }

    public void Inject<T>(T @object)
    {
        Inject(typeof(T), @object, false);
    }

    public void Inject<T>(T @object, bool replace = false)
    {
        Inject(typeof(T), @object, replace);
    }

    public T GetInjected<T>()
    {
        return (T)(_injected?.ContainsKey(typeof(T)) ?? false ? _injected[typeof(T)] : null);
    }

    /// <summary>
    ///     Some bookkeeping here. Tracks this to the scope's disposable tracking *if* it is disposable
    /// </summary>
    /// <param name="object"></param>
    public void TryAddDisposable(object @object)
    {
        switch (@object)
        {
            case IDisposable disposable:
                AddDisposable(disposable);
                break;
            case IAsyncDisposable a:
                AddDisposable(new AsyncDisposableWrapper(a));
                break;
        }
    }

    public Func<string, T> FactoryByNameFor<T>()
    {
        return GetInstance<T>;
    }

    public Func<T> FactoryFor<T>()
    {
        return GetInstance<T>;
    }

    public Lazy<T> LazyFor<T>()
    {
        return new Lazy<T>(GetInstance<T>);
    }
    
    public object GetKeyedService(Type serviceType, object serviceKey)
    {
        assertNotDisposed();

        // A null key means the unkeyed service, as in MS DI
        if (serviceKey == null)
        {
            return TryGetInstance(serviceType);
        }

        assertNotAnyKeyForSingleService(serviceType, serviceKey);

        try
        {
            return ServiceGraph.FindKeyedResolver(serviceType, serviceKey)?.Invoke(this);
        }
        catch (LamarException e)
        {
            throw asServiceProviderException(e);
        }
    }

    public object GetRequiredKeyedService(Type serviceType, object serviceKey)
    {
        assertNotDisposed();

        try
        {
            if (serviceKey == null)
            {
                return GetInstance(serviceType);
            }

            assertNotAnyKeyForSingleService(serviceType, serviceKey);

            var resolver = ServiceGraph.FindKeyedResolver(serviceType, serviceKey);
            if (resolver == null)
            {
                throw new LamarMissingRegistrationException(serviceType, serviceKey);
            }

            return resolver(this);
        }
        catch (LamarException e)
        {
            throw asServiceProviderException(e);
        }
    }

    // KeyedService.AnyKey can only be used to ask for IEnumerable<T>
    private static void assertNotAnyKeyForSingleService(Type serviceType, object serviceKey)
    {
        if (ReferenceEquals(serviceKey, KeyedService.AnyKey) &&
            !(serviceType.IsGenericType && serviceType.GetGenericTypeDefinition() == typeof(IEnumerable<>)))
        {
            throw new InvalidOperationException(
                $"KeyedService.AnyKey cannot be used to resolve a single service of {serviceType.FullNameInCode()}. Use it with IEnumerable<T> to get every keyed service");
        }
    }
}