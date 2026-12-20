using System.Collections.Generic;

namespace Lamar.SpecificationTests;

/// <summary>
/// Specification tests Lamar is known to fail, each reported as skipped with its reason. The original
/// gaps were tracked in https://github.com/JasperFx/lamar/issues/436 and are all fixed in Lamar 17.0.
/// Remove an entry as soon as its test passes.
/// </summary>
public static class KnownGaps
{
    public const string TrackingIssue = "https://github.com/JasperFx/lamar/issues/436";

    // Every specification test passes on both target frameworks as of Lamar 17.0. Add an entry here,
    // keyed by (test class short name, method name), only for a known gap that is tracked in an issue:
    //
    //     [("LamarKeyedDependencyInjectionSpecificationTests", "SomeTest")] = "what is wrong (#issue)",
    private static readonly Dictionary<(string TestClass, string Method), string> Gaps = new();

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
