using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Chaathan.Core;
using Xunit;

namespace Chaathan.Tests;

/// <summary>Notion in memory: rows with properties and to-do blocks, and a clock that moves a minute per write (Notion's precision).</summary>
internal sealed class FakeNotion : INotionApi
{
    public const string Notes = "ds-notes", Books = "ds-books", Daily = "ds-daily", Devices = "ds-devices";

    private sealed class Block(string id, string text, bool done, DateTime at)
    {
        public string Id = id, Text = text;
        public bool Done = done;
        public DateTime Created = at, Edited = at;
    }

    private sealed class Row(string id, string ds, DateTime created, JsonObject props)
    {
        public string Id = id;
        public string Ds = ds;
        public DateTime Created = created, Edited = created;
        public JsonObject Props = props;
        public List<Block> Blocks = [];
    }

    private readonly List<Row> _rows = [];
    private DateTime _clock = new(2026, 12, 21, 9, 0, 0, DateTimeKind.Utc);
    public Dictionary<string, string> Titles { get; } = new()
    {
        [NotionSync.NotesTitle] = Notes, [NotionSync.BooksTitle] = Books,
        [NotionSync.DailyTitle] = Daily, [NotionSync.DevicesTitle] = Devices,
    };
    public int Writes { get; private set; }

    private DateTime Tick() => _clock = _clock.AddMinutes(1);

    public int Count(string ds) => _rows.Count(r => r.Ds == ds);

    public Task<string?> FindDataSourceAsync(string title, CancellationToken ct) =>
        Task.FromResult(Titles.TryGetValue(title, out var id) ? id : null);

    public Task<IReadOnlyList<NotionPage>> QueryAsync(string ds, JsonObject? filter, CancellationToken ct)
    {
        var property = (string?)filter?["property"];
        var equals = (string?)filter?["rich_text"]?["equals"];
        IReadOnlyList<NotionPage> pages = _rows
            .Where(r => r.Ds == ds && (property is null || NotionProps.GetText(r.Props, property) == equals))
            .Select(ToPage).ToList();
        return Task.FromResult(pages);
    }

    public Task<NotionPage> CreateAsync(string ds, JsonObject properties, CancellationToken ct)
    {
        Writes++;
        var row = new Row(Guid.NewGuid().ToString(), ds, Tick(), (JsonObject)properties.DeepClone());
        _rows.Add(row);
        return Task.FromResult(ToPage(row));
    }

    public Task<NotionPage> UpdateAsync(string pageId, JsonObject properties, CancellationToken ct)
    {
        Writes++;
        var row = _rows.Single(r => r.Id == pageId);
        foreach (var (name, value) in properties) row.Props[name] = value?.DeepClone();
        row.Edited = Tick();
        return Task.FromResult(ToPage(row));
    }

    public Task<NotionPage> GetPageAsync(string pageId, CancellationToken ct) =>
        Task.FromResult(ToPage(_rows.Single(r => r.Id == pageId)));

