namespace Notes.Tests.Unit;

/// <summary>
/// The tests that check that something doesn't take long. They run one after the other once all others are done, as those would make them slow.
/// </summary>
[CollectionDefinition(nameof(TimedTests), DisableParallelization = true)]
public sealed class TimedTests;
