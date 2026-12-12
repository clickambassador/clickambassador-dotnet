using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ClickAmbassador;

/// <summary>How to reach the API. Every value is optional.</summary>
public sealed record ClickAmbassadorClientOptions
{
    /// <summary>The API token: <c>ca_org_...</c> acts for an organization, <c>ca_cre_...</c> for a creator. Default: the <c>CLICKAMBASSADOR_API_KEY</c> environment variable. The public marketplace reads need none.</summary>
    public string? ApiKey { get; init; }

    /// <summary>Where the API lives. Default: <c>CLICKAMBASSADOR_BASE_URL</c>, then https://clickambassador.com.</summary>
    public string? BaseUrl { get; init; }

    /// <summary>Time allowed for each attempt. Default: 30 seconds.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Retries after the first attempt, on 429, 5xx and network errors. Default: 2.</summary>
    public int MaxRetries { get; init; } = 2;

    /// <summary>Your own HttpClient (proxy, handlers, pooling). The client does not dispose it.</summary>
    public HttpClient? HttpClient { get; init; }
}

/// <summary>Per-call settings. Every value is optional.</summary>
public sealed record RequestOptions
{
    /// <summary>Your own Idempotency-Key. Without one, every mutating call gets a fresh key, which its retries share.</summary>
    public string? IdempotencyKey { get; init; }

    /// <summary>A different bearer for this call only, such as a campaign's conversion secret (<c>cas_...</c>) for conversions.report.</summary>
    public string? ApiKey { get; init; }

    /// <summary>Time allowed for each attempt of this call.</summary>
    public TimeSpan? Timeout { get; init; }

    /// <summary>Retries for this call; 0 turns them off.</summary>
    public int? MaxRetries { get; init; }
}

/// <summary>What <see cref="ClickAmbassadorClient.RequestAsync"/> sends.</summary>
public sealed record OperationParameters
{
    /// <summary>Values for the <c>{names}</c> in the operation's path.</summary>
    public IReadOnlyDictionary<string, string>? Path { get; init; }

    /// <summary>Query parameters.</summary>
    public IReadOnlyDictionary<string, string>? Query { get; init; }

    /// <summary>The JSON body.</summary>
    public JsonNode? Body { get; init; }

    /// <summary>Send <c>dry_run=true</c>. The API refuses it (422) on operations without a dry run; it never runs for real.</summary>
    public bool DryRun { get; init; }
}

/// <summary>
/// The Click Ambassador API. One instance reaches every operation, grouped by resource the way the operation ids are:
/// <c>campaigns.program.check</c> is <c>client.Campaigns.Program.CheckAsync(id)</c>. Thread-safe; share one.
/// </summary>
public sealed partial class ClickAmbassadorClient : IDisposable
{
    /// <summary>Version of this package.</summary>
    public const string Version = "0.1.0";

    private const string DefaultBaseUrl = "https://clickambassador.com";
    private static readonly MediaTypeHeaderValue JsonContentType = new("application/json");

    private readonly HttpClient _http;
    private readonly bool _ownsHttp;
    private readonly string? _apiKey;
    private readonly string _baseUrl;
    private readonly TimeSpan _timeout;
    private readonly int _maxRetries;

    /// <summary>A client from the environment: <c>CLICKAMBASSADOR_API_KEY</c> and <c>CLICKAMBASSADOR_BASE_URL</c>.</summary>
    public ClickAmbassadorClient() : this(new ClickAmbassadorClientOptions())
    {
    }

    /// <summary>A client for one token.</summary>
    public ClickAmbassadorClient(string apiKey) : this(new ClickAmbassadorClientOptions { ApiKey = apiKey })
    {
    }