    public Task<IReadOnlyList<NotionBlock>> GetTodosAsync(string pageId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<NotionBlock>>(_rows.Single(r => r.Id == pageId).Blocks.Select(ToBlock).ToList());

    public Task<IReadOnlyList<NotionBlock>> AppendTodosAsync(string pageId, IReadOnlyList<(string Text, bool Checked)> items, CancellationToken ct)
    {
        Writes++;
        var row = _rows.Single(r => r.Id == pageId);
        var added = items.Select(i => new Block(Guid.NewGuid().ToString(), i.Text, i.Checked, Tick())).ToList();
        row.Blocks.AddRange(added);
        row.Edited = _clock;
        return Task.FromResult<IReadOnlyList<NotionBlock>>(added.Select(ToBlock).ToList());
    }

    public Task<NotionBlock> UpdateTodoAsync(string blockId, string text, bool isChecked, CancellationToken ct)
    {
        Writes++;
        var (row, block) = Find(blockId);
        (block.Text, block.Done, block.Edited) = (text, isChecked, Tick());
        row.Edited = _clock;
        return Task.FromResult(ToBlock(block));
    }

    public Task DeleteBlockAsync(string blockId, CancellationToken ct)
    {
        Writes++;
        var (row, block) = Find(blockId);
        row.Blocks.Remove(block);
        row.Edited = Tick();
        return Task.CompletedTask;
    }

    private (Row, Block) Find(string blockId)
    {
        var row = _rows.Single(r => r.Blocks.Any(b => b.Id == blockId));
        return (row, row.Blocks.Single(b => b.Id == blockId));
    }

    /// <summary>A property that was never there (a row from before the column existed): no edit time moves.</summary>
    public void ClearQuietly(string ds, string property)
    {
        foreach (var row in _rows.Where(r => r.Ds == ds)) row.Props[property] = NotionProps.Rich("");
    }

    /// <summary>Someone typing in a row's properties in Notion.</summary>
    public void Edit(string ds, Func<JsonObject, bool> which, Action<JsonObject> change)
    {
        var row = _rows.Single(r => r.Ds == ds && which(r.Props));
        change(row.Props);
        row.Edited = Tick();
    }

    /// <summary>Rows deleted in Notion.</summary>
    public void Remove(string ds, Func<JsonObject, bool> which) => _rows.RemoveAll(r => r.Ds == ds && which(r.Props));

    /// <summary>Someone ticking, retyping, adding or removing a to-do on a day page in Notion.</summary>
    public void EditTodo(string text, Action<string, bool> change) => ChangeTodo(text, (b, _) => change(b.Text, b.Done));

    public void TickTodo(string text, bool done) => ChangeTodo(text, (b, _) => b.Done = done);

    public void RetypeTodo(string text, string newText) => ChangeTodo(text, (b, _) => b.Text = newText);

    public void RemoveTodo(string text) => ChangeTodo(text, (b, row) => row.Blocks.Remove(b));

    public void AddTodoByHand(string pageTitle, string text)
    {
        var row = _rows.Single(r => r.Ds == Notes && NotionProps.GetText(r.Props, "Day") == pageTitle);
        row.Blocks.Add(new Block(Guid.NewGuid().ToString(), text, false, Tick()));
        row.Edited = _clock;
    }

    private void ChangeTodo(string text, Action<Block, Row> change)
    {
        var row = _rows.Single(r => r.Blocks.Any(b => b.Text == text));
        var block = row.Blocks.Single(b => b.Text == text);
        change(block, row);
        block.Edited = Tick();
        row.Edited = _clock;
    }

    public IReadOnlyList<string> PageTitles(string ds) => _rows.Where(r => r.Ds == ds).Select(r => NotionProps.GetText(r.Props, "Day")).ToList();

    public IReadOnlyList<(string Text, bool Done)> Todos(string pageTitle) =>
        _rows.Single(r => r.Ds == Notes && NotionProps.GetText(r.Props, "Day") == pageTitle).Blocks.Select(b => (b.Text, b.Done)).ToList();

    /// <summary>A row added by hand in Notion: no Item ID, no Device.</summary>
    public void AddByHand(string ds, JsonObject props) => _rows.Add(new Row(Guid.NewGuid().ToString(), ds, Tick(), props));

    private static NotionPage ToPage(Row r) => new(r.Id, r.Edited, r.Created, (JsonObject)r.Props.DeepClone());

    private static NotionBlock ToBlock(Block b) => new(b.Id, b.Edited, b.Created, b.Text, b.Done);
}

public sealed class NotionSyncTests
{
    private static readonly DateTime Noon = new(2026, 12, 20, 12, 0, 0, DateTimeKind.Local);
    private static readonly DateOnly Today = DateOnly.FromDateTime(Noon);
    private const string DayTitle = "2026-12-20 · PC-pc1";

    private static Change At(DateTime when, string device) => new(device, when);

    private static readonly NotionSync.Marshal Direct = work => { work(); return Task.CompletedTask; };

    private sealed class Device(FakeNotion notion, string id)
    {
        public Journal Journal { get; } = new();
        public NotionSyncState State { get; } = new();
        public int Saves { get; private set; }

        public Task<SyncReport> SyncAsync() =>
            new NotionSync(notion, State, id, "PC-" + id).SyncAsync(Journal, Direct, () => Saves++, Today);

        public Change Now(int minutes = 0) => At(Noon.AddMinutes(minutes), id);
    }

