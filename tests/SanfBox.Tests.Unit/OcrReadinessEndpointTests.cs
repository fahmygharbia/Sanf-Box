using System.Reflection;
using SanfBox.Api;
using SanfBox.Infrastructure.Images;

namespace SanfBox.Tests.Unit;

public sealed class OcrReadinessEndpointTests
{
    [Fact]
    public void Handler_accepts_only_the_probe_service_not_request_bound_executable_options()
    {
        var method = typeof(OcrReadinessEndpoint).GetMethod(nameof(OcrReadinessEndpoint.GetAsync), BindingFlags.Public | BindingFlags.Static);

        Assert.NotNull(method);
        var parameters = method!.GetParameters();
        Assert.Equal(2, parameters.Length);
        Assert.Equal(typeof(OcrProbe), parameters[0].ParameterType);
        Assert.Contains(
            parameters[0].CustomAttributes,
            attribute => attribute.AttributeType.FullName == "Microsoft.AspNetCore.Mvc.FromServicesAttribute");
        Assert.Equal(typeof(CancellationToken), parameters[1].ParameterType);
    }
}
