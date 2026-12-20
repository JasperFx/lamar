using System;
using System.Collections.Generic;
using System.Linq;
using ImTools;
using JasperFx.Core;
using JasperFx.Core.Reflection;
using Lamar.IoC.Instances;
using Microsoft.Extensions.DependencyInjection;

namespace Lamar;

public class ServiceFamily
{
    private readonly Dictionary<string, Instance> _instances = new();

    public ServiceFamily(Type serviceType, IDecoratorPolicy[] decoratorPolicies, params Instance[] instances)
    {
        if (!serviceType.IsOpenGeneric())
        {
            // First pass, see if you need to apply any decorators first
            instances = applyDecorators(decoratorPolicies, instances).ToArray();
        }

        foreach (var instance in instances)
        {
            instance.IsOnlyOneOfServiceType = false;
        }

        if (instances.Length == 1)
        {
            instances[0].IsOnlyOneOfServiceType = true;
        }

        ServiceType = serviceType;

        makeNamesUnique(instances);

        foreach (var instance in instances) _instances.Add(instance.Name, instance);

        All = instances;
        Unkeyed = selectUnkeyed(instances);
        Default = selectDefault(instances);

        FullNameInCode = serviceType.FullNameInCode();
    }

    public Type ServiceType { get; }

    public string FullNameInCode { get; }

    // Has to be in order here
    public Instance[] All { get; private set; }

    /// <summary>
    ///     The unkeyed registrations in registration order: exactly the elements of an unkeyed
    ///     IEnumerable&lt;T&gt;, and what GetAllInstances() resolves. Keyed registrations, AnyKey ones
    ///     included, are left out as MS DI does. Lamar named instances are unkeyed, so they are in it
    /// </summary>
    public Instance[] Unkeyed { get; private set; }

    /// <summary>
    ///     The instance resolved for an unkeyed request of the service type: the last unkeyed
    ///     registration. A keyed registration is never the default
    /// </summary>
    public Instance Default { get; private set; }

    public IReadOnlyDictionary<string, Instance> Instances => _instances;

    // Used internally to explain why the service type cannot be resolved
    public string CannotBeResolvedMessage { get; set; }

    private IEnumerable<IDecoratorPolicy> allDecoratorPolicies(IDecoratorPolicy[] decoratorPolicies)
    {
        foreach (var decoratorPolicy in decoratorPolicies) yield return decoratorPolicy;

        yield return MaybeIntercepted.Instance;
    }

    private IEnumerable<Instance> applyDecorators(IDecoratorPolicy[] decoratorPolicies, Instance[] instances)
    {
        foreach (var instance in instances)
        {
            var current = instance;

            var originalName = instance.Name;
            var originalLifetime = instance.Lifetime;


            foreach (var decoratorPolicy in allDecoratorPolicies(decoratorPolicies))
            {
                if (decoratorPolicy.TryWrap(current, out var wrapped))
                {
                    wrapped.Lifetime = originalLifetime;
                    wrapped.Name = originalName;
                    wrapped.IsExplicitlyNamed = current.IsExplicitlyNamed;
                    wrapped.ServiceKey = current.ServiceKey;
                    wrapped.IsClosedFromOpenGeneric = current.IsClosedFromOpenGeneric;

                    current.Lifetime = ServiceLifetime.Transient;

                    current = wrapped;
                }
            }

            yield return current;
        }
    }


    public AppendState Append(ObjectInstance instance, IDecoratorPolicy[] decoration)
    {
        return Append(new Instance[] { instance }, decoration);
    }

    public AppendState Append(IEnumerable<ServiceDescriptor> services, IDecoratorPolicy[] decoration)
    {
        var instances = services.Select(Instance.For).ToArray();

        return Append(instances, decoration);
    }

