using System.Text.RegularExpressions;
using MercadoPago.Serialization;

namespace RoyaPaymentServices.MercadoPago;

/// <summary>
/// Mercado Pago's own serializer writes a whole price as 35000.0, and countries without decimals (Colombia, Chile) want
/// 35000. The numbers stay the same; only the zeros at the end go.
/// </summary>
internal sealed partial class PlainAmounts : ISerializer
{
    private readonly DefaultSerializer _inner = new();

    // Quotes inside a text are escaped, so this only ever finds the real fields
    [GeneratedRegex("""(?<="(?:unit_price|marketplace_fee)":\d+)(?:\.0+|(?<cents>\.\d*[1-9])0+)(?=[,}])""")]
    private static partial Regex Zeros();

    public string SerializeToJson(object obj) => Zeros().Replace(_inner.SerializeToJson(obj), "${cents}");

    public Task<string> SerializeToQueryStringAsync(object obj) => _inner.SerializeToQueryStringAsync(obj);

    public TResponse DeserializeFromJson<TResponse>(string json) where TResponse : new() => _inner.DeserializeFromJson<TResponse>(json);

    /// <summary>For numbers that we write ourselves: 35000.00 becomes 35000.</summary>
    public static decimal Of(decimal amount) => amount / 1.0000000000000000000000000000m;
}
