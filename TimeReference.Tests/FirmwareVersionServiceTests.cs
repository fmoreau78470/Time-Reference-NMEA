using TimeReference.Core.Services;
using Xunit;

namespace TimeReference.Tests;

public class FirmwareVersionServiceTests
{
    [Theory]
    [InlineData("1.3.3", true)]
    [InlineData("1.4.0", true)]
    [InlineData("1.4.1", true)]
    [InlineData("1.4.2", true)]
    [InlineData("1.4.3", false)]
    [InlineData("2.0.0", false)]
    [InlineData("inconnue", false)]
    [InlineData("", false)]
    public void IsOutdated_CompareAvecLaVersionMinimaleAttendue(string detected, bool expected)
    {
        Assert.Equal(expected, FirmwareVersionService.IsOutdated(detected));
    }

    [Fact]
    public void VersionMinimaleAttendue_Coherente()
    {
        Assert.Matches(@"^\d+\.\d+\.\d+$", FirmwareVersionService.ExpectedMinimumVersion);
    }
}