    [Fact]
    public async Task First_sync_makes_a_day_page_with_the_notes_as_checkboxes_and_sends_the_book_and_day()
    {
        var notion = new FakeNotion();
        var pc = new Device(notion, "pc1");
        pc.Journal.AddNote(pc.Now(), "Call the electrician");
        var done = pc.Journal.AddNote(pc.Now(1), "Pay rent")!;
        pc.Journal.ToggleNote(pc.Now(2), done.Id);
        pc.Journal.AddBook(pc.Now(), "Deep Work", "Cal Newport", 300, 40, new DateOnly(2027, 1, 30));
        pc.Journal.AddWater(pc.Now(), 3);

        var report = await pc.SyncAsync();

        Assert.Equal(new SyncReport(0, 3, 1), report);
        Assert.Equal([DayTitle], notion.PageTitles(FakeNotion.Notes));
        Assert.Equal([("Call the electrician", false), ("Pay rent", true)], notion.Todos(DayTitle));
        var books = await notion.QueryAsync(FakeNotion.Books, null, default);
        Assert.Equal("Deep Work", NotionProps.GetText(books[0].Properties, "Title"));
        Assert.Equal("pc1", NotionProps.GetText(books[0].Properties, "Device"));
        Assert.Equal(40, NotionProps.GetNumber(books[0].Properties, "Current page"));
        Assert.Equal(1, notion.Count(FakeNotion.Daily));
        // every table says which system it came from, next to the machine id
        foreach (var ds in new[] { FakeNotion.Notes, FakeNotion.Books, FakeNotion.Daily })
            Assert.All(await notion.QueryAsync(ds, null, default), r => Assert.Equal("PC-pc1", NotionProps.GetText(r.Properties, "System")));
    }

    [Fact]
    public async Task Rows_written_before_system_names_existed_get_one()
    {
        var notion = new FakeNotion();
        var pc = new Device(notion, "pc1");
        pc.Journal.AddNote(pc.Now(), "Old note");
        pc.Journal.AddBook(pc.Now(), "Deep Work", "", 0, 0, null);
        pc.Journal.AddWater(pc.Now(), 1);
        await pc.SyncAsync();
        foreach (var ds in new[] { FakeNotion.Notes, FakeNotion.Books, FakeNotion.Daily })
            notion.ClearQuietly(ds, "System");

        await pc.SyncAsync();

        foreach (var ds in new[] { FakeNotion.Notes, FakeNotion.Books })
            Assert.All(await notion.QueryAsync(ds, null, default), r => Assert.Equal("PC-pc1", NotionProps.GetText(r.Properties, "System")));
        Assert.Equal([("Old note", false)], notion.Todos(DayTitle)); // and the checkboxes are untouched
        Assert.Single(pc.Journal.LiveNotes);
        Assert.Equal(new SyncReport(0, 0, 0), await pc.SyncAsync());
    }

    [Fact]
    public async Task Notes_go_on_the_page_of_the_day_they_were_made()
    {
        var notion = new FakeNotion();
        var pc = new Device(notion, "pc1");
        pc.Journal.AddNote(At(Noon.AddDays(-1), "pc1"), "Yesterday's");
        pc.Journal.AddNote(pc.Now(), "Today's");

        await pc.SyncAsync();

        Assert.Equal(["2026-12-19 · PC-pc1", DayTitle], notion.PageTitles(FakeNotion.Notes).Order());
        Assert.Equal([("Yesterday's", false)], notion.Todos("2026-12-19 · PC-pc1"));
    }

    [Fact]
    public async Task This_machine_is_named_in_the_Devices_table_and_a_rename_there_names_new_pages()
    {
        var notion = new FakeNotion();
        var pc = new Device(notion, "pc1");
        await pc.SyncAsync();
        var row = (await notion.QueryAsync(FakeNotion.Devices, null, default)).Single();
        Assert.Equal("PC-pc1", NotionProps.GetText(row.Properties, "Name"));
        Assert.Equal("pc1", NotionProps.GetText(row.Properties, "Machine ID"));

        notion.Edit(FakeNotion.Devices, _ => true, p => p["Name"] = NotionProps.Title("Office PC"));
        pc.Journal.AddNote(pc.Now(), "After the rename");
        await pc.SyncAsync();

        Assert.Contains("2026-12-20 · Office PC", notion.PageTitles(FakeNotion.Notes));
        Assert.Equal(1, notion.Count(FakeNotion.Devices)); // still one row
    }

    [Fact]
    public async Task A_second_sync_with_nothing_changed_writes_nothing()
    {
        var notion = new FakeNotion();
        var pc = new Device(notion, "pc1");
        pc.Journal.AddNote(pc.Now(), "One");
        pc.Journal.AddBook(pc.Now(), "Deep Work", "", 0, 0, null);
        pc.Journal.AddWater(pc.Now(), 1);
        await pc.SyncAsync();
        var writes = notion.Writes;

        var report = await pc.SyncAsync();

        Assert.Equal(new SyncReport(0, 0, 0), report);
        Assert.Equal(writes, notion.Writes);
    }

