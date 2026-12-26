using Treasury.Api;

namespace Treasury.UnitTests.Api;

public class HealthProbeTests
{
    [Theory]
    [InlineData("8080", "http://localhost:8080/health")]
    [InlineData("8081;8082", "http://localhost:8081/health")]
    [InlineData(" 8081 ; 8082 ", "http://localhost:8081/health")]
    [InlineData(null, "http://localhost:8080/health")]
    [InlineData("", "http://localhost:8080/health")]
    public void Uses_the_first_configured_port(string? httpPorts, string expected) =>
        Assert.Equal(new Uri(expected), HealthProbe.GetHealthUri(httpPorts));
}
