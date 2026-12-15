using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using AwesomeAssertions;
using CliWrap.Builders;

namespace CliWrap.Tests;

public class ConfigurationSpecs
{
    [Test]
    public void I_can_create_a_command_with_the_default_configuration()
    {
        // Act
        var cmd = Cli.Wrap("foo");

        // Assert
        cmd.TargetFilePath.Should().Be("foo");
        cmd.Arguments.Should().BeEmpty();
        cmd.WorkingDirPath.Should().Be(Directory.GetCurrentDirectory());
        cmd.ResourcePolicy.Should().Be(ResourcePolicy.Default);
        cmd.Credentials.Should().BeEquivalentTo(Credentials.Default);
        cmd.EnvironmentVariables.Should().BeEmpty();
        cmd.Validation.Should().Be(CommandResultValidation.ZeroExitCode);
        cmd.StandardInputPipe.Should().Be(PipeSource.Null);
        cmd.StandardOutputPipe.Should().Be(PipeTarget.Null);
        cmd.StandardErrorPipe.Should().Be(PipeTarget.Null);
    }

    [Test]
    public void I_can_configure_the_target_file()
    {
        // Arrange
        var original = Cli.Wrap("foo");

        // Act
        var modified = original.WithTargetFile("bar");

        // Assert
        original.Should().BeEquivalentTo(modified, o => o.Excluding(c => c.TargetFilePath));
        original.TargetFilePath.Should().NotBe(modified.TargetFilePath);
        modified.TargetFilePath.Should().Be("bar");
    }

    [Test]
    public void I_can_configure_the_command_line_arguments()
    {
        // Arrange
        var original = Cli.Wrap("foo").WithArguments("xxx");

        // Act
        var modified = original.WithArguments(["--foo", "bar"]);

        // Assert
        original.Should().BeEquivalentTo(modified, o => o.Excluding(c => c.Arguments));
        original.Arguments.Should().NotEqual(modified.Arguments);
        modified.Arguments.Should().Equal(["--foo", "bar"]);
    }

    [Test]
    [Arguments("", new string[0])]
    [Arguments("   \t  ", new string[0])]
    [Arguments("--foo\tbar", new[] { "--foo", "bar" })]
    [Arguments("\"\"", new[] { "" })]
    [Arguments("\"foo bar\" baz", new[] { "foo bar", "baz" })]
    [Arguments("\"foo \"\"bar\"\" baz\"", new[] { "foo \"bar\" baz" })]
    [Arguments("\\\\\"foo\\\"", new[] { "\\foo\"" })]
    [Arguments("\\\\\\\"foo\\\"", new[] { "\\\"foo\"" })]
    [Arguments("\"unterminated quote", new[] { "unterminated quote" })]
    [Arguments("--foo=\"bar baz\"", new[] { "--foo=bar baz" })]
    [Arguments("foo\u00A0bar", new[] { "foo\u00A0bar" })]
    public void I_can_configure_the_command_line_arguments_from_a_raw_string(
        string rawArguments,
        string[] expectedArguments
    )
    {
        // Act
        var cmd = Cli.Wrap("foo").WithArguments(rawArguments);
        // Assert
        cmd.Arguments.Should().Equal(expectedArguments);
    }

    [Test]
    [MatrixDataSource]
    public void I_can_round_trip_escaped_arguments_through_a_raw_string(
        [Matrix(
            new[] { "--foo", "bar baz" },
            new[] { "foo \"bar\" baz", "\"quoted\"" },
            new[] { "foo\\bar", "C:\\Program Files\\", "trailing\\" },
            new[] { "", "foo", "" },
            new[] { "a", " ", "b" },
            new[] { "a  b", "x\ty" }
        )]
            string[] arguments
    )
    {
        // Arrange
        var raw = string.Join(" ", arguments.Select(ArgumentsBuilder.Escape));

        // Act
        var cmd = Cli.Wrap("foo").WithArguments(raw);

        // Assert
        cmd.Arguments.Should().Equal(arguments);
    }

    [Test]
    public void I_can_configure_the_command_line_arguments_using_a_builder()
    {
        // Arrange
        var germanCulture = CultureInfo.GetCultureInfo("de-DE");

        // Act
        var cmd = Cli.Wrap("foo")
            .WithArguments(args =>
                args.Add("--flag")
                    .Add(["--pair", "value with spaces"])
                    .Add(3.14)
                    .Add([1, 2.5])
                    .Add(3.14, (IFormatProvider)germanCulture)
                    .Add(3.14, germanCulture)
                    .Add([1.5, 2.5], (IFormatProvider)germanCulture)
                    .Add([3.5, 4.5], germanCulture)
            );

        // Assert
        cmd.Arguments.Should()
            .Equal([
                "--flag",
                "--pair",
                "value with spaces",
                "3.14",
                "1",
                "2.5",
                "3,14",
                "3,14",
                "1,5",
                "2,5",
                "3,5",
                "4,5",
            ]);
    }

