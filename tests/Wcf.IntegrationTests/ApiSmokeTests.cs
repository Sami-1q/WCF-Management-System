using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Wcf.IntegrationTests;

public sealed class WcfFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureLogging(logging =>
        {
            logging.ClearProviders();
            logging.AddDebug();
        });
    }
}

public sealed class ApiSmokeTests(WcfFactory factory) : IClassFixture<WcfFactory>
{
    [Fact]
    public async Task Health_endpoint_reports_success()
    {
        using var client = factory.CreateClient();
        var response = await client.GetAsync("/health", TestContext.Current.CancellationToken);
        Assert.True(response.IsSuccessStatusCode);
    }

    [Fact]
    public async Task Anonymous_request_list_is_rejected()
    {
        using var client = factory.CreateClient();
        var response = await client.GetAsync("/api/v1/requests", TestContext.Current.CancellationToken);
        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
