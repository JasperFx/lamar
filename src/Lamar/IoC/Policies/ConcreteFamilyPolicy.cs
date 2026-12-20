using System;
using System.Linq;
using System.Reflection;
using JasperFx.Core.Reflection;
using Lamar.IoC.Instances;
using Microsoft.Extensions.DependencyInjection;

namespace Lamar;

internal class ConcreteFamilyPolicy : IFamilyPolicy
{
    public ServiceFamily Build(Type type, ServiceGraph serviceGraph)
    {
        if (type.IsGenericTypeDefinition)
        {
            return null;
        }

        if (!type.IsConcrete())
        {
            return null;
        }

        // MS DI never builds an unregistered value type, and ActivatorUtilities relies on getting
        // null back for a struct parameter so that it can use the parameter default
        if (type.IsValueType)
        {
            return null;
        }


        if (!IsReallyPublic(type))
        {
            return null;
        }

        if (serviceGraph.CouldBuild(type, out var message, out var constructor))
        {
            // A type whose constructor asks for keyed services is meant to be registered, so Lamar does not
            // build it on the fly (MS DI never builds an unregistered type at all)
            if (constructor.GetParameters().Any(x => x.IsDefined(typeof(FromKeyedServicesAttribute))))
            {
                return new ServiceFamily(type, new IDecoratorPolicy[0])
                {
                    CannotBeResolvedMessage =
                        $"{type.FullNameInCode()} is not registered, and Lamar does not build an unregistered concrete type whose constructor takes [FromKeyedServices] parameters. Register it explicitly"
                };
            }

            return new ServiceFamily(type, serviceGraph.DecoratorPolicies,
                new ConstructorInstance(type, type, ServiceLifetime.Transient));
        }

        var empty = new ServiceFamily(type, new IDecoratorPolicy[0]);
        empty.CannotBeResolvedMessage = message;

        return empty;
    }

    public static bool IsReallyPublic(Type type)
    {
        if (type.IsPublic)
        {
            return true;
        }

        if (type.MemberType == MemberTypes.NestedType)
        {
            return IsReallyPublic(type.ReflectedType);
        }

        return false;
    }
}