    [Fact]
    public async Task A_local_change_updates_only_that_checkbox()
    {
        var notion = new FakeNotion();
        var pc = new Device(notion, "pc1");
        var note = pc.Journal.AddNote(pc.Now(), "One")!;
        pc.Journal.AddNote(pc.Now(), "Two");
        await pc.SyncAsync();

        pc.Journal.ToggleNote(pc.Now(5), note.Id);
        var report = await pc.SyncAsync();

        Assert.Equal(1, report.Pushed);
        Assert.Equal([("One", true), ("Two", false)], notion.Todos(DayTitle));
    }

    [Fact]
    public async Task Ticking_a_checkbox_in_Notion_marks_the_note_done_and_is_not_sent_back()
    {
        var notion = new FakeNotion();
        var pc = new Device(notion, "pc1");
        var note = pc.Journal.AddNote(pc.Now(), "Buy milk")!;
        await pc.SyncAsync();

        notion.TickTodo("Buy milk", true);
        var writes = notion.Writes;
        var report = await pc.SyncAsync();

        Assert.Equal(1, report.Pulled);
        var mine = pc.Journal.Notes.Single(n => n.Id == note.Id);
        Assert.True(mine.Done);
        Assert.NotNull(mine.DoneAt);
        Assert.Equal(1, pc.Saves);
        Assert.Equal(writes, notion.Writes);
        Assert.Equal(new SyncReport(0, 0, 0), await pc.SyncAsync()); // and it stays settled
    }

    [Fact]
    public async Task Retyping_a_to_do_in_Notion_changes_the_note_text()
    {
        var notion = new FakeNotion();
        var pc = new Device(notion, "pc1");
        pc.Journal.AddNote(pc.Now(), "Buy milk");
        await pc.SyncAsync();

        notion.RetypeTodo("Buy milk", "Buy oat milk");
        await pc.SyncAsync();

        Assert.Equal("Buy oat milk", Assert.Single(pc.Journal.LiveNotes).Text);
    }

    [Fact]
    public async Task A_to_do_added_by_hand_in_a_day_page_becomes_one_note()
    {
        var notion = new FakeNotion();
        var pc = new Device(notion, "pc1");
        pc.Journal.AddNote(pc.Now(), "Made here");
        await pc.SyncAsync();

        notion.AddTodoByHand(DayTitle, "From my phone");
        await pc.SyncAsync();
        await pc.SyncAsync();

        Assert.Equal(["Made here", "From my phone"], pc.Journal.LiveNotes.Select(n => n.Text).Order(StringComparer.Ordinal).Reverse());
        Assert.Equal(2, notion.Todos(DayTitle).Count); // not duplicated either way
    }

    [Fact]
    public async Task Removing_a_to_do_in_Notion_deletes_the_note()
    {
        var notion = new FakeNotion();
        var pc = new Device(notion, "pc1");
        pc.Journal.AddNote(pc.Now(), "Keep");
        pc.Journal.AddNote(pc.Now(), "Drop");
        await pc.SyncAsync();

        notion.RemoveTodo("Drop");
        await pc.SyncAsync();

        Assert.Equal(["Keep"], pc.Journal.LiveNotes.Select(n => n.Text));
        Assert.Equal(new SyncReport(0, 0, 0), await pc.SyncAsync());
    }

    [Fact]
    public async Task Deleting_a_note_here_removes_its_checkbox()
    {
        var notion = new FakeNotion();
        var pc = new Device(notion, "pc1");
        var note = pc.Journal.AddNote(pc.Now(), "Old")!;
        pc.Journal.AddNote(pc.Now(), "Stays");
        await pc.SyncAsync();

        pc.Journal.DeleteNote(pc.Now(5), note.Id);
        await pc.SyncAsync();

        Assert.Equal([("Stays", false)], notion.Todos(DayTitle));
    }

    [Fact]
    public async Task A_note_edited_here_after_its_checkbox_was_removed_in_Notion_comes_back()
    {
        var notion = new FakeNotion();
        var pc = new Device(notion, "pc1");
        var note = pc.Journal.AddNote(pc.Now(), "Important")!;
        await pc.SyncAsync();

        notion.RemoveTodo("Important");
        pc.Journal.ToggleNote(pc.Now(3 * 24 * 60), note.Id); // edited here, later than the removal
        await pc.SyncAsync();

        Assert.Equal([("Important", true)], notion.Todos(DayTitle));
        Assert.Single(pc.Journal.LiveNotes);
    }

