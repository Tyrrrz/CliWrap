using System;
using System.IO;
using System.Threading.Tasks;
using AwesomeAssertions;
using CliWrap;

namespace CliWrap.Tests;

public class StreamSpecs
{
    // `SimplexStream` is internal and is not reachable from the public API on its own,
    // so the instance is created through reflection.
    private static Stream CreatePipeStream()
    {
        var type = typeof(Cli).Assembly.GetType("CliWrap.Utils.SimplexStream", throwOnError: true)!;

        return (Stream)Activator.CreateInstance(type, nonPublic: true)!;
    }

    [Test]
    public async Task I_can_flush_a_pipe_stream_without_getting_an_exception()
    {
        // Arrange
        using var stream = CreatePipeStream();

        // Act & assert
        stream.Invoking(s => s.Flush()).Should().NotThrow();
        await stream.Invoking(s => s.FlushAsync()).Should().NotThrowAsync();
    }
}
