using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

namespace Chaathan.Core;

/// <summary>A Notion call that failed, with words that say what to do about it.</summary>
public sealed class NotionException(string message, HttpStatusCode? status = null) : Exception(message)
{
    public HttpStatusCode? Status { get; } = status;
}

/// <summary>One row of a Notion database. Times are UTC.</summary>
public sealed record NotionPage(string Id, DateTime LastEdited, DateTime Created, JsonObject Properties);

/// <summary>A to-do checkbox inside a page. Times are UTC.</summary>
public sealed record NotionBlock(string Id, DateTime LastEdited, DateTime Created, string Text, bool Checked);

/// <summary>The few Notion calls the sync needs, so tests can stand in for Notion.</summary>
public interface INotionApi
{
    /// <summary>Every row of a data source (all pages of results), optionally filtered.</summary>
    Task<IReadOnlyList<NotionPage>> QueryAsync(string dataSourceId, JsonObject? filter, CancellationToken ct);

    Task<NotionPage> CreateAsync(string dataSourceId, JsonObject properties, CancellationToken ct);

    Task<NotionPage> UpdateAsync(string pageId, JsonObject properties, CancellationToken ct);

    Task<NotionPage> GetPageAsync(string pageId, CancellationToken ct);

    /// <summary>The to-do checkboxes directly inside a page, in order. Other blocks are left out.</summary>
    Task<IReadOnlyList<NotionBlock>> GetTodosAsync(string pageId, CancellationToken ct);

    /// <summary>Adds to-do checkboxes at the end of a page; returns them in the same order.</summary>
    Task<IReadOnlyList<NotionBlock>> AppendTodosAsync(string pageId, IReadOnlyList<(string Text, bool Checked)> items, CancellationToken ct);

    Task<NotionBlock> UpdateTodoAsync(string blockId, string text, bool isChecked, CancellationToken ct);

    Task DeleteBlockAsync(string blockId, CancellationToken ct);

    /// <summary>The id of the data source with this exact title that the connection can see; null if none.</summary>
    Task<string?> FindDataSourceAsync(string title, CancellationToken ct);
}

/// <summary>Talks to api.notion.com with an internal integration token.</summary>
public sealed class NotionClient : INotionApi
{
    public const string ApiVersion = "2025-09-03";

    private readonly HttpClient _http;
    private readonly TimeSpan _gap;
    private DateTime _lastCall = DateTime.MinValue;

    /// <param name="gap">Pause between calls; Notion allows about 3 a second.</param>
    public NotionClient(HttpClient http, string token, TimeSpan? gap = null)
    {
        _http = http;
        _http.BaseAddress ??= new Uri("https://api.notion.com/");
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        _http.DefaultRequestHeaders.Remove("Notion-Version");
        _http.DefaultRequestHeaders.Add("Notion-Version", ApiVersion);
        _gap = gap ?? TimeSpan.FromMilliseconds(350);
    }

    /// <summary>Checks the token; returns the integration's name.</summary>
    public async Task<string> WhoAmIAsync(CancellationToken ct = default)
    {
        var me = await SendAsync(HttpMethod.Get, "v1/users/me", null, ct);
        return (string?)me["name"] ?? "Notion";
    }

    public async Task<IReadOnlyList<NotionPage>> QueryAsync(string dataSourceId, JsonObject? filter, CancellationToken ct)
    {
        var pages = new List<NotionPage>();
        string? cursor = null;
        do
        {
            var body = new JsonObject { ["page_size"] = 100 };
            if (filter is not null) body["filter"] = filter.DeepClone();
            if (cursor is not null) body["start_cursor"] = cursor;
            var result = await SendAsync(HttpMethod.Post, $"v1/data_sources/{dataSourceId}/query", body, ct);
            foreach (var item in result["results"]?.AsArray() ?? [])
                if (item is JsonObject page && !IsGone(page))
                    pages.Add(ToPage(page));
            cursor = (bool?)result["has_more"] == true ? (string?)result["next_cursor"] : null;
        }
        while (cursor is not null);
        return pages;
    }

    public async Task<NotionPage> CreateAsync(string dataSourceId, JsonObject properties, CancellationToken ct)
    {
        var body = new JsonObject
        {
            ["parent"] = new JsonObject { ["type"] = "data_source_id", ["data_source_id"] = dataSourceId },
            ["properties"] = properties.DeepClone(),
        };
        return ToPage(await SendAsync(HttpMethod.Post, "v1/pages", body, ct));
    }

    public async Task<NotionPage> UpdateAsync(string pageId, JsonObject properties, CancellationToken ct) =>
        ToPage(await SendAsync(HttpMethod.Patch, $"v1/pages/{pageId}",
            new JsonObject { ["properties"] = properties.DeepClone() }, ct));

    public async Task<NotionPage> GetPageAsync(string pageId, CancellationToken ct) =>
        ToPage(await SendAsync(HttpMethod.Get, $"v1/pages/{pageId}", null, ct));

