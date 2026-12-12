// Acting as a business: needs an organization token (ca_org_...) in CLICKAMBASSADOR_API_KEY.
// Reads only, plus one dry run that changes nothing.
//
//     CLICKAMBASSADOR_API_KEY=ca_org_... dotnet run --project examples/Business

using ClickAmbassador;
using ClickAmbassador.Models;

using var client = new ClickAmbassadorClient();

var me = await client.Me.GetAsync();
Console.WriteLine($"token acts as {me.Audience} for {me.Organization?.Name}");

// Every campaign, however many pages.
string? first = null;
await foreach (var campaign in client.Campaigns.ListAllAsync())
{
    Console.WriteLine($"{campaign.Name} [{campaign.Status}] spent {campaign.SpendCents} of {campaign.BudgetCents} cents");
    first ??= campaign.Id;
}

// What would adding 100.00 to the first campaign's budget do? dryRun moves no money.
if (first is not null)
{
    try
    {
        var answer = await client.Campaigns.FundAsync(first, new CampaignsFundBody { AmountCents = 10_000 }, dryRun: true);
        Console.WriteLine($"funding would answer: {answer}");
    }
    catch (ForbiddenException e)
    {
        Console.WriteLine($"this token may not move money: {e.ErrorMessage}");
    }
    catch (InvalidRequestException e)
    {
        Console.WriteLine($"not fundable: {e.Message}");
    }
}
