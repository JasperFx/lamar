using System;
using Xunit.Abstractions;
using Xunit.Sdk;

[assembly: Xunit.TestFramework("Lamar.SpecificationTests.KnownGapsTestFramework", "Lamar.SpecificationTests")]

namespace Lamar.SpecificationTests;

/// <summary>
/// The specification tests are inherited from Microsoft's abstract base classes, so a failing one
/// cannot carry its own [Fact(Skip = ...)]. This framework reports every test in
/// <see cref="KnownGaps"/> as skipped, with the gap's reason, and discovers everything else as usual.
/// Set LAMAR_SPEC_RUN_ALL=1 to run the known gaps too.
/// </summary>
public class KnownGapsTestFramework : XunitTestFramework
{
    public KnownGapsTestFramework(IMessageSink messageSink) : base(messageSink)
    {
    }

    protected override ITestFrameworkDiscoverer CreateDiscoverer(IAssemblyInfo assemblyInfo)
    {
        return new KnownGapsDiscoverer(assemblyInfo, SourceInformationProvider, DiagnosticMessageSink);
    }
}

public class KnownGapsDiscoverer : XunitTestFrameworkDiscoverer
{
    private static readonly bool RunAll = Environment.GetEnvironmentVariable("LAMAR_SPEC_RUN_ALL") == "1";

    public KnownGapsDiscoverer(IAssemblyInfo assemblyInfo, ISourceInformationProvider sourceProvider,
        IMessageSink diagnosticMessageSink) : base(assemblyInfo, sourceProvider, diagnosticMessageSink)
    {
    }

    protected override bool FindTestsForMethod(ITestMethod testMethod, bool includeSourceInformation,
        IMessageBus messageBus, ITestFrameworkDiscoveryOptions discoveryOptions)
    {
        var reason = RunAll ? null : KnownGaps.ReasonFor(testMethod.TestClass.Class.Name, testMethod.Method.Name);
        if (reason == null)
        {
            return base.FindTestsForMethod(testMethod, includeSourceInformation, messageBus, discoveryOptions);
        }

        var testCase = new KnownGapTestCase(DiagnosticMessageSink, discoveryOptions.MethodDisplayOrDefault(),
            discoveryOptions.MethodDisplayOptionsOrDefault(), testMethod, reason);

        return ReportDiscoveredTestCase(testCase, includeSourceInformation, messageBus);
    }
}

/// <summary>
/// One skipped test case standing for a whole known-gap test method, theories included
/// </summary>
public class KnownGapTestCase : XunitTestCase
{
    private string _reason;

    [Obsolete("Called by the de-serializer; should only be called by deriving classes for de-serialization purposes")]
    public KnownGapTestCase()
    {
    }

    public KnownGapTestCase(IMessageSink diagnosticMessageSink, TestMethodDisplay defaultMethodDisplay,
        TestMethodDisplayOptions defaultMethodDisplayOptions, ITestMethod testMethod, string reason)
        : base(diagnosticMessageSink, defaultMethodDisplay, defaultMethodDisplayOptions, testMethod)
    {
        _reason = reason;
    }

    protected override string GetSkipReason(IAttributeInfo factAttribute)
    {
        return _reason;
    }

    public override void Serialize(IXunitSerializationInfo data)
    {
        base.Serialize(data);
        data.AddValue("KnownGapReason", _reason);
    }

    public override void Deserialize(IXunitSerializationInfo data)
    {
        _reason = data.GetValue<string>("KnownGapReason");
        base.Deserialize(data);
    }
}
