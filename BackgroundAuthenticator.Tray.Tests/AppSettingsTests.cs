using Xunit;

namespace BackgroundAuthenticator.Tray.Tests;

public sealed class AppSettingsTests
{
    [Theory]
    [InlineData(-1, 60)]
    [InlineData(10, 60)]
    [InlineData(60, 60)]
    [InlineData(5000, 900)]
    public void GetNormalizedInteractiveReauthTimeoutSeconds_ClampsValues(int configured, int expected)
    {
        var settings = new AppSettings
        {
            InteractiveReauthTimeoutSeconds = configured
        };

        Assert.Equal(expected, settings.GetNormalizedInteractiveReauthTimeoutSeconds());
    }
}
