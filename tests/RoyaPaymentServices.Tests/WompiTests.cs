using System.Net;
using RoyaPaymentServices.Wompi;

namespace RoyaPaymentServices.Tests;

public class WompiTests
{
    private static WompiClient Client(FakeHttp http, bool sandbox = true) => new(http.Client(), new WompiOptions
        { PublicKey = "pub_test_a", PrivateKey = "prv_test_b", EventsSecret = "test_events_c", IntegritySecret = "test_integrity_d", UseSandbox = sandbox });

    private static readonly FakeHttp Nobody = new(_ => throw new InvalidOperationException("Nothing should be sent"));

    [Fact]
    public void The_page_is_signed_and_shows_only_the_public_key()
    {
        // Made apart from this library: printf 'ref-13500050COP2030-01-02T15:30:00.000Ztest_integrity_d' | sha256sum
        var url = Client(Nobody).BuildCheckoutUrl(new WompiCheckoutRequest("ref-1", 35000.50m, new DateTimeOffset(2030, 1, 2, 10, 30, 0, TimeSpan.FromHours(-5)), "https://shop/back"));
        Assert.Equal("https://checkout.wompi.co/p/?public-key=pub_test_a&currency=COP&amount-in-cents=3500050&reference=ref-1&signature%3Aintegrity=06a249e7958f469d0c0e34d1567a80712514de50bc2b7183b12b48806cfff82b"
            + "&expiration-time=2030-01-02T15%3A30%3A00.000Z&redirect-url=https%3A%2F%2Fshop%2Fback", url);
        // Without an expiry: printf 'ref-13500000COPtest_integrity_d' | sha256sum
        Assert.EndsWith("signature%3Aintegrity=d4d2d2193ea8c17250d370b97d6273be8ecbf29c013ce7b16ef68899f2eb5a5d", Client(Nobody).BuildCheckoutUrl(new WompiCheckoutRequest("ref-1", 35000)));
        Assert.Throws<ArgumentException>(() => Client(Nobody).BuildCheckoutUrl(new WompiCheckoutRequest("ref-1", 1.005m)));
        Assert.Throws<ArgumentException>(() => Client(Nobody).BuildCheckoutUrl(new WompiCheckoutRequest("ref-1", 0)));
    }

    [Fact]
    public async Task A_transaction_is_read_in_pesos()
    {
        var http = new FakeHttp(_ => (HttpStatusCode.OK, """{"data":{"id":"1-2","status":"APPROVED","amount_in_cents":3500050,"currency":"COP","reference":"ref-1","payment_method_type":"CARD"}}"""));
        var (transaction, _) = await Client(http).GetTransactionAsync("1-2");
        Assert.Equal(new WompiTransaction("1-2", "APPROVED", 35000.50m, "COP", "ref-1", "CARD"), transaction);
        Assert.True(transaction!.Approved);
        Assert.Equal(("https://sandbox.wompi.co/v1/transactions/1-2", "Bearer prv_test_b"), (http.Requests.Single().Url, http.Requests.Single().Authorization));
        Assert.Equal((null, HttpStatusCode.NotFound), await Client(new FakeHttp(_ => (HttpStatusCode.NotFound, "{}")), sandbox: false).GetTransactionAsync("x"));
    }

    [Theory]
    [InlineData(HttpStatusCode.Created, true, false)]
    [InlineData(HttpStatusCode.UnprocessableEntity, false, true)]
    [InlineData(HttpStatusCode.BadGateway, false, false)]
    public async Task A_void_says_whether_it_is_certain(HttpStatusCode status, bool success, bool refused)
    {
        var http = new FakeHttp(_ => (status, "{}"));
        var result = await Client(http, sandbox: false).VoidAsync("1-2");
        Assert.Equal((success, refused), (result.Success, result.Refused));
        Assert.Equal("https://production.wompi.co/v1/transactions/1-2/void", http.Requests.Single().Url);
    }

    [Fact]
    public void Only_events_signed_with_the_secret_are_read()
    {
        // printf '1-2APPROVED35000501530291411test_events_c' | sha256sum. Wompi sends it in capitals
        const string good = """{"event":"transaction.updated","data":{"transaction":{"id":"1-2","status":"APPROVED","amount_in_cents":3500050}},"timestamp":1530291411,"signature":{"properties":["transaction.id","transaction.status","transaction.amount_in_cents"],"checksum":"F126F4896CBECCA0232C048F22A3E10EE7A72044E1511ED436280B047653091E"}}""";
        Assert.Equal(new WompiEvent("transaction.updated", "1-2"), WompiEvent.Read(good, "test_events_c"));
        Assert.Null(WompiEvent.Read(good, "test_events_x"));
        Assert.Null(WompiEvent.Read(good.Replace("APPROVED", "DECLINED"), "test_events_c"));
        Assert.Null(WompiEvent.Read(good, ""));
        Assert.Null(WompiEvent.Read("{broken", "test_events_c"));
        Assert.Null(WompiEvent.Read("[]", "test_events_c"));
        Assert.Null(WompiEvent.Read("""{"data":{},"signature":{"properties":[]}}""", "test_events_c"));
    }

    [Fact]
    public async Task The_connection_test_names_the_merchant()
    {
        var http = new FakeHttp(_ => (HttpStatusCode.OK, """{"data":{"name":"Shop"}}"""));
        Assert.Equal(new WompiConnectionTest(WompiCheck.Works, "Shop"), await Client(http).TestConnectionAsync());
        Assert.EndsWith("/merchants/pub_test_a", http.Requests.Single().Url);
        Assert.Equal(WompiCheck.Refused, (await Client(new FakeHttp(_ => (HttpStatusCode.NotFound, "{}"))).TestConnectionAsync()).PublicKey);
        Assert.Equal(WompiCheck.Unreachable, (await Client(new FakeHttp(_ => throw new HttpRequestException())).TestConnectionAsync()).PublicKey);
    }
}
