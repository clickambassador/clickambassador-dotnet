// The public marketplace, without credentials: open campaigns and creator categories.
//
//     dotnet run --project examples/Public

using ClickAmbassador;
using ClickAmbassador.Models;

using var client = new ClickAmbassadorClient();

var page = await client.Public.Campaigns.ListAsync(new PublicCampaignsListParams { Type = "clipping" });
Console.WriteLine($"{page.Data.Count} open clipping campaigns on the first page");
foreach (var campaign in page.Data)
{
    Console.WriteLine($"  {campaign.Name} by {campaign.OrgName} ({campaign.Id})");
}

var categories = await client.Public.Categories.ListAsync();
Console.WriteLine($"{categories.Count} creator categories");