    [Fact]
    public async Task A_book_row_made_by_hand_in_Notion_becomes_one_book_with_an_id()
    {
        var notion = new FakeNotion();
        var pc = new Device(notion, "pc1");
        notion.AddByHand(FakeNotion.Books, new JsonObject
        {
            ["Title"] = NotionProps.Title("Sapiens"),
            ["Total pages"] = NotionProps.Number(500),
        });

        await pc.SyncAsync();
        await pc.SyncAsync();

        var book = Assert.Single(pc.Journal.Books);
        Assert.Equal(("Sapiens", 500), (book.Title, book.TotalPages));
        Assert.Equal(1, notion.Count(FakeNotion.Books)); // no duplicate rows
        var row = (await notion.QueryAsync(FakeNotion.Books, null, default)).Single();
        Assert.Equal(book.Id.ToString(), NotionProps.GetText(row.Properties, "Item ID"));
    }

    [Fact]
    public async Task Two_devices_share_notes_and_the_newest_edit_wins()
    {
        var notion = new FakeNotion();
        var pc = new Device(notion, "pc");
        var laptop = new Device(notion, "laptop");
        pc.Journal.AddNote(pc.Now(), "Plan the trip");
        await pc.SyncAsync();
        await laptop.SyncAsync();
        Assert.Equal("Plan the trip", Assert.Single(laptop.Journal.LiveNotes).Text);

        // The laptop knows the same note by its own id: notes are matched by their checkbox in Notion.
        laptop.Journal.ToggleNote(laptop.Now(3 * 24 * 60 + 5), laptop.Journal.LiveNotes.Single().Id); // days later
        await laptop.SyncAsync();
        await pc.SyncAsync();

        Assert.True(pc.Journal.Notes.Single().Done);
        Assert.Single(notion.PageTitles(FakeNotion.Notes)); // the laptop edited the pc's page, it made none
        Assert.Equal(2, notion.Count(FakeNotion.Devices));
    }

    [Fact]
    public async Task A_deleted_note_stays_deleted_on_the_other_device()
    {
        var notion = new FakeNotion();
        var pc = new Device(notion, "pc");
        var laptop = new Device(notion, "laptop");
        var note = pc.Journal.AddNote(pc.Now(), "Old")!;
        await pc.SyncAsync();
        await laptop.SyncAsync();

        pc.Journal.DeleteNote(pc.Now(3 * 24 * 60), note.Id);
        await pc.SyncAsync();
        await laptop.SyncAsync();

        Assert.Empty(laptop.Journal.LiveNotes);
        Assert.Empty(pc.Journal.LiveNotes);
    }

    [Fact]
    public async Task A_book_row_removed_in_Notion_is_put_back_rather_than_lost()
    {
        var notion = new FakeNotion();
        var pc = new Device(notion, "pc1");
        pc.Journal.AddBook(pc.Now(), "Deep Work", "", 0, 0, null);
        await pc.SyncAsync();
        // A new Notion workspace copy: same titles, no rows. The state still remembers the old row.
        var fresh = new FakeNotion();

        await new NotionSync(fresh, pc.State, "pc1", "PC").SyncAsync(pc.Journal, Direct, () => { }, Today);

        Assert.Equal(1, fresh.Count(FakeNotion.Books));
    }

    [Fact]
    public async Task A_missing_database_says_which_one_and_what_to_do()
    {
        var notion = new FakeNotion();
        notion.Titles.Remove(NotionSync.BooksTitle);

        var ex = await Assert.ThrowsAsync<NotionException>(() => new Device(notion, "pc1").SyncAsync());

        Assert.Contains("Chaathan Books", ex.Message);
        Assert.Contains("Share", ex.Message);
    }

    [Fact]
    public async Task The_daily_log_follows_the_day_and_is_kept_per_device()
    {
        var notion = new FakeNotion();
        var pc = new Device(notion, "pc");
        var laptop = new Device(notion, "laptop");
        pc.Journal.AddWater(pc.Now(), 2);
        laptop.Journal.AddWater(laptop.Now(), 5);
        await pc.SyncAsync();
        await laptop.SyncAsync();
        pc.Journal.AddWater(pc.Now(1), 1);
        await pc.SyncAsync();

        var rows = await notion.QueryAsync(FakeNotion.Daily, null, default);

        Assert.Equal(2, rows.Count); // one row per device and day, never overwriting each other
        Assert.Equal([3.0, 5.0], rows.Select(r => NotionProps.GetNumber(r.Properties, "Water glasses")!.Value).Order());
    }