    [Test]
    public void I_can_configure_the_working_directory()
    {
        // Arrange
        var original = Cli.Wrap("foo").WithWorkingDirectory("xxx");

        // Act
        var modified = original.WithWorkingDirectory("new");

        // Assert
        original.Should().BeEquivalentTo(modified, o => o.Excluding(c => c.WorkingDirPath));
        original.WorkingDirPath.Should().NotBe(modified.WorkingDirPath);
        modified.WorkingDirPath.Should().Be("new");
    }

    [Test]
    public void I_can_configure_the_resource_policy()
    {
        // Arrange
        var original = Cli.Wrap("foo").WithResourcePolicy(ResourcePolicy.Default);

        // Act
        var modified = original.WithResourcePolicy(b =>
            b.SetPriority(ProcessPriorityClass.High)
                .SetAffinity(0x1)
                .SetMinWorkingSet(1024)
                .SetMaxWorkingSet(2048)
        );

        // Assert
        original.Should().BeEquivalentTo(modified, o => o.Excluding(c => c.ResourcePolicy));
        original.ResourcePolicy.Should().NotBe(modified.ResourcePolicy);
        modified
            .ResourcePolicy.Should()
            .BeEquivalentTo(new ResourcePolicy(ProcessPriorityClass.High, 0x1, 1024, 2048));
    }

    [Test]
    public void I_can_configure_the_user_credentials()
    {
        // Arrange
        var original = Cli.Wrap("foo").WithCredentials(new Credentials("xxx", "xxx", "xxx"));

        // Act
        var modified = original.WithCredentials(c =>
            c.SetDomain("domain").SetUserName("username").SetPassword("password").LoadUserProfile()
        );

        // Assert
        original.Should().BeEquivalentTo(modified, o => o.Excluding(c => c.Credentials));
        original.Credentials.Should().NotBe(modified.Credentials);
        modified
            .Credentials.Should()
            .BeEquivalentTo(new Credentials("domain", "username", "password", true));
    }

    [Test]
    public void I_can_configure_the_environment_variables()
    {
        // Arrange
        var original = Cli.Wrap("foo").WithEnvironmentVariables(e => e.Set("xxx", "xxx"));

        // Act
        var modified = original.WithEnvironmentVariables(b =>
            b.Set("name", "value")
                .Set("key", "door")
                .Set(new Dictionary<string, string?> { ["zzz"] = "yyy", ["aaa"] = "bbb" })
        );

        // Assert
        original.Should().BeEquivalentTo(modified, o => o.Excluding(c => c.EnvironmentVariables));
        original.EnvironmentVariables.Should().NotBeEquivalentTo(modified.EnvironmentVariables);
        modified
            .EnvironmentVariables.Should()
            .BeEquivalentTo(
                new Dictionary<string, string?>
                {
                    ["name"] = "value",
                    ["key"] = "door",
                    ["zzz"] = "yyy",
                    ["aaa"] = "bbb",
                }
            );
    }

    [Test]
    public void I_can_configure_the_result_validation_policy()
    {
        // Arrange
        var original = Cli.Wrap("foo").WithValidation(CommandResultValidation.ZeroExitCode);

        // Act
        var modified = original.WithValidation(CommandResultValidation.None);

        // Assert
        original.Should().BeEquivalentTo(modified, o => o.Excluding(c => c.Validation));
        original.Validation.Should().NotBe(modified.Validation);
        modified.Validation.Should().Be(CommandResultValidation.None);
    }

    [Test]
    public void I_can_configure_the_stdin_pipe()
    {
        // Arrange
        var original = Cli.Wrap("foo").WithStandardInputPipe(PipeSource.Null);

        // Act
        var modified = original.WithStandardInputPipe(PipeSource.FromString("new"));

        // Assert
        original.Should().BeEquivalentTo(modified, o => o.Excluding(c => c.StandardInputPipe));
        original.StandardInputPipe.Should().NotBeSameAs(modified.StandardInputPipe);
    }

    [Test]
    public void I_can_configure_the_stdout_pipe()
    {
        // Arrange
        var original = Cli.Wrap("foo").WithStandardOutputPipe(PipeTarget.Null);

        // Act
        var modified = original.WithStandardOutputPipe(PipeTarget.ToStream(Stream.Null));

        // Assert
        original.Should().BeEquivalentTo(modified, o => o.Excluding(c => c.StandardOutputPipe));
        original.StandardOutputPipe.Should().NotBeSameAs(modified.StandardOutputPipe);
    }

    [Test]
    public void I_can_configure_the_stderr_pipe()
    {
        // Arrange
        var original = Cli.Wrap("foo").WithStandardErrorPipe(PipeTarget.Null);

        // Act
        var modified = original.WithStandardErrorPipe(PipeTarget.ToStream(Stream.Null));

        // Assert
        original.Should().BeEquivalentTo(modified, o => o.Excluding(c => c.StandardErrorPipe));
        original.StandardErrorPipe.Should().NotBeSameAs(modified.StandardErrorPipe);
    }
}
