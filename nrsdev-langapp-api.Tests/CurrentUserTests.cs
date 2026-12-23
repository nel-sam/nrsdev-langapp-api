using Services;

namespace nrsdev_langapp_api.Tests;

public class CurrentUserTests
{
    [Theory]
    [InlineData("ana@example.com", "ana@example.com")]
    [InlineData("db8045d3-b3a3-47b3-b2c3-980b5cc6ab15@nrsdevlangapp.onmicrosoft.com", null)]
    [InlineData("ANA@TENANT.ONMICROSOFT.COM", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void RealEmail_DropsTheTenantStandIn(string? claim, string? expected) =>
        Assert.Equal(expected, CurrentUser.RealEmail(claim));

    [Theory]
    [InlineData("Ana", "Ana")]
    [InlineData("unknown", null)]
    [InlineData("Unknown", null)]
    [InlineData(" ", null)]
    [InlineData(null, null)]
    public void RealName_DropsUnknown(string? claim, string? expected) =>
        Assert.Equal(expected, CurrentUser.RealName(claim));
}
