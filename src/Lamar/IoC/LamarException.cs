using System;

namespace Lamar.IoC;

/// <summary>
///     Base exception for Lamar resolution and configuration failures. As of Lamar 17 this derives from
///     <see cref="InvalidOperationException" />, which is what Microsoft.Extensions.DependencyInjection
///     consumers expect from a container that cannot resolve a service
/// </summary>
public class LamarException : InvalidOperationException
{
    public LamarException(string message) : base(message)
    {
    }

    public LamarException(string message, Exception innerException) : base(message, innerException)
    {
    }
}