using System.Net;
using System.Text;
using Microsoft.Extensions.Options;
using Models;
using Services;

namespace nrsdev_langapp_api.Tests;

public class RevenueCatProLookupTests
{
    private static readonly AccountDeletionOptions Configured = new()
    {
        RevenueCatSecretKeys = { ["nalelu"] = "sk_nalelu" },
        RevenueCatProjectIds = { ["nalelu"] = "proj1" },
    };

    [Fact]
    public async Task Get_ReadsTheActiveEntitlements()
    {
        var handler = new JsonHandler(HttpStatusCode.OK,
            """{"object":"list","items":[{"object":"customer.active_entitlement","entitlement_id":"entl1","expires_at":1893456000000}]}""");

        var status = await Lookup(handler, Configured).GetAsync("nalelu", "user_1");

        Assert.Equal(new ProStatus(true, DateTimeOffset.FromUnixTimeMilliseconds(1893456000000)), status);
        Assert.Equal(
            "GET https://api.revenuecat.com/v2/projects/proj1/customers/user_1/active_entitlements Bearer sk_nalelu",
            Assert.Single(handler.Requests));
    }

    [Fact]
    public async Task Get_WithoutAnExpiry_IsProForGood()
    {
        var handler = new JsonHandler(HttpStatusCode.OK, """{"items":[{"entitlement_id":"entl1","expires_at":null}]}""");

        Assert.Equal(new ProStatus(true, null), await Lookup(handler, Configured).GetAsync("nalelu", "user_1"));
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, """{"items":[]}""")]
    [InlineData(HttpStatusCode.NotFound, "{}")]
    public async Task Get_WithNothingActive_IsNotPro(HttpStatusCode status, string body)
    {
        var result = await Lookup(new JsonHandler(status, body), Configured).GetAsync("nalelu", "user_1");

        Assert.Equal(new ProStatus(false, null), result);
    }

    [Fact]
    public async Task Get_ForAnAppWithoutAKey_IsNull()
    {
        var handler = new JsonHandler(HttpStatusCode.OK, "{}");

        Assert.Null(await Lookup(handler, Configured).GetAsync("navika", "user_1"));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Get_Throws_OnAnError()
    {
        var lookup = Lookup(new JsonHandler(HttpStatusCode.Forbidden, "{}"), Configured);

        await Assert.ThrowsAsync<HttpRequestException>(() => lookup.GetAsync("nalelu", "user_1"));
    }

    private static RevenueCatProLookup Lookup(JsonHandler handler, AccountDeletionOptions options) =>
        new(new SingleClientFactory(handler), Options.Create(options));

    private sealed class SingleClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class JsonHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add($"{request.Method} {request.RequestUri} {request.Headers.Authorization}");
            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            });
        }
    }
}