    public AppendState Append(Instance[] instances, IDecoratorPolicy[] decoration)
    {
        instances = applyDecorators(decoration, instances).ToArray();

        var currentDefault = Default;
        var previousByName = new Dictionary<string, Instance>(_instances);

        var all = All.Concat(instances).ToArray();
        makeNamesUnique(all);

        // A new instance that takes over a name from an earlier one must not inherit that name's slot
        // in the object cache, or it would be handed the earlier instance's singleton
        foreach (var instance in instances)
        {
            if (previousByName.TryGetValue(instance.Name, out var previous) && !ReferenceEquals(previous, instance))
            {
                instance.MoveToNewCacheSlot();
            }
        }

        _instances.Clear();

        foreach (var instance in all)
        {
            while (_instances.ContainsKey(instance.Name))
            {
                instance.Name += "_2";
            }

            _instances.Add(instance.Name, instance);
        }

        foreach (var instance in all) instance.IsOnlyOneOfServiceType = false;

        if (all.Length == 1)
        {
            all[0].IsOnlyOneOfServiceType = true;
        }

        All = all;
        Unkeyed = selectUnkeyed(all);
        Default = selectDefault(all);


        if (currentDefault == null && Default != null)
        {
            return AppendState.NewDefault;
        }

        return currentDefault == Default ? AppendState.SameDefault : AppendState.NewDefault;
    }

    private static Instance[] selectUnkeyed(Instance[] instances)
    {
        return instances.Where(x => !x.IsKeyedService).ToArray();
    }

    // The last unkeyed registration wins. For a closed generic service type, an exact closed
    // registration beats one closed from an open generic registration, as it does in MS DI
    private static Instance selectDefault(Instance[] instances)
    {
        var unkeyed = instances.Where(x => !x.IsKeyedService).ToArray();
        var @default = unkeyed.LastOrDefault(x => !x.IsClosedFromOpenGeneric) ?? unkeyed.LastOrDefault();

        foreach (var instance in instances) instance.IsDefault = ReferenceEquals(instance, @default);

        return @default;
    }

    public override string ToString()
    {
        return $"{nameof(ServiceType)}: {ServiceType.FullNameInCode()}";
    }

    /// <summary>
    ///     Finds an instance by name for Lamar's named instance API. A keyed registration whose key is
    ///     this string comes first (the last one wins), then an instance with this name
    /// </summary>
    /// <param name="name"></param>
    /// <returns></returns>
    public Instance InstanceFor(string name)
    {
        if (name == null)
        {
            return null;
        }

        var keyed = KeyedInstanceFor(name);
        if (keyed != null)
        {
            return keyed;
        }

        return _instances.TryGetValue(name, out var instance)
            ? instance
            : _instances.Values.ToArray().FirstOrDefault(x => x.Name == name);
    }

    private ImHashMap<object, Instance> _anyKeyCopies = ImHashMap<object, Instance>.Empty;

    /// <summary>
    ///     The last keyed registration whose key equals serviceKey. AnyKey registrations are not
    ///     matched unless serviceKey is itself <see cref="KeyedService.AnyKey" />
    /// </summary>
    public Instance KeyedInstanceFor(object serviceKey)
    {
        if (serviceKey == null)
        {
            return null;
        }

        for (var i = All.Length - 1; i >= 0; i--)
        {
            var instance = All[i];
            if (instance.IsKeyedService && serviceKey.Equals(instance.ServiceKey))
            {
                return instance;
            }
        }

        return null;
    }

    /// <summary>
    ///     Every keyed registration that answers an IEnumerable&lt;T&gt; request for serviceKey, in registration
    ///     order. <see cref="KeyedService.AnyKey" /> matches every keyed registration; AnyKey registrations
    ///     themselves are never included
    /// </summary>
    public Instance[] KeyedInstancesFor(object serviceKey)
    {
        if (serviceKey == null)
        {
            return All.Where(x => !x.IsKeyedService).ToArray();
        }

        var isAnyKey = ReferenceEquals(serviceKey, KeyedService.AnyKey);

        return All.Where(x => x.IsKeyedService && !x.IsAnyKeyRegistration &&
                              (isAnyKey || serviceKey.Equals(x.ServiceKey))).ToArray();
    }

    /// <summary>
    ///     A Lamar named instance (named with Named() or [InstanceName]) that answers a keyed request
    ///     for this string key. Keyed registrations are matched by key, not here
    /// </summary>
    internal Instance ExplicitlyNamedInstanceFor(string name)
    {
        return _instances.TryGetValue(name, out var instance) && instance.IsExplicitlyNamed &&
               !instance.IsKeyedService
            ? instance
            : null;
    }

