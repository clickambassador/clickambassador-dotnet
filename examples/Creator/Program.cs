// Acting as a creator: needs a personal creator token (ca_cre_...) in CLICKAMBASSADOR_API_KEY. Reads only.
//
//     CLICKAMBASSADOR_API_KEY=ca_cre_... dotnet run --project examples/Creator

using ClickAmbassador;

using var client = new ClickAmbassadorClient();

var balance = await client.Creator.Balance.GetAsync();
Console.WriteLine($"available to withdraw: {balance.AvailableCents} cents; pending: {balance.PendingCents} cents");

var campaigns = await client.Creator.Campaigns.ListAsync();
Console.WriteLine($"campaigns joined (first page): {campaigns.Data.Count}");

var recommended = await client.Marketplace.Recommendations.ListAsync();
Console.WriteLine($"recommended campaigns: {recommended.Count}");
