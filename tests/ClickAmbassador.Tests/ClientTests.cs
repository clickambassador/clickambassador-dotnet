using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using ClickAmbassador.Models;

namespace ClickAmbassador.Tests;

/// <summary>The hand-written transport against a stand-in handler: what is sent, how failures map, when it retries.</summary>
public class ClientTests
{
    private sealed record Seen(HttpMethod Method, string PathAndQuery, Dictionary<string, string> Headers, string? Body);

    private sealed class Script(params (int Status, string Body, (string, string)[] Headers)[] answers) : HttpMessageHandler
    {
        public List<Seen> Seen { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Seen.Add(new(request.Method, request.RequestUri!.PathAndQuery, request.Headers.ToDictionary(h => h.Key.ToLowerInvariant(), h => string.Join(",", h.Value)), body));
            var (status, text, headers) = answers[Seen.Count - 1];
            var response = new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(text, Encoding.UTF8, "application/json") };
            foreach (var (name, value) in headers)
            {
                response.Headers.TryAddWithoutValidation(name, value);
            }

            return response;
        }
    }

    private static (ClickAmbassadorClient Client, Script Script) Server(params (int Status, string Body, (string, string)[] Headers)[] answers)
    {
        var script = new Script(answers);
        return (new ClickAmbassadorClient(new ClickAmbassadorClientOptions { ApiKey = "ca_org_test", BaseUrl = "http://api.test/", HttpClient = new HttpClient(script) }), script);
    }

    private static string Example(string id) => SchemaTests.Examples["full"]!["responses"]![id]!.ToJsonString();

    private static (int, string, (string, string)[]) Ok(string id) => (200, Example(id), []);

    private static string Error(string code) =>
        """{"error":{"code":"CODE","message":"no","details":[{"path":"amountCents","message":"too small"}]}}""".Replace("CODE", code);

    [Fact]
    public async Task AReadSendsTokenAgentQueryAndNoIdempotencyKey()
    {
        var (client, script) = Server(Ok("campaigns.list"));
        var page = await client.Campaigns.ListAsync(new CampaignsListParams { Status = "active", Limit = 5 });
        Assert.Single(page.Data);
        var seen = script.Seen[0];
        Assert.Equal("/api/v1/campaigns?limit=5&status=active", seen.PathAndQuery);
        Assert.Equal("Bearer ca_org_test", seen.Headers["authorization"]);
        Assert.Equal("clickambassador-dotnet/" + ClickAmbassadorClient.Version, seen.Headers["user-agent"]);
        Assert.False(seen.Headers.ContainsKey("idempotency-key"));
    }

    [Fact]
    public async Task AMutationGetsAKeyAndDryRunAndKeepsCentsIntegers()
    {
        var (client, script) = Server(Ok("campaigns.fund"));
        await client.Campaigns.FundAsync("c 1", new CampaignsFundBody { AmountCents = 250_000 }, dryRun: true);
        var seen = script.Seen[0];
        Assert.Equal(HttpMethod.Post, seen.Method);
        Assert.Equal("/api/v1/campaigns/c%201/fund?dry_run=true", seen.PathAndQuery);
        Assert.Equal("""{"amountCents":250000}""", seen.Body);
        Assert.True(Guid.TryParse(seen.Headers["idempotency-key"], out _));
    }

    [Fact]
    public async Task NullClearsAndUnsetLeavesAlone()
    {
        var (client, script) = Server(Ok("brands.update"));
        await client.Brands.UpdateAsync("b1", new BrandsUpdateBody { Name = "Acme", Website = null }, options: new RequestOptions { IdempotencyKey = "mine" });
        Assert.Equal("""{"name":"Acme","website":null}""", script.Seen[0].Body);
        Assert.Equal("mine", script.Seen[0].Headers["idempotency-key"]);
    }

    [Fact]
    public async Task RateLimitAndServerErrorsAreRetriedWithTheSameKey()
    {
        var (client, script) = Server((429, Error("rate_limited"), [("Retry-After", "0")]), (503, "<html>bad gateway</html>", []), Ok("campaigns.fund"));
        await client.Campaigns.FundAsync("c1", new CampaignsFundBody { AmountCents = 100 });
        Assert.Equal(3, script.Seen.Count);
        Assert.Single(script.Seen.Select(s => s.Headers["idempotency-key"]).Distinct());
    }

    [Fact]
    public async Task ErrorsMapByCodeAndAreNotRetried()
    {
        var (client, script) = Server((422, Error("invalid"), [("X-Request-Id", "req_1")]), (501, Error("unsupported"), []), (500, Error("internal"), []), (500, Error("internal"), []));
        var invalid = await Assert.ThrowsAsync<InvalidRequestException>(() => client.Campaigns.FundAsync("c1", new CampaignsFundBody { AmountCents = 1 }));
        Assert.Equal((422, "invalid", "req_1", "no"), (invalid.Status, invalid.Code, invalid.RequestId, invalid.ErrorMessage));
        Assert.Equal("amountCents", invalid.Details[0].Path);
        await Assert.ThrowsAsync<UnsupportedException>(() => client.Campaigns.GetAsync("c1"));
        await Assert.ThrowsAsync<InternalServerException>(() => client.Campaigns.GetAsync("c1", new RequestOptions { MaxRetries = 1 }));
        Assert.Equal(4, script.Seen.Count);
    }

    [Fact]
    public async Task ListAllWalksOffsetAndPageListsToTheEnd()
    {
        string Page(string id, Action<JsonNode> edit)
        {
            var node = JsonNode.Parse(Example(id))!;
            edit(node["pagination"]!);
            return node.ToJsonString();
        }

        var (client, script) = Server(
            (200, Page("campaigns.list", p => { p["offset"] = 0; p["total"] = 2; }), []),
            (200, Page("campaigns.list", p => { p["offset"] = 1; p["total"] = 2; }), []));
        var count = 0;
        await foreach (var _ in client.Campaigns.ListAllAsync(new CampaignsListParams { Limit = 1 }))
        {
            count++;
        }

        Assert.Equal(2, count);
        Assert.Equal("/api/v1/campaigns?limit=1&offset=1", script.Seen[1].PathAndQuery);

        (client, script) = Server(
            (200, Page("public.campaigns.list", p => p["hasMore"] = true), []),
            (200, Page("public.campaigns.list", p => p["hasMore"] = false), []));
        count = 0;
        await foreach (var _ in client.Public.Campaigns.ListAllAsync())
        {
            count++;
        }

        Assert.Equal(2, count);
        Assert.Equal("/api/v1/public/campaigns?page=2", script.Seen[1].PathAndQuery);
    }

    [Fact]
    public async Task RequestByOperationIdAndCsv()
    {
        var (client, script) = Server((200, """{"data":{"id":"c1"}}""", []), (200, "day,views\n", []));
        var body = await client.RequestAsync("campaigns.get", new OperationParameters { Path = new Dictionary<string, string> { ["id"] = "c1" } });
        Assert.Equal("c1", body.GetProperty("data").GetProperty("id").GetString());
        Assert.Equal("day,views\n", await client.Analytics.Campaign.GetCsvAsync("c1"));
        Assert.Equal("text/csv", script.Seen[1].Headers["accept"]);
        await Assert.ThrowsAsync<ArgumentException>(() => client.RequestAsync("nope.nothing"));
        await Assert.ThrowsAsync<ArgumentException>(() => client.RequestAsync("campaigns.get"));
    }

    [Fact]
    public async Task ATimeoutIsAConnectionErrorAndCancellationIsCancellation()
    {
        var hang = new HttpClient(new Hang());
        var client = new ClickAmbassadorClient(new ClickAmbassadorClientOptions { ApiKey = "k", BaseUrl = "http://api.test", HttpClient = hang, Timeout = TimeSpan.FromMilliseconds(50), MaxRetries = 0 });
        await Assert.ThrowsAsync<ApiConnectionException>(() => client.Me.GetAsync());
        using var cancel = new CancellationTokenSource(50);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.Me.GetAsync(new RequestOptions { Timeout = TimeSpan.FromMinutes(1) }, cancel.Token));
    }

    [Fact]
    public void TheVersionConstantIsThePackageVersion() =>
        Assert.StartsWith(ClickAmbassadorClient.Version + ".", typeof(ClickAmbassadorClient).Assembly.GetName().Version!.ToString());

    [Fact]
    public void BackoffGrowsIsCappedAndHonoursRetryAfter()
    {
        for (var attempt = 0; attempt < 8; attempt++)
        {
            var full = Math.Min(8000, 500 * (1 << Math.Min(attempt, 4)));
            var wait = ClickAmbassadorClient.Backoff(attempt, null).TotalMilliseconds;
            Assert.InRange(wait, full * 0.74, full);
        }

        Assert.Equal(TimeSpan.FromSeconds(7), ClickAmbassadorClient.Backoff(0, TimeSpan.FromSeconds(7)));
        Assert.Equal(TimeSpan.FromMinutes(1), ClickAmbassadorClient.Backoff(0, TimeSpan.FromMinutes(10)));
    }

    private sealed class Hang : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException();
        }
    }
}