    public async Task<IReadOnlyList<NotionBlock>> GetTodosAsync(string pageId, CancellationToken ct)
    {
        var blocks = new List<NotionBlock>();
        string? cursor = null;
        do
        {
            var path = $"v1/blocks/{pageId}/children?page_size=100" + (cursor is null ? "" : "&start_cursor=" + Uri.EscapeDataString(cursor));
            var result = await SendAsync(HttpMethod.Get, path, null, ct);
            foreach (var item in result["results"]?.AsArray() ?? [])
                if (item is JsonObject b && (string?)b["type"] == "to_do" && !IsGone(b))
                    blocks.Add(ToBlock(b));
            cursor = (bool?)result["has_more"] == true ? (string?)result["next_cursor"] : null;
        }
        while (cursor is not null);
        return blocks;
    }

    public async Task<IReadOnlyList<NotionBlock>> AppendTodosAsync(string pageId, IReadOnlyList<(string Text, bool Checked)> items, CancellationToken ct)
    {
        var added = new List<NotionBlock>();
        foreach (var chunk in items.Chunk(100))
        {
            var children = new JsonArray();
            foreach (var (text, isChecked) in chunk)
                children.Add(new JsonObject
                {
                    ["object"] = "block",
                    ["type"] = "to_do",
                    ["to_do"] = new JsonObject { ["rich_text"] = NotionProps.Rich(text)["rich_text"]!.DeepClone(), ["checked"] = isChecked },
                });
            var result = await SendAsync(HttpMethod.Patch, $"v1/blocks/{pageId}/children", new JsonObject { ["children"] = children }, ct);
            var made = (result["results"]?.AsArray() ?? []).OfType<JsonObject>().Select(ToBlock).ToList();
            if (made.Count != chunk.Length)
                throw new NotionException("Notion did not return the to-do items it added.");
            added.AddRange(made);
        }
        return added;
    }

    public async Task<NotionBlock> UpdateTodoAsync(string blockId, string text, bool isChecked, CancellationToken ct) =>
        ToBlock(await SendAsync(HttpMethod.Patch, $"v1/blocks/{blockId}", new JsonObject
        {
            ["to_do"] = new JsonObject { ["rich_text"] = NotionProps.Rich(text)["rich_text"]!.DeepClone(), ["checked"] = isChecked },
        }, ct));

    public async Task DeleteBlockAsync(string blockId, CancellationToken ct)
    {
        try { await SendAsync(HttpMethod.Delete, $"v1/blocks/{blockId}", null, ct); }
        catch (NotionException ex) when (ex.Status == HttpStatusCode.NotFound) { /* already gone */ }
    }

    private static NotionBlock ToBlock(JsonObject b) => new(
        (string?)b["id"] ?? throw new NotionException("Notion sent a block without an id."),
        ParseUtc((string?)b["last_edited_time"]) ?? DateTime.UtcNow,
        ParseUtc((string?)b["created_time"]) ?? DateTime.UtcNow,
        string.Concat((b["to_do"]?["rich_text"]?.AsArray() ?? []).Select(p => (string?)p?["plain_text"] ?? (string?)p?["text"]?["content"])).Trim(),
        (bool?)b["to_do"]?["checked"] == true);

    public async Task<string?> FindDataSourceAsync(string title, CancellationToken ct)
    {
        var body = new JsonObject
        {
            ["query"] = title,
            ["filter"] = new JsonObject { ["property"] = "object", ["value"] = "data_source" },
            ["page_size"] = 25,
        };
        var result = await SendAsync(HttpMethod.Post, "v1/search", body, ct);
        foreach (var item in result["results"]?.AsArray() ?? [])
        {
            if (item is not JsonObject ds || IsGone(ds)) continue;
            var name = ds["title"] is JsonArray parts
                ? string.Concat(parts.Select(p => (string?)p?["plain_text"] ?? (string?)p?["text"]?["content"]))
                : (string?)ds["name"];
            if (string.Equals(name?.Trim(), title, StringComparison.OrdinalIgnoreCase))
                return (string?)ds["id"];
        }
        return null;
    }

    private static bool IsGone(JsonObject o) => (bool?)o["archived"] == true || (bool?)o["in_trash"] == true;

    private static NotionPage ToPage(JsonObject page) => new(
        (string?)page["id"] ?? throw new NotionException("Notion sent a page without an id."),
        ParseUtc((string?)page["last_edited_time"]) ?? DateTime.UtcNow,
        ParseUtc((string?)page["created_time"]) ?? DateTime.UtcNow,
        page["properties"] as JsonObject ?? []);