    internal bool HasAnyKeyRegistration => All.Any(x => x.IsAnyKeyRegistration);

    /// <summary>
    ///     The copy of the last <see cref="KeyedService.AnyKey" /> registration made for serviceKey, built and
    ///     planned on first use. Null if there is no AnyKey registration
    /// </summary>
    internal Instance AnyKeyInstanceFor(object serviceKey, ServiceGraph services)
    {
        if (serviceKey == null || ReferenceEquals(serviceKey, KeyedService.AnyKey))
        {
            return null;
        }

        if (_anyKeyCopies.TryFind(serviceKey, out var copy))
        {
            return copy;
        }

        var template = All.LastOrDefault(x => x.IsAnyKeyRegistration);
        if (template == null)
        {
            return null;
        }

        // The caller (ServiceGraph) holds its family lock here, which also guards planning
        var keyName = Instance.NameForKey(serviceKey) ?? "key";
        var name = template.Name + "_" + keyName;
        var suffix = 1;
        while (_instances.ContainsKey(name) || _anyKeyNames.Contains(name))
        {
            name = template.Name + "_" + keyName + "_" + ++suffix;
        }

        copy = template.CloneForKey(serviceKey, name);
        if (copy == null)
        {
            // This kind of Instance cannot be copied per key, so every key gets the registration itself
            return template;
        }

        _anyKeyNames.Add(name);
        copy.CreatePlan(services);

        _anyKeyCopies = _anyKeyCopies.AddOrUpdate(serviceKey, copy);

        return copy;
    }

    private readonly HashSet<string> _anyKeyNames = new();

    internal void ResetAnyKeyCopies()
    {
        _anyKeyCopies = ImHashMap<object, Instance>.Empty;
        _anyKeyNames.Clear();
    }

    // Instances that share a name get unique names. When the name was given by the user with Named(),
    // the last registration keeps it, so a lookup by that name finds the last one, the
    // same way the last unnamed registration is the default (#224, #343). The earlier ones stay
    // registered under new names. Instances named by Lamar and keyed instances are all renamed; keyed
    // lookups go by the key, not the name
    private static void makeNamesUnique(Instance[] instances)
    {
        var duplicates = instances
            .GroupBy(x => x.Name)
            .Select(x => x.ToArray())
            .Where(x => x.Length > 1)
            .ToArray();

        if (duplicates.Length == 0)
        {
            return;
        }

        var taken = new HashSet<string>(instances.Select(x => x.Name));

        foreach (var array in duplicates)
        {
            var last = array[array.Length - 1];
            var lastKeepsName = last.IsExplicitlyNamed && !last.IsKeyedService;
            var count = lastKeepsName ? array.Length - 1 : array.Length;

            var suffix = 0;
            for (var i = 0; i < count; i++)
            {
                string name;
                do
                {
                    name = array[i].Name + ++suffix;
                } while (taken.Contains(name));

                taken.Add(name);
                array[i].Name = name;
            }
        }
    }


    /// <summary>
    ///     If the ServiceType is an open generic type, this method will create a
    ///     closed type copy of this PluginFamily
    /// </summary>
    /// <param name="serviceType"></param>
    /// <param name="decoration"></param>
    /// <param name="templateTypes"></param>
    /// <returns></returns>
    public ServiceFamily CreateTemplatedClone(Type serviceType, IDecoratorPolicy[] decoration, Type[] templateTypes)
    {
        if (!ServiceType.IsGenericType)
        {
            throw new InvalidOperationException($"{ServiceType.FullNameInCode()} is not an open generic type");
        }

        var instances = _instances.Values.ToArray().Select(x =>
        {
            var clone = x.CloseType(serviceType, templateTypes);
            if (clone == null)
            {
                return null;
            }

            clone.Name = x.Name;
            clone.IsExplicitlyNamed = x.IsExplicitlyNamed;
            clone.ServiceKey = x.ServiceKey;
            clone.IsClosedFromOpenGeneric = true;
            return clone;
        }).Where(x => x != null).ToArray();

        return new ServiceFamily(serviceType, decoration, instances);
    }
}

public enum AppendState
{
    NewDefault,
    SameDefault
}