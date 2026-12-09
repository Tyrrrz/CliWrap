using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using CliWrap.Buffered;
using CliWrap.Tests.Dummy.Commands.Shared;
using PowerKit;
using PowerKit.Extensions;

namespace CliWrap.Tests;

public class PipingSpecs
{
    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_pipe_the_stdin_from_an_async_anonymous_source(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd =
            PipeSource.Create(
                async (destination, cancellationToken) =>
                    await destination.WriteAsync("Hello world!"u8.ToArray(), cancellationToken)
            ) | Cli.Wrap(Dummy.Program.FilePath).WithArguments("echo stdin");

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.StandardOutput.Trim().Should().Be("Hello world!");
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_pipe_the_stdin_from_an_anonymous_source(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd =
            PipeSource.Create(destination => destination.Write("Hello world!"u8))
            | Cli.Wrap(Dummy.Program.FilePath).WithArguments("echo stdin");

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.StandardOutput.Trim().Should().Be("Hello world!");
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_pipe_the_stdin_from_a_stream(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var stream = new MemoryStream("Hello world!"u8.ToArray());

        var cmd = stream | Cli.Wrap(Dummy.Program.FilePath).WithArguments("echo stdin");

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.StandardOutput.Trim().Should().Be("Hello world!");
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_pipe_the_stdin_from_a_file(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var file = TempFile.Create();
        await File.WriteAllTextAsync(file.Path, "Hello world!", cancellationToken);

        var cmd =
            PipeSource.FromFile(file.Path)
            | Cli.Wrap(Dummy.Program.FilePath).WithArguments("echo stdin");

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.StandardOutput.Trim().Should().Be("Hello world!");
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_pipe_the_stdin_from_a_file_handle(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var file = TempFile.Create();
        await File.WriteAllTextAsync(file.Path, "Hello world!", cancellationToken);
        using var fileHandle = File.OpenHandle(file.Path);

        var cmd =
            PipeSource.FromFile(fileHandle)
            | Cli.Wrap(Dummy.Program.FilePath).WithArguments("echo stdin");

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.StandardOutput.Trim().Should().Be("Hello world!");
        fileHandle.IsClosed.Should().BeFalse();
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_pipe_the_stdin_from_memory(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var data = new ReadOnlyMemory<byte>("Hello world!"u8.ToArray());

        var cmd = data | Cli.Wrap(Dummy.Program.FilePath).WithArguments("echo stdin");

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.StandardOutput.Trim().Should().Be("Hello world!");
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_pipe_the_stdin_from_a_byte_array(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var data = "Hello world!"u8.ToArray();

        var cmd = data | Cli.Wrap(Dummy.Program.FilePath).WithArguments("echo stdin");

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.StandardOutput.Trim().Should().Be("Hello world!");
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_pipe_the_stdin_from_a_string(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = "Hello world!" | Cli.Wrap(Dummy.Program.FilePath).WithArguments("echo stdin");

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.StandardOutput.Trim().Should().Be("Hello world!");
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_pipe_the_stdin_from_another_command(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd =
            Cli.Wrap(Dummy.Program.FilePath)
                .WithArguments(["generate binary", "--length", "100000"])
            | Cli.Wrap(Dummy.Program.FilePath).WithArguments("length stdin");

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.StandardOutput.Trim().Should().Be("100000");
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_pipe_the_stdin_from_another_command_with_a_transform(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd =
            PipeSource.FromCommand(
                Cli.Wrap(Dummy.Program.FilePath)
                    .WithArguments(["generate binary", "--length", "100000"]),
                // Transform: take the first 5000 bytes and discard the rest
                async (source, destination, cancellationToken) =>
                {
                    using var buffer = MemoryPool<byte>.Shared.Rent(5000);
                    await source.ReadAtLeastAsync(buffer.Memory, 5000, false, cancellationToken);
                    await destination.WriteAsync(buffer.Memory[..5000], cancellationToken);
                }
            ) | Cli.Wrap(Dummy.Program.FilePath).WithArguments("length stdin");

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.StandardOutput.Trim().Should().Be("5000");
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_pipe_the_stdin_from_a_chain_of_commands(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd =
            "Hello world"
            | Cli.Wrap(Dummy.Program.FilePath).WithArguments("echo stdin")
            | Cli.Wrap(Dummy.Program.FilePath).WithArguments(["echo stdin", "--length", "5"])
            | Cli.Wrap(Dummy.Program.FilePath).WithArguments("length stdin");

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.StandardOutput.Trim().Should().Be("5");
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_pipe_the_stdout_into_an_async_anonymous_target(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var stream = new MemoryStream();

        var cmd =
            Cli.Wrap(Dummy.Program.FilePath)
                .WithArguments(["generate binary", "--length", "100000"])
            | PipeTarget.Create(
                async (origin, cancellationToken) =>
                    await origin.CopyToAsync(stream, cancellationToken)
            );

        // Act
        await cmd.ExecuteAsync(cancellationToken);

        // Assert
        stream.Length.Should().Be(100_000);
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_pipe_the_stdout_into_an_anonymous_target(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var stream = new MemoryStream();

        var cmd =
            Cli.Wrap(Dummy.Program.FilePath)
                .WithArguments(["generate binary", "--length", "100000"])
            | PipeTarget.Create(origin => origin.CopyTo(stream));

        // Act
        await cmd.ExecuteAsync(cancellationToken);

        // Assert
        stream.Length.Should().Be(100_000);
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_pipe_the_stdout_into_a_stream(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var stream = new MemoryStream();

        var cmd =
            Cli.Wrap(Dummy.Program.FilePath)
                .WithArguments(["generate binary", "--length", "100000"]) | stream;

        // Act
        await cmd.ExecuteAsync(cancellationToken);

        // Assert
        stream.Length.Should().Be(100_000);
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_pipe_the_stdout_into_a_file(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var file = TempFile.Create();

        var cmd =
            Cli.Wrap(Dummy.Program.FilePath)
                .WithArguments(["generate binary", "--length", "100000"])
            | PipeTarget.ToFile(file.Path);

        // Act
        await cmd.ExecuteAsync(cancellationToken);

        // Assert
        File.Exists(file.Path).Should().BeTrue();
        new FileInfo(file.Path).Length.Should().Be(100_000);
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_pipe_the_stdout_into_a_file_handle(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var file = TempFile.Create();
        using var fileHandle = File.OpenHandle(
            file.Path,
            FileMode.Create,
            FileAccess.Write,
            FileShare.Read
        );

        var cmd =
            Cli.Wrap(Dummy.Program.FilePath)
                .WithArguments(["generate binary", "--length", "100000"])
            | PipeTarget.ToFile(fileHandle);

        // Act
        await cmd.ExecuteAsync(cancellationToken);

        // Assert
        File.Exists(file.Path).Should().BeTrue();
        new FileInfo(file.Path).Length.Should().Be(100_000);
        fileHandle.IsClosed.Should().BeFalse();
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_pipe_the_stdout_into_a_string_builder(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var buffer = new StringBuilder();

        var cmd = Cli.Wrap(Dummy.Program.FilePath).WithArguments(["echo", "Hello world!"]) | buffer;

        // Act
        await cmd.ExecuteAsync(cancellationToken);

        // Assert
        buffer.ToString().Trim().Should().Be("Hello world!");
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_pipe_the_stdout_line_by_line_into_an_async_delegate(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var stdOutLines = new List<string>();

        var cmd =
            Cli.Wrap(Dummy.Program.FilePath).WithArguments(["generate text", "--lines", "1000"])
            | (
                async line =>
                {
                    await Task.Yield();
                    stdOutLines.Add(line);
                }
            );

        // Act
        await cmd.ExecuteAsync(cancellationToken);

        // Assert
        stdOutLines.Should().HaveCount(1000);
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_pipe_the_stdout_line_by_line_into_an_async_delegate_with_cancellation(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var stdOutLines = new List<string>();

        var cmd =
            Cli.Wrap(Dummy.Program.FilePath).WithArguments(["generate text", "--lines", "1000"])
            | (
                async (line, cancellationToken) =>
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await Task.Yield();
                    stdOutLines.Add(line);
                }
            );

        // Act
        await cmd.ExecuteAsync(cancellationToken);

        // Assert
        stdOutLines.Should().HaveCount(1000);
    }

    [Test, Timeout(15000)]
    [Arguments(LineBreak.LineFeed)]
    [Arguments(LineBreak.CaretReturn)]
    [Arguments(LineBreak.CaretReturnLineFeed)]
    public async Task I_can_execute_a_command_and_pipe_the_stdout_line_by_line_into_a_delegate(
        LineBreak lineBreak,
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var stdOutLines = new List<string>();

        var cmd =
            Cli.Wrap(Dummy.Program.FilePath)
                .WithArguments([
                    "generate text",
                    "--lines",
                    "1000",
                    "--line-break",
                    lineBreak.ToString(),
                ]) | stdOutLines.Add;

        // Act
        await cmd.ExecuteAsync(cancellationToken);

        // Assert
        stdOutLines.Should().HaveCount(1000).And.OnlyContain(line => line.Length == 100);
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_pipe_the_stdout_line_by_line_into_a_delegate_without_skipping_empty_lines(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var stdOutLines = new List<string>();

        var cmd =
            "Foo\n\nBar\r\rBaz\n\rQux"
            | Cli.Wrap(Dummy.Program.FilePath).WithArguments(["echo stdin"])
            | stdOutLines.Add;

        // Act
        await cmd.ExecuteAsync(cancellationToken);

        // Assert
        stdOutLines.Should().Equal(["Foo", "", "Bar", "", "Baz", "", "Qux"]);
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_pipe_the_stdout_and_stderr_into_separate_streams(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var stdOut = new MemoryStream();
        using var stdErr = new MemoryStream();

        var cmd =
            Cli.Wrap(Dummy.Program.FilePath)
                .WithArguments(["generate binary", "--target", "both", "--length", "100000"])
            | (stdOut, stdErr);

        // Act
        await cmd.ExecuteAsync(cancellationToken);

        // Assert
        stdOut.Length.Should().Be(100_000);
        stdErr.Length.Should().Be(100_000);
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_pipe_the_stdout_and_stderr_into_string_builders(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var stdOutBuffer = new StringBuilder();
        var stdErrBuffer = new StringBuilder();

        var cmd =
            Cli.Wrap(Dummy.Program.FilePath)
                .WithArguments(["echo", "Hello world!", "--target", "both"])
            | (stdOutBuffer, stdErrBuffer);

        // Act
        await cmd.ExecuteAsync(cancellationToken);

        // Assert
        stdOutBuffer.ToString().Trim().Should().Be("Hello world!");
        stdErrBuffer.ToString().Trim().Should().Be("Hello world!");
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_pipe_the_stdout_and_stderr_line_by_line_into_separate_async_delegates(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var stdOutLines = new List<string>();
        var stdErrLines = new List<string>();

        async Task HandleStdOutAsync(string line)
        {
            await Task.Yield();
            stdOutLines.Add(line);
        }

        async Task HandleStdErrAsync(string line)
        {
            await Task.Yield();
            stdErrLines.Add(line);
        }

        var cmd =
            Cli.Wrap(Dummy.Program.FilePath)
                .WithArguments(["generate text", "--target", "both", "--lines", "1000"])
            | (HandleStdOutAsync, HandleStdErrAsync);

        // Act
        await cmd.ExecuteAsync(cancellationToken);

        // Assert
        stdOutLines.Should().HaveCount(1000);
        stdErrLines.Should().HaveCount(1000);
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_pipe_the_stdout_and_stderr_line_by_line_into_separate_async_delegates_with_cancellation(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var stdOutLines = new List<string>();
        var stdErrLines = new List<string>();

        async Task HandleStdOutAsync(string line, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Yield();
            stdOutLines.Add(line);
        }

        async Task HandleStdErrAsync(string line, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Yield();
            stdErrLines.Add(line);
        }

        var cmd =
            Cli.Wrap(Dummy.Program.FilePath)
                .WithArguments(["generate text", "--target", "both", "--lines", "1000"])
            | (HandleStdOutAsync, HandleStdErrAsync);

        // Act
        await cmd.ExecuteAsync(cancellationToken);

        // Assert
        stdOutLines.Should().HaveCount(1000);
        stdErrLines.Should().HaveCount(1000);
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_pipe_the_stdout_and_stderr_line_by_line_into_separate_delegates(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var stdOutLines = new List<string>();
        var stdErrLines = new List<string>();

        var cmd =
            Cli.Wrap(Dummy.Program.FilePath)
                .WithArguments(["generate text", "--target", "both", "--lines", "1000"])
            | (_ => stdOutLines.Add(_), _ => stdErrLines.Add(_));

        // Act
        await cmd.ExecuteAsync(cancellationToken);

        // Assert
        stdOutLines.Should().HaveCount(1000);
        stdErrLines.Should().HaveCount(1000);
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_pipe_the_stdout_into_multiple_targets(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var stream1 = new MemoryStream();
        using var stream2 = new MemoryStream();
        using var stream3 = new MemoryStream();

        var cmd =
            Cli.Wrap(Dummy.Program.FilePath)
                .WithArguments(["generate binary", "--length", "100000"])
            | PipeTarget.Merge(
                PipeTarget.ToStream(stream1),
                PipeTarget.ToStream(stream2),
                PipeTarget.ToStream(stream3)
            );

        // Act
        await cmd.ExecuteAsync(cancellationToken);

        // Assert
        stream1.Length.Should().Be(100_000);
        stream2.Length.Should().Be(100_000);
        stream3.Length.Should().Be(100_000);
        stream1.ToArray().Should().Equal(stream2.ToArray());
        stream2.ToArray().Should().Equal(stream3.ToArray());
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_pipe_the_stdout_into_multiple_streams_with_a_large_buffer(
        CancellationToken cancellationToken
    )
    {
        // https://github.com/Tyrrrz/CliWrap/issues/81

        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithArguments([
                "generate binary",
                "--length",
                "1000000",
                // Buffer needs to be >= BufferSizes.Stream to fail
                "--buffer",
                "100000",
            ]);

        // Act
        using var mergedStream1 = new MemoryStream();
        using var mergedStream2 = new MemoryStream();
        await (
            cmd
            | PipeTarget.Merge(
                PipeTarget.ToStream(mergedStream1),
                PipeTarget.ToStream(mergedStream2)
            )
        ).ExecuteAsync(cancellationToken);

        // Assert

        // Run without merging to get the expected byte array (random seed is constant)
        using var unmergedStream = new MemoryStream();
        await (cmd | PipeTarget.ToStream(unmergedStream)).ExecuteAsync(cancellationToken);

        unmergedStream.Length.Should().Be(1_000_000);
        mergedStream1.ToArray().Should().Equal(unmergedStream.ToArray());
        mergedStream2.ToArray().Should().Equal(unmergedStream.ToArray());
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_pipe_the_stdout_into_multiple_targets_and_not_hang_on_large_stdout_if_one_of_the_targets_throws_an_exception(
        CancellationToken cancellationToken
    )
    {
        // https://github.com/Tyrrrz/CliWrap/issues/212

        // Arrange
        var cmd =
            Cli.Wrap(Dummy.Program.FilePath)
                .WithArguments(["generate binary", "--length", "100000"])
            | PipeTarget.Merge(
                PipeTarget.ToStream(Stream.Null),
                PipeTarget.ToDelegate(_ => throw new Exception("Expected exception."))
            );

        // Act
        var act = async () => await cmd.ExecuteAsync(cancellationToken);

        // Assert
        (await act.Should().ThrowAsync<Exception>())
            .Which.Message.Should()
            .Contain("Expected exception.");
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_pipe_the_stdout_into_multiple_targets_and_not_hang_if_one_of_them_reads_past_the_end_of_stream(
        CancellationToken cancellationToken
    )
    {
        // https://github.com/Tyrrrz/CliWrap/issues/346

        // Arrange
        var cmd =
            Cli.Wrap(Dummy.Program.FilePath).WithArguments(["generate binary", "--length", "4096"])
            | PipeTarget.Merge(
                PipeTarget.Create(
                    async (stream, cancellationToken) =>
                    {
                        using var buffer = MemoryPool<byte>.Shared.Rent(4096);

                        // Read the whole stream
                        while (await stream.ReadAsync(buffer.Memory, cancellationToken) > 0) { }

                        // Try to read again (this should not hang)
                        var finalBytesRead = await stream.ReadAsync(
                            buffer.Memory,
                            cancellationToken
                        );

                        finalBytesRead.Should().Be(0);
                    }
                ),
                PipeTarget.ToStream(Stream.Null)
            );

        // Act & assert
        await cmd.ExecuteAsync(cancellationToken);
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_pipe_the_stdout_into_a_hierarchy_of_targets(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var stream1 = new MemoryStream();
        using var stream2 = new MemoryStream();
        using var stream3 = new MemoryStream();
        using var stream4 = new MemoryStream();

        var cmd =
            Cli.Wrap(Dummy.Program.FilePath)
                .WithArguments(["generate binary", "--length", "100000"])
            | PipeTarget.Merge(
                PipeTarget.ToStream(stream1),
                PipeTarget.Merge(
                    PipeTarget.ToStream(stream2),
                    PipeTarget.Merge(PipeTarget.ToStream(stream3), PipeTarget.ToStream(stream4))
                )
            );

        // Act
        await cmd.ExecuteAsync(cancellationToken);

        // Assert
        stream1.Length.Should().Be(100_000);
        stream2.Length.Should().Be(100_000);
        stream3.Length.Should().Be(100_000);
        stream4.Length.Should().Be(100_000);
        stream1.ToArray().Should().Equal(stream2.ToArray());
        stream2.ToArray().Should().Equal(stream3.ToArray());
        stream3.ToArray().Should().Equal(stream4.ToArray());
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_with_buffering_and_also_pipe_the_stdout_into_a_stream(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var stream = new MemoryStream();

        var cmd =
            Cli.Wrap(Dummy.Program.FilePath).WithArguments(["generate text", "--length", "100000"])
            | stream;

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        stream.Seek(0, SeekOrigin.Begin);
        using var streamReader = new StreamReader(stream);
        var streamContent = await streamReader.ReadToEndAsync(cancellationToken);

        result.StandardOutput.Should().Be(streamContent);
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_with_buffering_and_also_pipe_the_stdout_into_a_delegate(
        CancellationToken cancellationToken
    )
    {
        // https://github.com/Tyrrrz/CliWrap/issues/75

        // Arrange
        var delegateLines = new List<string>();

        var cmd =
            Cli.Wrap(Dummy.Program.FilePath).WithArguments(["generate text", "--lines", "1000"])
            | delegateLines.Add;

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        delegateLines
            .Should()
            .Equal(
                result.StandardOutput.Split(
                    Environment.NewLine,
                    StringSplitOptions.RemoveEmptyEntries
                )
            );
    }

    [Test, Timeout(15000)]
    public async Task I_can_try_to_execute_a_command_and_get_an_error_if_the_pipe_source_throws_an_exception(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd =
            PipeSource.FromFile("non-existing-file.txt")
            | Cli.Wrap(Dummy.Program.FilePath).WithArguments("echo stdin");

        // Act
        var act = async () => await cmd.ExecuteAsync(cancellationToken);

        // Assert
        await act.Should().ThrowAsync<Exception>();
    }

    [Test, Timeout(15000)]
    public async Task I_can_try_to_execute_a_command_and_get_an_error_if_the_pipe_target_throws_an_exception(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd =
            Cli.Wrap(Dummy.Program.FilePath)
                .WithArguments(["generate binary", "--length", "100000"])
            | PipeTarget.ToFile("non-existing-directory/file.txt");

        // Act
        var act = async () => await cmd.ExecuteAsync(cancellationToken);

        // Assert
        await act.Should().ThrowAsync<Exception>();
    }

    [Test, Timeout(15000)]
    public async Task I_can_try_to_execute_a_command_and_not_hang_on_large_stdout_if_the_pipe_target_throws_an_exception(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithArguments(["generate binary", "--length", "100000"])
            .WithStandardOutputPipe(
                PipeTarget.Create(async (_, _) => throw new Exception("Expected exception."))
            );

        // Act
        var act = async () => await cmd.ExecuteAsync(cancellationToken);

        // Assert
        (await act.Should().ThrowAsync<Exception>())
            .Which.Message.Should()
            .Contain("Expected exception.");
    }

    [Test, Timeout(15000)]
    public async Task I_can_try_to_execute_a_command_and_have_it_finish_early_if_the_pipe_target_throws_an_exception(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithArguments(["sleep", "00:00:20"])
            .WithStandardOutputPipe(
                PipeTarget.Create(async (_, _) => throw new Exception("Expected exception."))
            );

        // Act
        var task = cmd.ExecuteAsync(cancellationToken);
        var act = async () => await task;

        // Assert
        (await act.Should().ThrowAsync<Exception>())
            .Which.Message.Should()
            .Contain("Expected exception.");

        Process.IsRunning(task.ProcessId).Should().BeFalse();
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_not_hang_if_the_process_expects_stdin_but_none_is_provided(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath).WithArguments("echo stdin");

        // Act
        await cmd.ExecuteAsync(cancellationToken);
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_not_hang_if_the_process_expects_stdin_but_empty_data_is_provided(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd =
            Array.Empty<byte>() | Cli.Wrap(Dummy.Program.FilePath).WithArguments("echo stdin");

        // Act
        await cmd.ExecuteAsync(cancellationToken);
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_not_hang_if_the_process_only_partially_consumes_stdin(
        CancellationToken cancellationToken
    )
    {
        // https://github.com/Tyrrrz/CliWrap/issues/74

        // Arrange
        var random = new Random(1234567);

        var cmd =
            PipeSource.Create(
                async (destination, cancellationToken) =>
                {
                    using var buffer = MemoryPool<byte>.Shared.Rent(256);
                    while (true)
                    {
                        random.NextBytes(buffer.Memory.Span);
                        await destination.WriteAsync(buffer.Memory, cancellationToken);
                    }
                }
            )
            | Cli.Wrap(Dummy.Program.FilePath).WithArguments(["echo stdin", "--length", "100000"]);

        // Act & assert
        await cmd.ExecuteAsync(cancellationToken);
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_not_hang_if_the_process_does_not_consume_stdin(
        CancellationToken cancellationToken
    )
    {
        // https://github.com/Tyrrrz/CliWrap/issues/74

        // Arrange
        var cmd =
            PipeSource.Create(
                async (_, cancellationToken) =>
                {
                    // Not infinite, but long enough
                    await Task.Delay(TimeSpan.FromSeconds(20), cancellationToken);
                }
            ) | Cli.Wrap(Dummy.Program.FilePath).WithArguments(["echo stdin", "--length", "0"]);

        // Act & assert
        await cmd.ExecuteAsync(cancellationToken);
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_not_hang_if_the_process_does_not_consume_stdin_even_if_the_source_cannot_be_canceled(
        CancellationToken cancellationToken
    )
    {
        // https://github.com/Tyrrrz/CliWrap/issues/74

        // Arrange
        var cmd =
            PipeSource.Create(
                async (_, _) =>
                    // Not infinite, but long enough
                    await Task.Delay(TimeSpan.FromSeconds(20), CancellationToken.None)
            ) | Cli.Wrap(Dummy.Program.FilePath).WithArguments(["echo stdin", "--length", "0"]);

        // Act & assert
        await cmd.ExecuteAsync(cancellationToken);
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_not_hang_on_large_stdin_while_also_writing_stdout(
        CancellationToken cancellationToken
    )
    {
        // https://github.com/Tyrrrz/CliWrap/issues/61

        // Arrange
        var random = new Random(1234567);
        var bytesRemaining = 100_000;

        var cmd =
            PipeSource.Create(
                async (destination, cancellationToken) =>
                {
                    using var buffer = MemoryPool<byte>.Shared.Rent(256);
                    while (bytesRemaining > 0)
                    {
                        random.NextBytes(buffer.Memory.Span);

                        var count = Math.Min(bytesRemaining, buffer.Memory.Length);
                        await destination.WriteAsync(buffer.Memory[..count], cancellationToken);

                        bytesRemaining -= count;
                    }
                }
            ) | Cli.Wrap(Dummy.Program.FilePath).WithArguments("echo stdin");

        // Act & assert
        await cmd.ExecuteAsync(cancellationToken);
    }
}