    internal static DateTime? ParseUtc(string? text) =>
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var when)
            ? when.UtcDateTime
            : null;

    private async Task<JsonObject> SendAsync(HttpMethod method, string path, JsonNode? body, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            var wait = _lastCall + _gap - DateTime.UtcNow;
            if (wait > TimeSpan.Zero) await Task.Delay(wait, ct);
            _lastCall = DateTime.UtcNow;

            using var request = new HttpRequestMessage(method, path);
            if (body is not null)
                request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
            using var response = await _http.SendAsync(request, ct);
            var text = await response.Content.ReadAsStringAsync(ct);

            if (response.StatusCode == HttpStatusCode.TooManyRequests && attempt < 4)
            {
                await Task.Delay(response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(2), ct);
                continue;
            }
            if ((int)response.StatusCode >= 500 && attempt < 2)
            {
                await Task.Delay(TimeSpan.FromSeconds(1 + attempt), ct);
                continue;
            }
            if (!response.IsSuccessStatusCode)
                throw new NotionException(Describe(response.StatusCode, text), response.StatusCode);
            return JsonNode.Parse(text) as JsonObject ?? [];
        }
    }

    private static string Describe(HttpStatusCode status, string body)
    {
        string? message = null;
        try { message = (string?)JsonNode.Parse(body)?["message"]; }
        catch (System.Text.Json.JsonException) { /* not JSON: use the status alone */ }
        return status switch
        {
            HttpStatusCode.Unauthorized => "Notion rejected the token. Paste it again from the Chaathan Sync connection.",
            HttpStatusCode.Forbidden or HttpStatusCode.NotFound =>
                "Notion can't see that page. Share the Chaathan page with the Chaathan Sync connection. " + message,
            _ => $"Notion said {(int)status}: {message ?? "no details"}",
        };
    }
}

/// <summary>Builds and reads Notion property values (the same shape is used to write and to read).</summary>
public static class NotionProps
{
    private const int MaxRichText = 2000;

    private static JsonArray Text(string text) =>
        [new JsonObject { ["text"] = new JsonObject { ["content"] = text.Length <= MaxRichText ? text : text[..MaxRichText] } }];

    public static JsonObject Title(string text) => new() { ["title"] = Text(text) };

    public static JsonObject Rich(string text) => new() { ["rich_text"] = Text(text) };

    public static JsonObject Check(bool value) => new() { ["checkbox"] = value };

    public static JsonObject Number(double? value) => new() { ["number"] = value };

    public static JsonObject Select(string? name) => new()
    {
        ["select"] = string.IsNullOrEmpty(name) ? null : new JsonObject { ["name"] = name },
    };

    public static JsonObject MultiSelect(IEnumerable<string> names) => new()
    {
        ["multi_select"] = new JsonArray([.. names.Select(n => (JsonNode)new JsonObject { ["name"] = n })]),
    };

    public static JsonObject Relation(IEnumerable<string> pageIds) => new()
    {
        ["relation"] = new JsonArray([.. pageIds.Select(id => (JsonNode)new JsonObject { ["id"] = id })]),
    };

    public static string GetSelect(JsonObject props, string name) => (string?)props[name]?["select"]?["name"] ?? "";

    public static IReadOnlyList<string> GetMultiSelect(JsonObject props, string name) =>
        props[name]?["multi_select"] is JsonArray list ? [.. list.Select(o => (string?)o?["name"] ?? "").Where(n => n.Length > 0)] : [];

    public static IReadOnlyList<string> GetRelation(JsonObject props, string name) =>
        props[name]?["relation"] is JsonArray list ? [.. list.Select(o => (string?)o?["id"] ?? "").Where(n => n.Length > 0)] : [];

    public static JsonObject Date(DateOnly? day) => new()
    {
        ["date"] = day is { } d ? new JsonObject { ["start"] = d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) } : null,
    };

    public static JsonObject Date(DateTime? when) => new()
    {
        ["date"] = when is { } w ? new JsonObject { ["start"] = Iso(w) } : null,
    };

    /// <summary>UTC, to the second (Notion keeps no finer).</summary>
    public static string Iso(DateTime when) =>
        (when.Kind == DateTimeKind.Utc ? when : DateTime.SpecifyKind(when, DateTimeKind.Local).ToUniversalTime())
            .ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    public static string GetText(JsonObject props, string name)
    {
        var parts = (props[name]?["title"] ?? props[name]?["rich_text"]) as JsonArray;
        return parts is null ? "" : string.Concat(parts.Select(p => (string?)p?["plain_text"] ?? (string?)p?["text"]?["content"])).Trim();
    }

    public static bool GetBool(JsonObject props, string name) => (bool?)props[name]?["checkbox"] == true;

    public static double? GetNumber(JsonObject props, string name) => (double?)props[name]?["number"];

    private static string? Start(JsonObject props, string name) => (string?)props[name]?["date"]?["start"];

    public static DateTime? GetDateTime(JsonObject props, string name) => NotionClient.ParseUtc(Start(props, name));

    /// <summary>The end of a date range, when it has one.</summary>
    public static DateTime? GetDateTimeEnd(JsonObject props, string name) => NotionClient.ParseUtc((string?)props[name]?["date"]?["end"]);

    /// <summary>True when the date carries a time of day, not just a day.</summary>
    public static bool HasTime(JsonObject props, string name) => Start(props, name) is { Length: > 10 };

    public static DateOnly? GetDay(JsonObject props, string name) =>
        Start(props, name) is { Length: >= 10 } s
        && DateOnly.TryParseExact(s[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? day
            : null;
}
