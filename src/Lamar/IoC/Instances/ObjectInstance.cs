using System;
using JasperFx.CodeGeneration.Model;
using JasperFx.Core.Reflection;
using Lamar.IoC.Frames;
using Microsoft.Extensions.DependencyInjection;

namespace Lamar.IoC.Instances;

public class ObjectInstance : Instance, IDisposable
{
    public ObjectInstance(Type serviceType, object service) : base(serviceType, service?.GetType() ?? serviceType,
        ServiceLifetime.Singleton)
    {
        Service = service;
        Name = service?.GetType().NameInCode() ?? serviceType.NameInCode();
        Hash = GetHashCode();
    }

    public object Service { get; }

    public void Dispose()
    {
        (Service as IDisposable)?.Dispose();
    }

    public static ObjectInstance For<T>(T @object)
    {
        return new ObjectInstance(typeof(T), @object);
    }


    public override Variable CreateVariable(BuildMode mode, ResolverVariables variables, bool isRoot)
    {
        return new InjectedServiceField(this);
    }

    public override Func<Scope, object> ToResolver(Scope topScope)
    {
        return s => Service;
    }

    public override object Resolve(Scope scope)
    {
        return Service;
    }

    public override object QuickResolve(Scope scope)
    {
        return Service;
    }

    public override Variable CreateInlineVariable(ResolverVariables variables)
    {
        return new Setter(ServiceType, inlineSetterName())
        {
            InitialValue = Service
        };
    }

    protected override Instance cloneForKey(object key)
    {
        return new ObjectInstance(ServiceType, Service);
    }

    public override string ToString()
    {
        return "User Supplied Object";
    }
}