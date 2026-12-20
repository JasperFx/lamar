using System.Collections.Generic;

namespace Lamar.SpecificationTests;

/// <summary>
/// Specification tests Lamar fails today, grouped by cause. Every entry is tracked in
/// https://github.com/JasperFx/lamar/issues/436 and is reported as skipped with its reason.
/// Remove an entry as soon as its test passes.
/// </summary>
public static class KnownGaps
{
    public const string TrackingIssue = "https://github.com/JasperFx/lamar/issues/436";

    private const string Core = nameof(LamarDependencyInjectionSpecificationTests);
    private const string Keyed = nameof(LamarKeyedDependencyInjectionSpecificationTests);

    private const string IsService = "IServiceProviderIsService / IServiceProviderIsKeyedService are not resolvable as services";
    private const string DisposalOrder = "scoped disposables are not disposed in reverse order of creation";
    private const string StructDefaults = "value-type constructor defaults are not boxed in the compiled resolver";
    private const string MixedGenericOrder = "IEnumerable<T> does not keep registration order across open and closed generics";
    private const string KeyedBecomesDefault = "a keyed registration becomes the unkeyed default (#424)";
    private const string KeyedEnumerables = "keyed IEnumerable<T> and KeyedService.AnyKey are not supported (#432)";
    private const string StringKeys = "service keys are stringified into instance names; null keys, [ServiceKey] and [FromKeyedServices] lookup modes break";
    private const string ExceptionTypes = "missing keyed services throw Lamar exceptions instead of InvalidOperationException";

