namespace Happymeal.UnitTests.Observability;

/// <summary>
/// The tests that start a host with the shared setup. The instrumentation of ASP.NET Core and of the HTTP client
/// listens to the whole process, so the spans of a host (and of the fake servers that a test starts) would show up in
/// the capture of the host of another test that runs at the same time.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ObservabilityCollection
{
    public const string Name = "Observability hosts";
}
