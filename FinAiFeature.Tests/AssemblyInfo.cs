using Xunit;

// DatesRepositorio (and related services) keep process-wide static state;
// parallel test classes race on it. Run tests serially.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