    // ---- the HTTP client ----

    private sealed class Script(params Func<HttpRequestMessage, HttpResponseMessage>[] replies) : HttpMessageHandler
    {
        public List<(HttpMethod Method, string Path, string Body, string? Version, string? Auth)> Calls { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
            Calls.Add((request.Method, request.RequestUri!.AbsolutePath, body,
                request.Headers.GetValues("Notion-Version").Single(), request.Headers.Authorization?.ToString()));
            return replies[Math.Min(Calls.Count, replies.Length) - 1](request);
        }
    }

    private static HttpResponseMessage Json(HttpStatusCode code, string json) =>
        new(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    [Fact]
    public async Task The_client_pages_through_results_and_sends_the_token_and_version()
    {
        var handler = new Script(
            _ => Json(HttpStatusCode.OK, """{"results":[{"id":"a","last_edited_time":"2026-12-21T09:01:00.000Z","created_time":"2026-12-21T09:00:00.000Z","properties":{}}],"has_more":true,"next_cursor":"c2"}"""),
            _ => Json(HttpStatusCode.OK, """{"results":[{"id":"b","last_edited_time":"2026-12-21T09:02:00.000Z","created_time":"2026-12-21T09:00:00.000Z","properties":{}},{"id":"gone","in_trash":true,"properties":{}}],"has_more":false}"""));
        var client = new NotionClient(new HttpClient(handler), "ntn_test", TimeSpan.Zero);

        var pages = await client.QueryAsync("ds1", null, default);

        Assert.Equal(["a", "b"], pages.Select(p => p.Id));
        Assert.Equal(new DateTime(2026, 12, 21, 9, 1, 0, DateTimeKind.Utc), pages[0].LastEdited);
        Assert.All(handler.Calls, c => Assert.Equal("2025-09-03", c.Version));
        Assert.All(handler.Calls, c => Assert.Equal("Bearer ntn_test", c.Auth));
        Assert.Equal("/v1/data_sources/ds1/query", handler.Calls[0].Path);
        Assert.Contains("\"start_cursor\":\"c2\"", handler.Calls[1].Body);
    }

    [Fact]
    public async Task The_client_waits_and_retries_when_Notion_says_slow_down()
    {
        var handler = new Script(
            _ => new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Content = new StringContent("{}") },
            _ => Json(HttpStatusCode.OK, """{"id":"p","last_edited_time":"2026-12-21T09:00:00Z","created_time":"2026-12-21T09:00:00Z","properties":{}}"""));
        var client = new NotionClient(new HttpClient(handler), "ntn_test", TimeSpan.Zero);

        var page = await client.UpdateAsync("p", new JsonObject(), default);

        Assert.Equal("p", page.Id);
        Assert.Equal(2, handler.Calls.Count);
    }

    [Fact]
    public async Task The_client_explains_a_rejected_token_and_an_unshared_page()
    {
        var client = new NotionClient(new HttpClient(new Script(
            _ => Json(HttpStatusCode.Unauthorized, """{"message":"API token is invalid."}"""),
            _ => Json(HttpStatusCode.NotFound, """{"message":"Could not find database"}"""))), "ntn_bad", TimeSpan.Zero);

        var bad = await Assert.ThrowsAsync<NotionException>(() => client.WhoAmIAsync());
        var unshared = await Assert.ThrowsAsync<NotionException>(() => client.QueryAsync("ds", null, default));

        Assert.Contains("token", bad.Message);
        Assert.Contains("Share the Chaathan page", unshared.Message);
    }

    [Fact]
    public async Task The_client_finds_a_database_by_its_exact_title()
    {
        var client = new NotionClient(new HttpClient(new Script(_ => Json(HttpStatusCode.OK, """
            {"results":[
              {"object":"data_source","id":"other","title":[{"plain_text":"Chaathan Books (old)"}]},
              {"object":"data_source","id":"trashed","in_trash":true,"title":[{"plain_text":"Chaathan Books"}]},
              {"object":"data_source","id":"yes","title":[{"plain_text":"Chaathan Books"}]}]}
            """))), "ntn_test", TimeSpan.Zero);

        Assert.Equal("yes", await client.FindDataSourceAsync("Chaathan Books", default));
    }
}
