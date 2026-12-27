using System.Net;
using System.Text.Json;
using RoyaPaymentServices.Nequi;

namespace RoyaPaymentServices.Tests;

public class NequiTests
{
    private const string Token = """{"access_token":"t","expires_in":3600,"token_type":"Bearer"}""";

    private static NequiOptions Options(bool sandbox = true) => new()
    {
        OAuthClientId = "id", OAuthClientSecret = "secret", ApiKey = "key", MerchantCode = "NIT_1", UseSandbox = sandbox
    };

    private static string Reply(string name, string field, string value) =>
        JsonSerializer.Serialize(new { ResponseMessage = new { ResponseBody = new { any = new Dictionary<string, object> { [name] = new Dictionary<string, string> { [field] = value } } } } });

    [Fact]
    public async Task A_push_payment_goes_to_the_sandbox_with_the_merchant_code()
    {
        var http = new FakeHttp(r => (HttpStatusCode.OK, r.Url.Contains("/token") ? Token : Reply("unregisteredPaymentRS", "transactionId", "tx-1")));
        var client = new NequiClient(http.Client(), Options(), new NequiTokenCache());

        var result = await client.RequestPushPaymentAsync(new NequiPushPaymentRequest("3001234567", 15000.5m, new string('x', 60)));

        Assert.Equal((true, "tx-1"), (result.Success, result.TransactionId));
        var push = http.Requests.Last();
        Assert.StartsWith("https://api.sandbox.nequi.com/", push.Url);
        Assert.Equal(("Bearer t", "key"), (push.Authorization, push.Headers["x-api-key"]));
        var rq = JsonDocument.Parse(push.Body).RootElement.GetProperty("RequestMessage").GetProperty("RequestBody").GetProperty("any").GetProperty("unregisteredPaymentRQ");
        Assert.Equal(("15000.50", "NIT_1", 45), (rq.GetProperty("value").GetString(), rq.GetProperty("code").GetString(), rq.GetProperty("reference1").GetString()!.Length));
    }

    [Fact]
    public async Task Qa_and_production_never_share_a_token()
    {
        var http = new FakeHttp(r => (HttpStatusCode.OK, Token.Replace("\"t\"", r.Url.Contains("sandbox") ? "\"qa\"" : "\"live\"")));
        var cache = new NequiTokenCache();
        var qa = new NequiClient(http.Client(), Options(), cache);
        var live = new NequiClient(http.Client(), Options(sandbox: false), cache);

        Assert.Equal("qa", (await qa.GetAccessTokenAsync())!.AccessToken);
        Assert.Equal("live", (await live.GetAccessTokenAsync())!.AccessToken);
        await qa.GetAccessTokenAsync();
        Assert.Equal(2, http.Requests.Count);
    }

    [Theory]
    [InlineData("EXITOSA", NequiPaymentState.Approved)]
    [InlineData("Pendiente", NequiPaymentState.Pending)]
    [InlineData("REJECTED", NequiPaymentState.Rejected)]
    [InlineData("cancelada", NequiPaymentState.Cancelled)]
    [InlineData("??", NequiPaymentState.Unknown)]
    public async Task Statuses_are_understood(string raw, NequiPaymentState state)
    {
        var http = new FakeHttp(r => (HttpStatusCode.OK, r.Url.Contains("/token") ? Token : Reply("getStatusPaymentRS", "status", raw)));
        Assert.Equal(state, (await new NequiClient(http.Client(), Options(), new NequiTokenCache()).GetPaymentStatusAsync("tx", "300")).State);
    }

    [Fact]
    public async Task An_error_is_not_a_payment()
    {
        var http = new FakeHttp(r => r.Url.Contains("/token") ? (HttpStatusCode.OK, Token) : (HttpStatusCode.InternalServerError, ""));
        var client = new NequiClient(http.Client(), Options(), new NequiTokenCache());
        Assert.False((await client.RequestPushPaymentAsync(new NequiPushPaymentRequest("300", 1, "x"))).Success);
        Assert.Equal((false, NequiPaymentState.Unknown), ((await client.GetPaymentStatusAsync("tx", "300")).Success, (await client.GetPaymentStatusAsync("tx", "300")).State));
    }
}
