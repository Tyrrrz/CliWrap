using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using CliWrap.Buffered;

namespace CliWrap.Tests;

public class ArgumentEscapingSpecs
{
    [Test, Timeout(15000)]
    [MatrixDataSource]
    public async Task I_can_execute_a_command_and_its_arguments_are_passed_through_verbatim(
        // On Windows, scripts go through cmd.exe which requires additional escaping, so
        // we need to test that path separately too.
        bool isScript,
        [Matrix(
            // Below variant currently can't be tested against CliFx
            // https://github.com/Tyrrrz/CliFx/issues/202
            // new[] { "--foo", "bar baz" },
            new[] { "foo \"bar\" baz", "\"quoted\"" },
            new[] { "foo\\bar", "C:\\Program Files\\", "trailing\\" },
            new[] { "$HOME", "a && b", "x;y|z" },
            new[] { "%PATH%", "!PATH!", "100%", "caret^" },
            new[] { "*", "?", "a=b", "x,y" },
            // Empty and whitespace-only arguments must not vanish or get merged
            new[] { "", "foo", "" },
            new[] { "a", " ", "b" },
            new[] { "a  b", "x\ty" }
        )]
            string[] arguments,
        CancellationToken cancellationToken
    )
    {
        // Arrange

        // Separating by newlines would be more convenient, but scripts can't easily emit them
        const string Separator = "#!%!#";

        var cmd = Cli.Wrap(isScript ? Dummy.Program.ScriptFilePath : Dummy.Program.FilePath)
            .WithArguments(a => a.Add("echo").Add(arguments).Add("--separator").Add(Separator));

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.StandardOutput.Trim().Split(Separator).Should().Equal(arguments);
    }
}