    /// <summary>A client with explicit settings; what is not set comes from the environment.</summary>
    public ClickAmbassadorClient(ClickAmbassadorClientOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        // An empty key means none: the public reads need no credentials.
        var key = options.ApiKey ?? Environment.GetEnvironmentVariable("CLICKAMBASSADOR_API_KEY");
        _apiKey = string.IsNullOrEmpty(key) ? null : key;
        var baseUrl = options.BaseUrl ?? Environment.GetEnvironmentVariable("CLICKAMBASSADOR_BASE_URL");
        _baseUrl = (string.IsNullOrEmpty(baseUrl) ? DefaultBaseUrl : baseUrl).TrimEnd('/');
        if (!Uri.TryCreate(_baseUrl, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            throw new ArgumentException($"The base URL must start with https:// or http://, got '{_baseUrl}'.", nameof(options));
        }

        _timeout = options.Timeout;
        _maxRetries = Math.Max(0, options.MaxRetries);
        _ownsHttp = options.HttpClient is null;
        // The per-attempt timeout is ours, so retries are not cut short by HttpClient's own.
        _http = options.HttpClient ?? new HttpClient { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
        InitResources();
    }

    /// <summary>
    /// Any operation by its id (see <see cref="ApiOperations.All"/> or GET /api/v1/operations), for what the typed
    /// methods do not cover yet. Returns the whole response body.
    /// </summary>
    public Task<JsonElement> RequestAsync(string operationId, OperationParameters? parameters = null, RequestOptions? options = null, CancellationToken cancellationToken = default)
    {
        var op = ApiOperations.All.FirstOrDefault(o => o.Id == operationId)
            ?? throw new ArgumentException($"Unknown operation id '{operationId}'.", nameof(operationId));
        var path = parameters?.Path?.Select(p => (p.Key, p.Value)).ToArray() ?? [];
        return SendAsync<JsonElement>(op, path, parameters?.Query?.ToList(), parameters?.Body, parameters?.DryRun ?? false, options, cancellationToken);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_ownsHttp)
        {
            _http.Dispose();
        }
    }

    internal async Task<T> SendDataAsync<T>(Operation op, (string Name, string Value)[] path, List<KeyValuePair<string, string>>? query, object? body, bool dryRun, RequestOptions? options, CancellationToken cancellationToken)
    {
        var bytes = await SendCoreAsync(op, path, query, body, dryRun, "application/json", options, cancellationToken).ConfigureAwait(false);
        return ClickAmbassadorJson.Read<DataEnvelope<T>>(bytes).Data;
    }

    internal async Task<T> SendAsync<T>(Operation op, (string Name, string Value)[] path, List<KeyValuePair<string, string>>? query, object? body, bool dryRun, RequestOptions? options, CancellationToken cancellationToken)
    {
        var bytes = await SendCoreAsync(op, path, query, body, dryRun, "application/json", options, cancellationToken).ConfigureAwait(false);
        return ClickAmbassadorJson.Read<T>(bytes);
    }

    internal async Task<string> SendCsvAsync(Operation op, (string Name, string Value)[] path, List<KeyValuePair<string, string>>? query, RequestOptions? options, CancellationToken cancellationToken)
    {
        var bytes = await SendCoreAsync(op, path, query, null, false, "text/csv", options, cancellationToken).ConfigureAwait(false);
        return System.Text.Encoding.UTF8.GetString(bytes);
    }

    private async Task<byte[]> SendCoreAsync(Operation op, (string Name, string Value)[] path, List<KeyValuePair<string, string>>? query, object? body, bool dryRun, string accept, RequestOptions? options, CancellationToken cancellationToken)
    {
        var url = _baseUrl + op.Path;
        foreach (var (name, value) in path)
        {
            if (string.IsNullOrEmpty(value))
            {
                throw new ArgumentException($"Path parameter '{name}' of {op.Id} is empty.");
            }

            url = url.Replace("{" + name + "}", Uri.EscapeDataString(value), StringComparison.Ordinal);
        }

        if (url.Contains('{', StringComparison.Ordinal))
        {
            throw new ArgumentException($"{op.Id} needs every path parameter of {op.Path}.");
        }

        url += QueryString.Build(query, dryRun);
        var payload = body is null ? null : ClickAmbassadorJson.Write(body);
        var key = options?.IdempotencyKey ?? (op.Mutates ? Guid.NewGuid().ToString() : null);
        // A retry may only repeat what cannot act twice.
        var retries = op.Idempotent || key is not null ? Math.Max(0, options?.MaxRetries ?? _maxRetries) : 0;
        var token = string.IsNullOrEmpty(options?.ApiKey) ? _apiKey : options.ApiKey;

        for (var attempt = 0; ; attempt++)
        {
            ClickAmbassadorException failure;
            using var request = new HttpRequestMessage(new HttpMethod(op.Method), url);
            request.Headers.TryAddWithoutValidation("User-Agent", "clickambassador-dotnet/" + Version);
            request.Headers.TryAddWithoutValidation("Accept", accept);
            if (token is not null)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }

            if (key is not null)
            {
                request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
            }

            if (payload is not null)
            {
                request.Content = new ByteArrayContent(payload);
                request.Content.Headers.ContentType = JsonContentType;
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(options?.Timeout ?? _timeout);
            try
            {
                using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, timeout.Token).ConfigureAwait(false);
                var bytes = await response.Content.ReadAsByteArrayAsync(timeout.Token).ConfigureAwait(false);
                if (response.IsSuccessStatusCode)
                {
                    return bytes;
                }

                failure = ApiException.FromResponse(response, bytes);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                failure = new ApiConnectionException($"{op.Id} timed out after {(options?.Timeout ?? _timeout).TotalSeconds:0.#} seconds.", null);
            }
            catch (HttpRequestException e)
            {
                failure = new ApiConnectionException($"{op.Id} could not reach the API: {e.Message}", e);
            }

            // 501 is "the platform cannot do this": asking again changes nothing.
            var transient = failure is ApiConnectionException || failure is ApiException { Status: 429 or (>= 500 and not 501) };
            if (!transient || attempt >= retries)
            {
                throw failure;
            }

            await Task.Delay(Backoff(attempt, (failure as ApiException)?.RetryAfter), cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>0.5s, 1s, 2s ... capped at 8s, with up to 25% taken off at random; a Retry-After wins when longer (up to a minute).</summary>
    internal static TimeSpan Backoff(int attempt, TimeSpan? retryAfter)
    {
        var full = Math.Min(8000, 500 * (1 << Math.Min(attempt, 4)));
        var wait = TimeSpan.FromMilliseconds(full * (1 - (Random.Shared.NextDouble() * 0.25)));
        var asked = retryAfter is { } r ? (r > TimeSpan.FromMinutes(1) ? TimeSpan.FromMinutes(1) : r) : TimeSpan.Zero;
        return wait > asked ? wait : asked;
    }
}
