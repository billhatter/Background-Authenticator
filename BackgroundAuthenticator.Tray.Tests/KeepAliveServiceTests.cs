using Xunit;

namespace BackgroundAuthenticator.Tray.Tests;

public sealed class KeepAliveServiceTests
{
    [Fact]
    public void ResolveInteractiveReauthEndpoint_PrefersLastAttemptedEndpoint()
    {
        var attempted = new Uri("https://dev.azure.com/attempted");
        var configured = new Uri("https://dev.azure.com/configured");

        var result = KeepAliveService.ResolveInteractiveReauthEndpoint(attempted, configured);

        Assert.Equal(attempted, result);
    }

    [Fact]
    public void ResolveInteractiveReauthEndpoint_FallsBackToConfiguredCollection()
    {
        var configured = new Uri("https://dev.azure.com/configured");

        var result = KeepAliveService.ResolveInteractiveReauthEndpoint(null, configured);

        Assert.Equal(configured, result);
    }

    [Fact]
    public void ShouldAttemptInteractiveReauth_ReturnsFalseWhenDisabled()
    {
        var result = KeepAliveService.ShouldAttemptInteractiveReauth(
            isEnabled: false,
            message: "TF30063: unauthorized",
            nowUtc: DateTimeOffset.UtcNow,
            lastSuccessfulInteractiveReauthUtc: null,
            cooldown: TimeSpan.FromMinutes(60));

        Assert.False(result);
    }

    [Fact]
    public void ShouldAttemptInteractiveReauth_ReturnsFalseForNonUnauthorizedMessage()
    {
        var result = KeepAliveService.ShouldAttemptInteractiveReauth(
            isEnabled: true,
            message: "tf.exe authentication check failed with exit code 100: Unable to determine the source control server.",
            nowUtc: DateTimeOffset.UtcNow,
            lastSuccessfulInteractiveReauthUtc: null,
            cooldown: TimeSpan.FromMinutes(60));

        Assert.False(result);
    }

    [Fact]
    public void ShouldAttemptInteractiveReauth_ReturnsFalseWithinCooldownAfterSuccess()
    {
        var now = DateTimeOffset.UtcNow;
        var result = KeepAliveService.ShouldAttemptInteractiveReauth(
            isEnabled: true,
            message: "TF30063: You are not authorized",
            nowUtc: now,
            lastSuccessfulInteractiveReauthUtc: now.AddMinutes(-20),
            cooldown: TimeSpan.FromMinutes(60));

        Assert.False(result);
    }

    [Fact]
    public void ShouldAttemptInteractiveReauth_ReturnsTrueAfterCooldown()
    {
        var now = DateTimeOffset.UtcNow;
        var result = KeepAliveService.ShouldAttemptInteractiveReauth(
            isEnabled: true,
            message: "TF30063: You are not authorized",
            nowUtc: now,
            lastSuccessfulInteractiveReauthUtc: now.AddMinutes(-80),
            cooldown: TimeSpan.FromMinutes(60));

        Assert.True(result);
    }
}