    private static readonly Dictionary<(string TestClass, string Method), string> Gaps = new()
    {
        [(Core, "BuiltInServicesWithIsServiceReturnsTrue")] = IsService,
        [(Core, "ClosedGenericsWithIsService")] = IsService,
        [(Core, "ExplicitServiceRegisterationWithIsService")] = IsService,
        [(Core, "IEnumerableWithIsServiceAlwaysReturnsTrue")] = IsService,
        [(Core, "OpenGenericsWithIsService")] = IsService,
        [(Core, "TypeActivatorCreateInstanceUsesLongestAvailableConstructor")] = IsService,
        [(Keyed, "ClosedGenericsWithIsKeyedService")] = IsService,
        [(Keyed, "ExplicitServiceRegistrationWithIsKeyedService")] = IsService,
        [(Keyed, "IEnumerableWithIsKeyedServiceAlwaysReturnsTrue")] = IsService,
        [(Keyed, "NonKeyedServiceWithIsKeyedService")] = IsService,
        [(Keyed, "OpenGenericsWithIsKeyedService")] = IsService,
        [(Keyed, "BuiltInServicesWithIsKeyedServiceOnlyReturnTrueForNullServiceKey")] = IsService, // net11.0 (spec 11.0.1) only

        [(Core, "DisposesInReverseOrderOfCreation")] = DisposalOrder,

        [(Core, "TypeActivatorWorksWithCtorWithOptionalArgs_WithStructDefaults")] = StructDefaults,

        [(Core, "ResolvesMixedOpenClosedGenericsAsEnumerable")] = MixedGenericOrder,

        [(Keyed, "CreateServiceWithKeyedParameter")] = KeyedBecomesDefault,
        [(Keyed, "ResolveKeyedScopedFromScopeServiceProvider")] = KeyedBecomesDefault,
        [(Keyed, "ResolveKeyedService")] = KeyedBecomesDefault,
        [(Keyed, "ResolveKeyedServiceSingletonFactory")] = KeyedBecomesDefault,
        [(Keyed, "ResolveKeyedServiceSingletonFactoryWithAnyKey")] = KeyedBecomesDefault,
        [(Keyed, "ResolveKeyedServiceSingletonInstance")] = KeyedBecomesDefault,
        [(Keyed, "ResolveKeyedServiceSingletonInstanceWithAnyKey")] = KeyedBecomesDefault,
        [(Keyed, "ResolveKeyedServiceSingletonInstanceWithKeyInjection")] = KeyedBecomesDefault,
        [(Keyed, "ResolveKeyedServiceSingletonInstanceWithKeyedParameter")] = KeyedBecomesDefault,
        [(Keyed, "ResolveKeyedServiceSingletonType")] = KeyedBecomesDefault,
        [(Keyed, "ResolveKeyedServiceTransientFactory")] = KeyedBecomesDefault,
        [(Keyed, "ResolveKeyedServiceTransientType")] = KeyedBecomesDefault,
        [(Keyed, "ResolveKeyedServiceTransientTypeWithAnyKey")] = KeyedBecomesDefault,
        [(Keyed, "ResolveKeyedSingletonFromInjectedServiceProvider")] = KeyedBecomesDefault,
        [(Keyed, "ResolveKeyedSingletonFromScopeServiceProvider")] = KeyedBecomesDefault,
        [(Keyed, "ResolveKeyedTransientFromInjectedServiceProvider")] = KeyedBecomesDefault,
        [(Keyed, "ResolveKeyedTransientFromScopeServiceProvider")] = KeyedBecomesDefault,
        [(Keyed, "CombinationalRegistration")] = KeyedBecomesDefault,

        [(Keyed, "ResolveKeyedGenericServices")] = KeyedEnumerables,
        [(Keyed, "ResolveKeyedServices")] = KeyedEnumerables,
        [(Keyed, "ResolveKeyedServicesAnyKey")] = KeyedEnumerables,
        [(Keyed, "ResolveKeyedServicesAnyKeyConsistency")] = KeyedEnumerables,
        [(Keyed, "ResolveKeyedServicesAnyKeyConsistencyWithAnyKeyRegistration")] = KeyedEnumerables,
        [(Keyed, "ResolveKeyedServicesAnyKeyOrdering")] = KeyedEnumerables,
        [(Keyed, "ResolveKeyedServicesAnyKeyWithAnyKeyRegistration")] = KeyedEnumerables,
        [(Keyed, "ResolveKeyedServicesSingletonInstanceWithAnyKey")] = KeyedEnumerables,
        [(Keyed, "ResolveWithAnyKeyQuery_Constructor")] = KeyedEnumerables,
        [(Keyed, "ResolveWithAnyKeyQuery_Constructor_Duplicates")] = KeyedEnumerables,
        [(Keyed, "ResolveWithAnyKeyQuery_InstanceProvided")] = KeyedEnumerables,
        [(Keyed, "ResolveWithAnyKeyQuery_InstanceProvided_Duplicates")] = KeyedEnumerables,

        [(Keyed, "ResolveKeyedServiceWithFromServiceKeyAttribute")] = StringKeys,
        [(Keyed, "ResolveKeyedServiceWithFromServiceKeyAttribute_NotFound")] = StringKeys,
        [(Keyed, "ResolveKeyedServiceWithFromServiceKeyAttribute_NotFound_WithUnkeyed")] = StringKeys,
        [(Keyed, "ResolveNonKeyedService")] = StringKeys,
        [(Keyed, "ResolveNullKeyedService")] = StringKeys,
        [(Keyed, "ResolveUnkeyedServiceWithFromServiceKeyAttributeWithNullKey")] = StringKeys,
        [(Keyed, "ResolveKeyedServiceSingletonFactoryWithAnyKeyIgnoreWrongType")] = StringKeys,

        [(Keyed, "ResolveRequiredKeyedServiceThrowsIfNotFound")] = ExceptionTypes,
        [(Keyed, "ResolveKeyedServiceWithKeyedParameter_MissingRegistration_FirstParameter")] = ExceptionTypes,
        [(Keyed, "ResolveKeyedServiceWithKeyedParameter_MissingRegistration_SecondParameter")] = ExceptionTypes,
        [(Keyed, "ResolveKeyedServiceWithKeyedParameter_MissingRegistrationButWithUnkeyedService")] = ExceptionTypes,
    };

    /// <summary>
    /// The skip reason for a known gap, or null when the test should run
    /// </summary>
    public static string ReasonFor(string testClassName, string methodName)
    {
        var shortName = testClassName.Substring(testClassName.LastIndexOf('.') + 1);
        return Gaps.TryGetValue((shortName, methodName), out var reason)
            ? $"Known Lamar gap: {reason}. Tracked in {TrackingIssue}"
            : null;
    }
}
