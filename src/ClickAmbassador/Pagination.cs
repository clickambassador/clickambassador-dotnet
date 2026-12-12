using System.Globalization;
using System.Runtime.CompilerServices;

namespace ClickAmbassador;

/// <summary>How a list operation pages.</summary>
public enum PaginationStyle
{
    /// <summary>Not a paged list.</summary>
    None,

    /// <summary><c>limit</c> and <c>offset</c>.</summary>
    Offset,

    /// <summary><c>page</c>.</summary>
    Page,
}

/// <summary>One API operation, as the API document describes it.</summary>
/// <param name="Id">Dot-case id, like <c>campaigns.create</c>.</param>
/// <param name="Method">HTTP method.</param>
/// <param name="Path">Path template, like <c>/api/v1/campaigns/{id}</c>.</param>
/// <param name="Audience">business, creator or any.</param>
/// <param name="Scopes">Scopes the token must hold.</param>
/// <param name="Mutates">Changes something.</param>
/// <param name="Idempotent">Repeating the same input lands on the same state.</param>
/// <param name="Destructive">Deletes or irreversibly ends something.</param>
/// <param name="MoneyMovement">Moves money: also needs money:write, counts against the token's daily cap.</param>
/// <param name="DryRun">Accepts dry_run=true.</param>
/// <param name="Public">Needs no credentials.</param>
/// <param name="Pagination">How the list pages, if it is one.</param>
public sealed record Operation(
    string Id,
    string Method,
    string Path,
    string Audience,
    IReadOnlyList<string> Scopes,
    bool Mutates,
    bool Idempotent,
    bool Destructive,
    bool MoneyMovement,
    bool DryRun,
    bool Public,
    PaginationStyle Pagination);

/// <summary>A list answer: its rows and what it says about the rest. Implemented by the generated list responses.</summary>
public interface IPage<out TItem>
{
    /// <summary>The rows of this page.</summary>
    IReadOnlyList<TItem> Items { get; }

    /// <summary><c>pagination.hasMore</c>, where the list reports it.</summary>
    bool? HasMore { get; }

    /// <summary><c>pagination.total</c>, where the list reports it.</summary>
    long? Total { get; }
}

internal static class Paginator
{
    /// <summary>Every row from the query's offset or page onwards; limit stays the page size.</summary>
    public static async IAsyncEnumerable<TItem> AllAsync<TPage, TItem>(
        ClickAmbassadorClient client,
        Operation op,
        (string Name, string Value)[] path,
        List<KeyValuePair<string, string>>? query,
        RequestOptions? options,
        [EnumeratorCancellation] CancellationToken cancellationToken)
        where TPage : IPage<TItem>
    {
        var paged = op.Pagination == PaginationStyle.Page;
        var key = paged ? "page" : "offset";
        query ??= [];
        var start = query.FindLast(p => p.Key == key).Value;
        var cursor = long.TryParse(start, NumberStyles.Integer, CultureInfo.InvariantCulture, out var s) ? s : (paged ? 1 : 0);
        query.RemoveAll(p => p.Key == key);
        long seen = 0;
        while (true)
        {
            var page = await client.SendAsync<TPage>(op, path, [.. query, new(key, cursor.ToString(CultureInfo.InvariantCulture))], null, false, options, cancellationToken).ConfigureAwait(false);
            foreach (var item in page.Items)
            {
                yield return item;
            }

            var count = page.Items.Count;
            seen += count;
            cursor += paged ? 1 : count;
            if (count == 0 || page.HasMore == false || (page.Total is { } total && (paged ? seen : cursor) >= total))
            {
                yield break;
            }
        }
    }
}
