using System.Net;
using System.Text;

namespace RoyaPaymentServices.Tests;

/// <summary>Answers from a script and keeps every request, so no test reaches a real provider.</summary>
public sealed class FakeHttp : HttpMessageHandler
{
    public sealed record Sent(HttpMethod Method, string Url, string? Authorization, string Body, IReadOnlyDictionary<string, string> Headers);

    private readonly Func<Sent, (HttpStatusCode, string)> _answer;
    public System.Collections.Concurrent.ConcurrentQueue<Sent> Requests { get; } = new();

    public FakeHttp(Func<Sent, (HttpStatusCode, string)> answer) => _answer = answer;

    public HttpClient Client() => new(this, disposeHandler: false);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
        var sent = new Sent(request.Method, request.RequestUri!.ToString(), request.Headers.Authorization?.ToString(), body,
            request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value), StringComparer.OrdinalIgnoreCase));
        Requests.Enqueue(sent);
        await Task.Yield();
        var (status, json) = _answer(sent);
        return new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json"), RequestMessage = request };
    }
}
