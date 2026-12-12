namespace ClickAmbassador.Tests;

/// <summary>
/// The credential-free reads against the live API. Skipped (passes with a note) when the network is unreachable or
/// CLICKAMBASSADOR_SKIP_LIVE is set.
/// </summary>
public class LiveTests(Xunit.Abstractions.ITestOutputHelper output)
{
    [Fact]
    public async Task PublicReadsAndTheUnauthorizedShape()
    {
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CLICKAMBASSADOR_SKIP_LIVE")))
        {
            output.WriteLine("skipped: CLICKAMBASSADOR_SKIP_LIVE is set");
            return;
        }

        using var client = new ClickAmbassadorClient(new ClickAmbassadorClientOptions { ApiKey = "", BaseUrl = "https://clickambassador.com" });
        IReadOnlyList<Models.OperationSummary> operations;
        try
        {
            operations = await client.Operations.ListAsync();
        }
        catch (ApiConnectionException e)
        {
            output.WriteLine($"skipped: offline ({e.Message})");
            return;
        }

        // The live API may have grown since this package was generated; it must not have lost anything.
        var live = operations.Select(o => o.Id).ToHashSet();
        Assert.DoesNotContain(ApiOperations.All, o => !live.Contains(o.Id));

        await client.Public.Campaigns.ListAsync();
        await client.Public.Categories.ListAsync();
        await client.Public.Levels.ListAsync();
        await client.Public.Industries.ListAsync();
        await client.Public.Companies.ListAsync();
        await client.Public.Creators.ListAsync();

        var error = await Assert.ThrowsAsync<UnauthorizedException>(() => client.Me.GetAsync());
        Assert.Equal(401, error.Status);
    }
}
