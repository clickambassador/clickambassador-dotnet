using System.Text.Json;
using System.Text.Json.Serialization;

namespace ClickAmbassador;

/// <summary>Everything a call can fail with, apart from cancellation and bad arguments.</summary>
public abstract class ClickAmbassadorException : Exception
{
    private protected ClickAmbassadorException(string message, Exception? inner) : base(message, inner)
    {
    }
}

/// <summary>The request never got an answer: connection, TLS, timeout.</summary>
public sealed class ApiConnectionException : ClickAmbassadorException
{
    internal ApiConnectionException(string message, Exception? inner) : base(message, inner)
    {
    }
}

/// <summary>One input field the API rejected.</summary>
public sealed record FieldError(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("message")] string Message);

/// <summary>An error answer from the API: <c>{ "error": { code, message, details? } }</c>. Each code has its own subclass.</summary>
public class ApiException : ClickAmbassadorException
{
    internal ApiException(int status, string code, string message, IReadOnlyList<FieldError> details, string? requestId, TimeSpan? retryAfter)
        : base($"{message} ({status} {code})" + string.Concat(details.Select(d => $"; {d.Path}: {d.Message}")), null)
    {
        Status = status;
        Code = code;
        ErrorMessage = message;
        Details = details;
        RequestId = requestId;
        RetryAfter = retryAfter;
    }

    /// <summary>HTTP status.</summary>
    public int Status { get; }

    /// <summary>The API's error code: unauthorized, forbidden, not_found, invalid, conflict, rate_limited, unsupported or internal.</summary>
    public string Code { get; }

    /// <summary>The API's message alone, written for a person.</summary>
    public string ErrorMessage { get; }

    /// <summary>The rejected fields, for <c>invalid</c>.</summary>
    public IReadOnlyList<FieldError> Details { get; }

    /// <summary>X-Request-Id (or CF-Ray) of the response, when present: quote it to support.</summary>
    public string? RequestId { get; }

    /// <summary>Retry-After, when the response carried one.</summary>
    public TimeSpan? RetryAfter { get; }

    internal static ApiException FromResponse(HttpResponseMessage response, byte[] body)
    {
        var status = (int)response.StatusCode;
        string? Header(string name) => response.Headers.TryGetValues(name, out var values) ? values.FirstOrDefault() : null;
        var requestId = Header("X-Request-Id") ?? Header("CF-Ray");
        TimeSpan? retryAfter = int.TryParse(Header("Retry-After"), out var seconds) ? TimeSpan.FromSeconds(seconds) : null;

        string code;
        var message = $"HTTP {status}";
        IReadOnlyList<FieldError> details = [];
        try
        {
            using var document = JsonDocument.Parse(body);
            var error = document.RootElement.GetProperty("error");
            code = error.GetProperty("code").GetString() ?? throw new JsonException("no code");
            message = Text(error, "message") is { Length: > 0 } text ? text : message;
            if (error.TryGetProperty("details", out var d) && d.ValueKind == JsonValueKind.Array)
            {
                details = d.EnumerateArray()
                    .Where(e => e.ValueKind == JsonValueKind.Object)
                    .Select(e => new FieldError(Text(e, "path"), Text(e, "message")))
                    .ToList();
            }
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            // Not our envelope (a proxy's error page): name it by status.
            code = status switch
            {
                401 => "unauthorized",
                403 => "forbidden",
                404 => "not_found",
                409 => "conflict",
                422 => "invalid",
                429 => "rate_limited",
                501 => "unsupported",
                _ => "internal",
            };
        }

        return code switch
        {
            "unauthorized" => new UnauthorizedException(status, code, message, details, requestId, retryAfter),
            "forbidden" => new ForbiddenException(status, code, message, details, requestId, retryAfter),
            "not_found" => new NotFoundException(status, code, message, details, requestId, retryAfter),
            "invalid" => new InvalidRequestException(status, code, message, details, requestId, retryAfter),
            "conflict" => new ConflictException(status, code, message, details, requestId, retryAfter),
            "rate_limited" => new RateLimitedException(status, code, message, details, requestId, retryAfter),
            "unsupported" => new UnsupportedException(status, code, message, details, requestId, retryAfter),
            "internal" => new InternalServerException(status, code, message, details, requestId, retryAfter),
            _ => new ApiException(status, code, message, details, requestId, retryAfter),
        };
    }

    private static string Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : string.Empty;
}

/// <summary>401: no token, or one that is unknown, revoked or expired.</summary>
public sealed class UnauthorizedException : ApiException
{
    internal UnauthorizedException(int status, string code, string message, IReadOnlyList<FieldError> details, string? requestId, TimeSpan? retryAfter) : base(status, code, message, details, requestId, retryAfter)
    {
    }
}

/// <summary>403: missing scope, wrong audience, role too low, or the daily spend cap is reached.</summary>
public sealed class ForbiddenException : ApiException
{
    internal ForbiddenException(int status, string code, string message, IReadOnlyList<FieldError> details, string? requestId, TimeSpan? retryAfter) : base(status, code, message, details, requestId, retryAfter)
    {
    }
}

/// <summary>404: no such thing, or it belongs to another organization or creator.</summary>
public sealed class NotFoundException : ApiException
{
    internal NotFoundException(int status, string code, string message, IReadOnlyList<FieldError> details, string? requestId, TimeSpan? retryAfter) : base(status, code, message, details, requestId, retryAfter)
    {
    }
}

/// <summary>422: the input failed validation; see <see cref="ApiException.Details"/>.</summary>
public sealed class InvalidRequestException : ApiException
{
    internal InvalidRequestException(int status, string code, string message, IReadOnlyList<FieldError> details, string? requestId, TimeSpan? retryAfter) : base(status, code, message, details, requestId, retryAfter)
    {
    }
}

/// <summary>409: the state machine refused, or an Idempotency-Key was reused for a different request.</summary>
public sealed class ConflictException : ApiException
{
    internal ConflictException(int status, string code, string message, IReadOnlyList<FieldError> details, string? requestId, TimeSpan? retryAfter) : base(status, code, message, details, requestId, retryAfter)
    {
    }
}

/// <summary>429: too many requests this minute (after the automatic retries).</summary>
public sealed class RateLimitedException : ApiException
{
    internal RateLimitedException(int status, string code, string message, IReadOnlyList<FieldError> details, string? requestId, TimeSpan? retryAfter) : base(status, code, message, details, requestId, retryAfter)
    {
    }
}

/// <summary>501: the platform cannot do this.</summary>
public sealed class UnsupportedException : ApiException
{
    internal UnsupportedException(int status, string code, string message, IReadOnlyList<FieldError> details, string? requestId, TimeSpan? retryAfter) : base(status, code, message, details, requestId, retryAfter)
    {
    }
}

/// <summary>500: a fault on the API's side.</summary>
public sealed class InternalServerException : ApiException
{
    internal InternalServerException(int status, string code, string message, IReadOnlyList<FieldError> details, string? requestId, TimeSpan? retryAfter) : base(status, code, message, details, requestId, retryAfter)
    {
    }
}

/// <summary>The API answered with something that is not the JSON this package expected.</summary>
public sealed class ApiResponseException : ClickAmbassadorException
{
    internal ApiResponseException(string message, Exception? inner) : base(message, inner)
    {
    }
}
