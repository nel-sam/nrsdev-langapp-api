using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Models;
using Services;

namespace nrsdev_langapp_api.Tests;

public class RevenueCatCustomerCleanupTests
{
    [Fact]
    public async Task Delete_CallsV2_InEveryProject()
    {
        var handler = new RecordingHandler(HttpStatusCode.OK);
        var cleanup = Cleanup(handler, new()
        {
            RevenueCatSecretKeys = { ["nalelu"] = "sk_nalelu", ["navika"] = "sk_navika" },
            RevenueCatProjectIds = { ["nalelu"] = "proj1", ["navika"] = "proj2" },
        });

        await cleanup.DeleteAsync("user_1");

        Assert.Equal(
            [
                "DELETE https://api.revenuecat.com/v2/projects/proj1/customers/user_1 Bearer sk_nalelu",
                "DELETE https://api.revenuecat.com/v2/projects/proj2/customers/user_1 Bearer sk_navika",
            ],
            handler.Requests);
    }

    [Fact]
    public async Task Delete_SkipsAProject_WithoutAnId()
    {
        var handler = new RecordingHandler(HttpStatusCode.OK);
        var cleanup = Cleanup(handler, new()
        {
            RevenueCatSecretKeys = { ["nalelu"] = "sk_nalelu", ["navika"] = "sk_navika" },
            RevenueCatProjectIds = { ["navika"] = "proj2" },
        });

        await cleanup.DeleteAsync("user_1");

        Assert.Equal(["DELETE https://api.revenuecat.com/v2/projects/proj2/customers/user_1 Bearer sk_navika"], handler.Requests);
    }

    [Fact]
    public async Task Delete_IgnoresNotFound()
    {
        var cleanup = Cleanup(new RecordingHandler(HttpStatusCode.NotFound), new()
        {
            RevenueCatSecretKeys = { ["nalelu"] = "sk_nalelu" },
            RevenueCatProjectIds = { ["nalelu"] = "proj1" },
        });

        await cleanup.DeleteAsync("user_1");
    }

    [Fact]
    public async Task Delete_Throws_OnAnError()
    {
        var cleanup = Cleanup(new RecordingHandler(HttpStatusCode.Forbidden), new()
        {
            RevenueCatSecretKeys = { ["nalelu"] = "sk_nalelu" },
            RevenueCatProjectIds = { ["nalelu"] = "proj1" },
        });

        await Assert.ThrowsAsync<HttpRequestException>(() => cleanup.DeleteAsync("user_1"));
    }

    private static RevenueCatCustomerCleanup Cleanup(RecordingHandler handler, AccountDeletionOptions options) =>
        new(new SingleClientFactory(handler), Options.Create(options), NullLogger<RevenueCatCustomerCleanup>.Instance);

    private sealed class SingleClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class RecordingHandler(HttpStatusCode status) : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add($"{request.Method} {request.RequestUri} {request.Headers.Authorization}");
            return Task.FromResult(new HttpResponseMessage(status));
        }
    }
}
