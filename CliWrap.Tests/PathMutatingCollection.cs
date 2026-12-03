using Xunit;

namespace CliWrap.Tests;

// Tests that change the process-wide PATH run in this collection, so they don't run in
// parallel and restore PATH while another one still needs its directory on it.
[CollectionDefinition(Name, DisableParallelization = true)]
public class PathMutatingCollection
{
    public const string Name = "PATH mutation";
}
