using System;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using TUnit.Core.Enums;

namespace CliWrap.Tests;

public class CredentialsSpecs
{
    [Test, Timeout(15000)]
    // Starting a process as another user without a password is not supported on Windows
    [ExcludeOn(OS.Windows)]
    public async Task I_can_execute_a_command_as_the_specified_user(
        CancellationToken cancellationToken
    )
    {
        // Running as a different user requires elevated privileges, so we use the current user instead

        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithCredentials(c => c.SetUserName(Environment.UserName));

        // Act
        var result = await cmd.ExecuteAsync(cancellationToken);

        // Assert
        result.ExitCode.Should().Be(0);
    }

    [Test, Timeout(15000)]
    // Starting a process as another user with a password is only supported on Windows
    [RunOn(OS.Windows)]
    public async Task I_can_execute_a_command_as_the_specified_user_with_the_specified_password(
        CancellationToken cancellationToken
    )
    {
        // Testing this properly requires creating another user account, which is not
        // practical in a test environment. Instead, we try to execute a command under
        // a non-existing user and make sure we get the expected error.

        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithCredentials(c =>
                c.SetUserName("user123").SetPassword("pass123").LoadUserProfile()
            );

        // Act
        var act = async () => await cmd.ExecuteAsync(cancellationToken);

        // Assert
        await act.Should().ThrowAsync<Win32Exception>();
    }

    [Test, Timeout(15000)]
    // Starting a process as another user with a domain and password is only supported on Windows
    [RunOn(OS.Windows)]
    public async Task I_can_execute_a_command_as_the_specified_user_with_the_specified_domain_and_password(
        CancellationToken cancellationToken
    )
    {
        // Testing this properly requires creating another user account, which is not
        // practical in a test environment. Instead, we try to execute a command under
        // a non-existing user and make sure we get the expected error.

        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithCredentials(c =>
                c.SetDomain("domain123")
                    .SetUserName("user123")
                    .SetPassword("pass123")
                    .LoadUserProfile()
            );

        // Act
        var act = async () => await cmd.ExecuteAsync(cancellationToken);

        // Assert
        await act.Should().ThrowAsync<Win32Exception>();
    }

    [Test, Timeout(15000)]
    [Arguments("domain123", null, false)]
    [Arguments(null, "pass123", false)]
    [Arguments(null, null, true)]
    // Starting a process with custom credentials is fully supported on Windows
    [ExcludeOn(OS.Windows)]
    public async Task I_can_try_to_execute_a_command_as_the_specified_user_and_get_an_error_if_the_operating_system_does_not_support_it(
        string? domain,
        string? password,
        bool loadUserProfile,
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithCredentials(c =>
                c.SetDomain(domain)
                    .SetUserName(Environment.UserName)
                    .SetPassword(password)
                    .LoadUserProfile(loadUserProfile)
            );

        // Act
        var act = async () => await cmd.ExecuteAsync(cancellationToken);

        // Assert
        await act.Should().ThrowAsync<NotSupportedException>();
    }
}
