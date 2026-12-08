using HarbourWindow.Api;

namespace HarbourWindow.UnitTests;

public sealed class HealthCheckCommandTests
{
    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("8080", 8080)]
    [InlineData("8080;9090", 8080)]
    [InlineData(" 5000 , 6000", 5000)]
    [InlineData("not-a-port", null)]
    [InlineData("70000", null)]
    public void FirstHttpPort_reads_the_first_valid_port(string? value, int? expected) =>
        Assert.Equal(expected, HealthCheckCommand.FirstHttpPort(value));
}
