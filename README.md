# Click Ambassador SDK for .NET

The official .NET client for the [Click Ambassador](https://clickambassador.com) API. Click Ambassador is a
creator-distribution marketplace: businesses run clipping campaigns (paid per verified view) and ambassador campaigns
(paid per referral outcome); creators join, publish, earn and get paid. Everything a business or a creator can do in
the dashboard is one typed method here.

- .NET 8 and later. `HttpClient` + `System.Text.Json` source generation: no reflection, trimming- and AOT-compatible.
- Async everywhere with `CancellationToken`; `IAsyncEnumerable` for lists; nullable reference types.
- All 279 operations, generated from the API's OpenAPI document (version 1.0.0, vendored in `openapi/openapi.json`).
- Retries, idempotency keys, typed exceptions, pagination and dry runs built in.
- Money is integer cents (`long`) everywhere. Never floats.

## Install

Today, from the GitHub Release (the package is attached to every release):

```sh
gh release download v0.1.2 --repo clickambassador/clickambassador-dotnet --pattern '*.nupkg' --dir ./packages
dotnet add package ClickAmbassador --version 0.1.2 --source ./packages
```

Or from GitHub Packages (NuGet needs a GitHub token with `read:packages` even for public packages):

```sh
dotnet nuget add source https://nuget.pkg.github.com/clickambassador/index.json --name clickambassador --username YOUR_GITHUB_USER --password YOUR_GITHUB_TOKEN --store-password-in-clear-text
dotnet add package ClickAmbassador --version 0.1.2
```

Or as source: `git submodule add https://github.com/clickambassador/clickambassador-dotnet` (pin the `v0.1.2` tag) and
reference `src/ClickAmbassador/ClickAmbassador.csproj`.

Once published to nuget.org:

```sh
dotnet add package ClickAmbassador
```

## Quickstart

Create a token on the Developers page of your dashboard (or let a person approve one with the
[device login](https://clickambassador.com/developers)) and export it:

```sh
export CLICKAMBASSADOR_API_KEY=ca_org_...   # or ca_cre_...
```

### As a business (organization token, `ca_org_...`)

```csharp
using ClickAmbassador;
using ClickAmbassador.Models;

using var client = new ClickAmbassadorClient();   // reads CLICKAMBASSADOR_API_KEY

// Running campaigns, every page.
await foreach (var c in client.Campaigns.ListAllAsync(new CampaignsListParams { Status = "active" }))
{
    Console.WriteLine($"{c.Name}: {c.SpendCents} of {c.BudgetCents} cents spent");
}

// Check what funding a campaign would do, without moving money.
var preview = await client.Campaigns.FundAsync("CAMPAIGN_ID", new CampaignsFundBody { AmountCents = 50_000 }, dryRun: true);
```

### As a creator (personal token, `ca_cre_...`)

```csharp
using ClickAmbassador;
using ClickAmbassador.Models;

using var client = new ClickAmbassadorClient();

var balance = await client.Creator.Balance.GetAsync();
Console.WriteLine($"available: {balance.AvailableCents} cents");

// Submit a published clip so its views start earning.
var publication = await client.Creator.Publications.SubmitAsync(new CreatorPublicationsSubmitBody
{
    CampaignId = "CAMPAIGN_ID",
    SocialAccountId = "ACCOUNT_ID",
    Url = "https://www.tiktok.com/@me/video/1",
});
```

### Public marketplace (no credentials)

```csharp
using var client = new ClickAmbassadorClient();   // works without a key
var open = await client.Public.Campaigns.ListAsync();
var creators = await client.Public.Creators.ListAsync();
```

Runnable versions: [`examples/Business`](examples/Business/Program.cs), [`examples/Creator`](examples/Creator/Program.cs),
[`examples/Public`](examples/Public/Program.cs) (`dotnet run --project examples/Public`).

## How the surface is shaped

Methods follow the operation ids of the API (`GET /api/v1/operations` lists them): `campaigns.program.check` is
`client.Campaigns.Program.CheckAsync(id)`, `creator.publications.submit` is `client.Creator.Publications.SubmitAsync(..)`.
Path parameters are arguments, the JSON body a `...Body` record, query parameters a `...Params` record. Every method
ends with `RequestOptions? options = null, CancellationToken cancellationToken = default`, and its documentation names
the operation id, the token kind and the scope it needs.

```csharp
await client.Orders.PlaceAsync(body, dryRun: true, options: new RequestOptions
{
    IdempotencyKey = "order-2026-0042",     // your own key instead of a generated one
    Timeout = TimeSpan.FromSeconds(10),
    MaxRetries = 0,
});
```

`{ "data": ... }` answers are unwrapped: you get the data. List answers keep `Data`, `Pagination` and their totals.

For an operation the typed surface does not cover (a newer API than this package), use the id:

```csharp
JsonElement body = await client.RequestAsync("campaigns.get", new OperationParameters
{
    Path = new Dictionary<string, string> { ["id"] = id },
});
```

## Authentication

`new ClickAmbassadorClient()` reads `CLICKAMBASSADOR_API_KEY` and `CLICKAMBASSADOR_BASE_URL` (default
`https://clickambassador.com`). An argument wins over the environment:

```csharp
var client = new ClickAmbassadorClient("ca_org_...");
var client = new ClickAmbassadorClient(new ClickAmbassadorClientOptions
{
    ApiKey = key, BaseUrl = "https://clickambassador.com", MaxRetries = 3, HttpClient = myHttpClient,
});
```

An organization token (`ca_org_...`) acts as one member inside one organization and reaches the business operations;
a personal creator token (`ca_cre_...`) acts as one creator. Each operation needs a scope; `x:write` includes `x:read`.
`client.Me.GetAsync()` tells you who the token is and what it may do. `conversions.report` also accepts a campaign's
conversion secret: `new RequestOptions { ApiKey = "cas_..." }` on that call.

The client is thread-safe: create one and share it (register it as a singleton).

## Errors

The API's `{ "error": { code, message, details } }` becomes an `ApiException` subclass per code, with `Status`, `Code`,
`ErrorMessage`, `Details`, `RequestId` and `RetryAfter`:

| Exception | Status | Meaning |
| --- | --- | --- |
| `UnauthorizedException` | 401 | No token, or one that is unknown, revoked or expired |
| `ForbiddenException` | 403 | Missing scope, wrong audience, role too low, daily cap reached |
| `NotFoundException` | 404 | No such thing, or it belongs to someone else |
| `InvalidRequestException` | 422 | Input rejected; `Details` lists `Path` and `Message` per field |
| `ConflictException` | 409 | The state machine refused, or an idempotency key was reused for a different request |
| `RateLimitedException` | 429 | Over 600 requests a minute (after the automatic retries) |
| `UnsupportedException` | 501 | The platform cannot do this |
| `InternalServerException` | 500 | A fault on the API's side |

Plus `ApiConnectionException` (no answer: network, timeout) and `ApiResponseException` (an answer that is not the
expected JSON). All derive from `ClickAmbassadorException`. Cancelling the token throws `OperationCanceledException`.

```csharp
try
{
    await client.Campaigns.PublishAsync(id);
}
catch (InvalidRequestException e)
{
    foreach (var d in e.Details) Console.WriteLine($"{d.Path}: {d.Message}");
}
```

## Pagination

Every list has two methods: `ListAsync` returns one page with its `Pagination`; `ListAllAsync` is an
`IAsyncEnumerable` of the rows across every page, starting from the query's `Offset` or `Page` and keeping its `Limit`.

## Idempotency and retries

Every mutating call carries an `Idempotency-Key`: yours if you set one, otherwise a fresh GUID. The API replays the
first result for 24 hours, so a retry never acts twice. Requests are retried (2 times by default, exponential backoff
with jitter, honouring `Retry-After`) on 429, 5xx except 501, and network errors, and only when the operation is
idempotent or carries a key. Each attempt has a 30 second timeout.

## Dry run

Operations that support it (`campaigns.publish`, `campaigns.fund`, `orders.place`, `creator.campaigns.join`,
`creator.invitations.accept`, `creator.publications.submit`, `creator.payouts.request`) have a `dryRun` parameter: the
API validates and answers as the real call would, changing nothing. Other methods do not have the parameter.

## Money safety

Amounts are integer cents next to a currency. Operations that move money say so in their documentation, need the
`money:write` scope on top of their own, and count against the token's optional daily cap (a `ForbiddenException` when
it is reached). Prefer a token with a cap, try `dryRun` first where there is one, and set your own idempotency key for
anything you might repeat.

In request bodies, a property that can be cleared tells "assigned null" from "not assigned": `Website = null` sends
`null` and clears it; leaving `Website` out of the initializer leaves it alone. Enumerations are `string`s whose
documentation lists the values, and fields with several shapes are `JsonElement`, so a newer API never breaks reading.
`ClickAmbassadorJson.Options` serializes the model types the way the client does.

## Versioning

Semantic versioning. Before 1.0 a minor version may change generated types when the API document changes.
`ApiOperations.ApiVersion` is the API document version the package was generated from;
`ClickAmbassadorClient.Version` is the package's.

## Development

```sh
python3 scripts/generate.py     # regenerate src/ClickAmbassador/Generated and the test fixtures from openapi/openapi.json
./scripts/sync-spec.sh          # fetch the live document first
dotnet format --verify-no-changes --exclude src/ClickAmbassador/Generated tests/ClickAmbassador.Tests/Generated
dotnet test
```

Hand-written code (`ClickAmbassadorClient.cs`, `Errors.cs`, `Json.cs`, `Pagination.cs`) is never touched by the
generator; `Generated/` is never edited by hand. A daily workflow (`sync-spec.yml`) regenerates from the live API
document and opens a pull request when something changed. That needs "Allow GitHub Actions to create and approve pull
requests" in the organization's and the repository's Actions settings; without it the workflow pushes the `sync-spec`
branch and prints the link to open the pull request by hand.

### Releasing (maintainers)

Set the version in `src/ClickAmbassador/ClickAmbassador.csproj` and `ClickAmbassadorClient.Version`, add a CHANGELOG
entry, and push a matching `v*` tag. The release workflow packs the package, attests its build provenance, attaches it
to a GitHub Release, pushes it to GitHub Packages, and publishes to nuget.org when it can:

- Create an API key at nuget.org (Account → API Keys, scope "Push new packages and package versions", glob
  `ClickAmbassador`) and add it as the repository secret `NUGET_API_KEY`.

Without the secret the nuget.org step is skipped with a notice and the release still succeeds.

Verify a release artifact: `gh attestation verify ClickAmbassador.0.1.2.nupkg --repo clickambassador/clickambassador-dotnet`.

## Links

- Developer hub: https://clickambassador.com/developers
- API reference: https://clickambassador.com/developers/api
- OpenAPI document: https://clickambassador.com/api/v1/openapi.json
- For agents: https://clickambassador.com/llms.txt and the MCP server at `https://clickambassador.com/api/mcp`
- Security: [SECURITY.md](SECURITY.md) · License: [MIT](LICENSE)
