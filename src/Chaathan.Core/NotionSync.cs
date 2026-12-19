using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Chaathan.Core;

/// <summary>Notion sync settings kept in settings.json. The token is not here: it is kept encrypted apart.</summary>
public sealed class NotionSettings
{
    /// <summary>Sync on its own (after changes, on a timer, at start). "Sync now" works either way.</summary>
    public bool Enabled { get; set; }
}

/// <summary>What was last seen of one book in Notion, so only real changes travel.</summary>
public sealed class SyncedItem
{
    /// <summary>The row's last-edited time when we last read or wrote it.</summary>
    public DateTime LastEdited { get; set; }
    /// <summary>The item's own UpdatedAt at that time.</summary>
    public DateTime LocalUpdated { get; set; }
}

/// <summary>Where a note lives in Notion: a to-do block inside a day page.</summary>
public sealed class SyncedNote
{
    /// <summary>Empty once the block is gone (deleted in Notion, or the note was deleted here).</summary>
    public string BlockId { get; set; } = "";
    public string PageId { get; set; } = "";
    /// <summary>The block's last-edited time when we last read or wrote it.</summary>
    public DateTime LastEdited { get; set; }
    /// <summary>The note's own UpdatedAt at that time.</summary>
    public DateTime LocalUpdated { get; set; }
}

/// <summary>Kept in notion-sync.json next to the journal.</summary>
public sealed class NotionSyncState
{
    public string? NotesId { get; set; }
    public string? BooksId { get; set; }
    public string? DailyId { get; set; }
    public string? DevicesId { get; set; }
    public DateTime? LastSyncUtc { get; set; }
    /// <summary>Books by id.</summary>
    public Dictionary<string, SyncedItem> Items { get; set; } = [];
    /// <summary>Notes by id.</summary>
    public Dictionary<string, SyncedNote> Notes { get; set; } = [];
    /// <summary>Day pages: last-edited time seen after our last write (page id → time).</summary>
    public Dictionary<string, DateTime> Pages { get; set; } = [];
    /// <summary>The values last written for each day (date → fingerprint).</summary>
    public Dictionary<string, string> Days { get; set; } = [];
    public DateTime? DeviceSeenUtc { get; set; }
}

public sealed class NotionSyncStateStore(string folder)
{
    public string FilePath => Path.Combine(folder, "notion-sync.json");

    public NotionSyncState Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<NotionSyncState>(File.ReadAllText(FilePath), SettingsStore.JsonOptions) ?? new();
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            // a broken state only means the next sync compares everything again
        }
        return new NotionSyncState();
    }

    public void Save(NotionSyncState state)
    {
        Directory.CreateDirectory(folder);
        var temp = FilePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(state, SettingsStore.JsonOptions));
        File.Move(temp, FilePath, overwrite: true);
    }
}

public sealed record SyncReport(int Pulled, int Pushed, int Days)
{
    public override string ToString() => Pulled + Pushed + Days == 0
        ? "Up to date"
        : $"{Pulled} from Notion, {Pushed} sent, {Days} day{(Days == 1 ? "" : "s")} logged";
}

/// <summary>
/// Two-way sync of notes and books with the Chaathan page in Notion, plus a one-way mirror of the
/// daily log. Each note is a to-do checkbox inside that day's page for this system
/// ("2026-12-19 · PC-NAME"); a book is a row. Items are matched by Item ID (books) or by the block
/// they sit in (notes); the newest change wins, the same rule as <see cref="Journal.Merge"/>. Notion
/// keeps edit times only to the minute, so something counts as edited elsewhere when its time differs
/// from the one we saw after our own last write.
/// </summary>
public sealed class NotionSync(INotionApi api, NotionSyncState state, string deviceId, string machineName)
{
    public const string NotesTitle = "Chaathan Notes";
    public const string BooksTitle = "Chaathan Books";
    public const string DailyTitle = "Chaathan Daily Log";
    public const string DevicesTitle = "Chaathan Devices";
    public const int DailyDays = 30;
    /// <summary>Day pages this recent are always read; older ones only when their edit time moved.</summary>
    public const int AlwaysReadDays = 3;

    /// <summary>Runs work on the thread that owns the journal.</summary>
    public delegate Task Marshal(Action work);

    private enum NoteAct { Create, Update, Delete }

    private sealed record NotePush(NoteAct Act, Guid Id, string Text, bool Done, DateOnly Day, DateTime LocalUpdated);

    private sealed record BookPush(Guid Id, string? PageId, JsonObject Props, DateTime LocalUpdated);

    private sealed record DayPush(string Date, string? PageId, JsonObject Props, string Fingerprint);

    private sealed record Seen(Stamped Item, DateTime Edited, string BlockId, string PageId);

    /// <summary>The name this system goes by in Notion (renamed there, it changes here); set by a sync.</summary>
    public string SystemName { get; private set; } = "";

    /// <summary>Machine id → system name, from the Devices table.</summary>
    private readonly Dictionary<string, string> _names = [];

    private string NameOf(string id) =>
        id == deviceId ? SystemName
        : _names.TryGetValue(id, out var name) ? name
        : id == "notion" ? "Notion" : "";

    public async Task<SyncReport> SyncAsync(Journal journal, Marshal onJournal, Action saveJournal, DateOnly today,
        CancellationToken ct = default)
    {
        SystemName = machineName;
        state.NotesId ??= await FindAsync(NotesTitle, ct);
        state.BooksId ??= await FindAsync(BooksTitle, ct);
        state.DailyId ??= await FindAsync(DailyTitle, ct);
        state.DevicesId ??= await FindAsync(DevicesTitle, ct);
        await RegisterDeviceAsync(ct);

        var pulled = 0;
        var pushed = 0;

        // ---- read Notion: day pages and the to-dos in them ----
        var pages = new Dictionary<(string Device, DateOnly Day), NotionPage>();
        foreach (var page in await api.QueryAsync(state.NotesId, null, ct))
            if (NotionProps.GetDay(page.Properties, "Date") is { } day)
                pages.TryAdd((NotionProps.GetText(page.Properties, "Device"), day), page);

        var remote = new Journal { Habits = [] }; // only what changed in Notion, to merge in
        var seen = new Dictionary<Guid, Seen>(); // notes that came from Notion this time
        var gone = new HashSet<Guid>();          // notes whose block vanished from a page we read
        var liveBlocks = new HashSet<Guid>();     // notes whose block we saw this time
        var blockOwner = state.Notes.Where(n => n.Value.BlockId.Length > 0)
            .ToDictionary(n => n.Value.BlockId, n => Guid.Parse(n.Key));

        foreach (var ((device, day), page) in pages)
        {
            if (device == deviceId && NotionProps.GetText(page.Properties, "System") != SystemName)
                state.Pages.Remove((await api.UpdateAsync(page.Id, new JsonObject { ["System"] = NotionProps.Rich(SystemName) }, ct)).Id);
            var due = day >= today.AddDays(-AlwaysReadDays + 1)
                || !state.Pages.TryGetValue(page.Id, out var known) || known != page.LastEdited;
            if (!due) continue;

            var blocks = await api.GetTodosAsync(page.Id, ct);
            var present = new HashSet<string>(blocks.Select(b => b.Id));
            foreach (var block in blocks)
            {
                var id = blockOwner.TryGetValue(block.Id, out var owner) ? owner : Guid.NewGuid();
                if (!blockOwner.ContainsKey(block.Id))
                {
                    // Written down now, so a failure later can't make this to-do two notes here.
                    state.Notes[id.ToString()] = new SyncedNote { BlockId = block.Id, PageId = page.Id };
                    blockOwner[block.Id] = id;
                }
                liveBlocks.Add(id);
                var mine = state.Notes[id.ToString()];
                if (mine.LastEdited == block.LastEdited && mine.PageId == page.Id) continue;
                if (block.Text.Length == 0) continue; // an empty to-do is not a note yet
                var note = ReadNote(block, id);
                remote.Notes.Add(note);
                seen[id] = new Seen(note, block.LastEdited, block.Id, page.Id);
            }
            // A to-do removed from the page in Notion is a note deleted there.
            foreach (var key in state.Notes.Where(n => n.Value.PageId == page.Id && n.Value.BlockId.Length > 0 && !present.Contains(n.Value.BlockId)).Select(n => n.Key).ToList())
            {
                var id = Guid.Parse(key);
                gone.Add(id);
                var tombstone = new NoteItem { Id = id, Deleted = true, UpdatedAt = page.LastEdited, DeviceId = "notion", Created = DateTime.Now };
                remote.Notes.Add(tombstone);
                seen[id] = new Seen(tombstone, DateTime.MinValue, "", page.Id);
            }
            state.Pages[page.Id] = page.LastEdited;
        }

        // ---- read Notion: books ----
        var bookRows = new Dictionary<Guid, NotionPage>(); // Item ID → its row
        var bookSeen = new Dictionary<Guid, (Stamped Item, DateTime Edited)>();
        foreach (var read in await api.QueryAsync(state.BooksId, null, ct))
        {
            if (NotionProps.GetText(read.Properties, "Title").Length == 0 && !NotionProps.GetBool(read.Properties, "Deleted")) continue;
            var (id, page) = await WithItemIdAsync(read, ct);
            bookRows[id] = page;
            if (!state.Items.TryGetValue(id.ToString(), out var s) || s.LastEdited != page.LastEdited)
            {
                var book = ReadBook(page, id);
                remote.Books.Add(book);
                bookSeen[id] = (book, page.LastEdited);
            }
        }

        // ---- read Notion: this system's days ----
        var dayRows = new Dictionary<DateOnly, string>();
        var mineFilter = new JsonObject { ["property"] = "Device", ["rich_text"] = new JsonObject { ["equals"] = deviceId } };
        foreach (var page in await api.QueryAsync(state.DailyId, mineFilter, ct))
            if (NotionProps.GetDay(page.Properties, "Date") is { } day) dayRows.TryAdd(day, page.Id);

        // ---- merge into the journal, and decide what to send ----
        var notePushes = new List<NotePush>();
        var bookPushes = new List<BookPush>();
        var days = new List<DayPush>();
        await onJournal(() =>
        {
            // Notion keeps less than we do: don't let that change what it only echoes.
            foreach (var n in remote.Notes.Where(n => !n.Deleted))
                if (journal.Notes.FirstOrDefault(x => x.Id == n.Id) is { } local)
                {
                    n.Created = local.Created;
                    if (local.Done && n.Done && local.DoneAt is { } at) n.DoneAt = at;
                }
            foreach (var b in remote.Books)
                if (journal.Books.FirstOrDefault(x => x.Id == b.Id) is { } local && ToSecond(local.PickedAt) == b.PickedAt)
                    b.PickedAt = local.PickedAt;

            journal.Merge(remote);
            foreach (var n in journal.Notes) VisitNote(n);
            foreach (var b in journal.Books) VisitBook(b);
            if (pulled > 0) saveJournal();

            var habits = journal.LiveHabits.ToList();
            for (var d = today.AddDays(-DailyDays + 1); d <= today; d = d.AddDays(1))
            {
                var sleep = journal.SleepOn(d)?.Hours;
                var done = habits.Count(h => journal.IsDone(h, d));
                double water = journal.Glasses(d), minutes = journal.ReadingMinutes(d), pages = journal.ReadingPages(d);
                if (water + minutes + pages + done == 0 && sleep is null) continue;

                var date = d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var score = journal.DayScore(d);
                var fingerprint = string.Join('|', SystemName, water, minutes, pages, sleep, done, habits.Count, score);
                if (state.Days.TryGetValue(date, out var last) && last == fingerprint && dayRows.ContainsKey(d)) continue;
                days.Add(new DayPush(date, dayRows.GetValueOrDefault(d), new JsonObject
                {
                    ["Day"] = NotionProps.Title($"{date} · {SystemName}"),
                    ["Date"] = NotionProps.Date((DateOnly?)d),
                    ["Water glasses"] = NotionProps.Number(water),
                    ["Reading minutes"] = NotionProps.Number(minutes),
                    ["Reading pages"] = NotionProps.Number(pages),
                    ["Sleep hours"] = NotionProps.Number(sleep),
                    ["Habits done"] = NotionProps.Number(done),
                    ["Habits total"] = NotionProps.Number(habits.Count),
                    ["Day score"] = NotionProps.Number(score),
                    ["Device"] = NotionProps.Rich(deviceId),
                    ["System"] = NotionProps.Rich(SystemName),
                }, fingerprint));
            }
        });

        void VisitNote(NoteItem item)
        {
            var key = item.Id.ToString();
            if (seen.TryGetValue(item.Id, out var from) && ReferenceEquals(from.Item, item))
            {
                // Notion's version won: it is already in sync, nothing to send.
                var sn = state.Notes[key];
                sn.BlockId = from.BlockId;
                sn.PageId = from.PageId;
                sn.LastEdited = from.Edited;
                sn.LocalUpdated = item.UpdatedAt;
                pulled++;
                return;
            }
            state.Notes.TryGetValue(key, out var s);
            var hasBlock = s is { BlockId.Length: > 0 } && !gone.Contains(item.Id);
            var day = DateOnly.FromDateTime(item.Created);
            if (item.Deleted)
            {
                if (hasBlock) notePushes.Add(new NotePush(NoteAct.Delete, item.Id, "", false, day, item.UpdatedAt));
                return;
            }
            var inSync = hasBlock && !seen.ContainsKey(item.Id) && s!.LocalUpdated == item.UpdatedAt;
            if (inSync) return;
            notePushes.Add(new NotePush(hasBlock ? NoteAct.Update : NoteAct.Create, item.Id, item.Text, item.Done, day, item.UpdatedAt));
        }

        void VisitBook(Book item)
        {
            var key = item.Id.ToString();
            if (bookSeen.TryGetValue(item.Id, out var c) && ReferenceEquals(c.Item, item))
            {
                state.Items[key] = new SyncedItem { LastEdited = c.Edited, LocalUpdated = item.UpdatedAt };
                pulled++;
                return;
            }
            // A row that is gone from Notion (deleted there) is sent again, not forgotten.
            // (A row without its System name yet is sent too, so older rows get one.)
            var inSync = bookRows.TryGetValue(item.Id, out var row) && !bookSeen.ContainsKey(item.Id)
                && state.Items.TryGetValue(key, out var s) && s.LocalUpdated == item.UpdatedAt
                && NotionProps.GetText(row.Properties, "System") == NameOf(item.DeviceId);
            if (!inSync)
                bookPushes.Add(new BookPush(item.Id, row?.Id, BookProps(item), item.UpdatedAt));
        }

        // ---- write Notion: notes ----
        var touched = new HashSet<string>();
        foreach (var p in notePushes)
        {
            switch (p.Act)
            {
                case NoteAct.Delete:
                {
                    var s = state.Notes[p.Id.ToString()];
                    await api.DeleteBlockAsync(s.BlockId, ct);
                    touched.Add(s.PageId);
                    s.BlockId = "";
                    s.LocalUpdated = p.LocalUpdated;
                    pushed++;
                    break;
                }
                case NoteAct.Update:
                {
                    var s = state.Notes[p.Id.ToString()];
                    var block = await api.UpdateTodoAsync(s.BlockId, p.Text, p.Done, ct);
                    touched.Add(s.PageId);
                    (s.LastEdited, s.LocalUpdated) = (block.LastEdited, p.LocalUpdated);
                    pushed++;
                    break;
                }
            }
        }
        foreach (var group in notePushes.Where(p => p.Act == NoteAct.Create).GroupBy(p => p.Day).OrderBy(g => g.Key))
        {
            var page = pages.TryGetValue((deviceId, group.Key), out var existing)
                ? existing
                : await api.CreateAsync(state.NotesId, new JsonObject
                {
                    ["Day"] = NotionProps.Title($"{group.Key:yyyy-MM-dd} · {SystemName}"),
                    ["Date"] = NotionProps.Date((DateOnly?)group.Key),
                    ["Device"] = NotionProps.Rich(deviceId),
                    ["System"] = NotionProps.Rich(SystemName),
                }, ct);
            var list = group.ToList();
            var blocks = await api.AppendTodosAsync(page.Id, [.. list.Select(p => (p.Text, p.Done))], ct);
            for (var i = 0; i < list.Count; i++)
                state.Notes[list[i].Id.ToString()] = new SyncedNote
                {
                    BlockId = blocks[i].Id, PageId = page.Id, LastEdited = blocks[i].LastEdited, LocalUpdated = list[i].LocalUpdated,
                };
            touched.Add(page.Id);
            pushed += list.Count;
        }
        foreach (var pageId in touched)
            state.Pages[pageId] = (await api.GetPageAsync(pageId, ct)).LastEdited;

        // ---- write Notion: books and days ----
        foreach (var p in bookPushes)
        {
            var written = p.PageId is null
                ? await api.CreateAsync(state.BooksId, p.Props, ct)
                : await api.UpdateAsync(p.PageId, p.Props, ct);
            state.Items[p.Id.ToString()] = new SyncedItem { LastEdited = written.LastEdited, LocalUpdated = p.LocalUpdated };
            pushed++;
        }
        foreach (var d in days)
        {
            if (d.PageId is null) await api.CreateAsync(state.DailyId, d.Props, ct);
            else await api.UpdateAsync(d.PageId, d.Props, ct);
            state.Days[d.Date] = d.Fingerprint;
        }

        state.LastSyncUtc = DateTime.UtcNow;
        return new SyncReport(pulled, pushed, days.Count);
    }

    private async Task<string> FindAsync(string title, CancellationToken ct) =>
        await api.FindDataSourceAsync(title, ct)
        ?? throw new NotionException($"Can't find the Notion database \"{title}\". Share the Chaathan page with the Chaathan Sync connection.");

    /// <summary>Makes sure this machine has a row in the Devices table, and takes its name from there.</summary>
    private async Task RegisterDeviceAsync(CancellationToken ct)
    {
        var all = await api.QueryAsync(state.DevicesId!, null, ct);
        _names.Clear();
        foreach (var r in all)
            if (NotionProps.GetText(r.Properties, "Machine ID") is { Length: > 0 } machine && NotionProps.GetText(r.Properties, "Name") is { Length: > 0 } label)
                _names.TryAdd(machine, label);
        var row = all.FirstOrDefault(r => NotionProps.GetText(r.Properties, "Machine ID") == deviceId);
        var now = DateTime.UtcNow;
        if (row is null)
        {
            await api.CreateAsync(state.DevicesId!, new JsonObject
            {
                ["Name"] = NotionProps.Title(machineName),
                ["Machine ID"] = NotionProps.Rich(deviceId),
                ["Last seen"] = NotionProps.Date((DateTime?)now),
            }, ct);
            state.DeviceSeenUtc = now;
            SystemName = machineName;
            return;
        }
        SystemName = NotionProps.GetText(row.Properties, "Name") is { Length: > 0 } name ? name : machineName;
        var lastSeen = NotionProps.GetDateTime(row.Properties, "Last seen");
        if (lastSeen is null || now - lastSeen > TimeSpan.FromHours(1))
        {
            await api.UpdateAsync(row.Id, new JsonObject { ["Last seen"] = NotionProps.Date((DateTime?)now) }, ct);
            state.DeviceSeenUtc = now;
        }
    }

    /// <summary>A book row made by hand in Notion has no Item ID: give it one there at once, so a
    /// failed sync can't make the same row two books here.</summary>
    private async Task<(Guid Id, NotionPage Page)> WithItemIdAsync(NotionPage page, CancellationToken ct)
    {
        if (Guid.TryParse(NotionProps.GetText(page.Properties, "Item ID"), out var existing)) return (existing, page);
        var id = Guid.NewGuid();
        var updated = await api.UpdateAsync(page.Id, new JsonObject
        {
            ["Item ID"] = NotionProps.Rich(id.ToString()),
            ["Device"] = NotionProps.Rich("notion"),
        }, ct);
        return (id, updated);
    }

    private static DateTime ToSecond(DateTime d) => new(d.Ticks - d.Ticks % TimeSpan.TicksPerSecond, d.Kind);

    // ---- notes ----

    private static NoteItem ReadNote(NotionBlock block, Guid id)
    {
        var text = block.Text.ReplaceLineEndings(" ");
        return new NoteItem
        {
            Id = id,
            Text = text.Length <= Journal.MaxText ? text : text[..Journal.MaxText],
            Done = block.Checked,
            Created = block.Created.ToLocalTime(),
            DoneAt = block.Checked ? block.LastEdited.ToLocalTime() : null,
            UpdatedAt = block.LastEdited,
            DeviceId = "notion",
        };
    }

    // ---- books ----

    private JsonObject BookProps(Book b) => new()
    {
        ["Title"] = NotionProps.Title(b.Deleted || b.Title.Length == 0 ? "(deleted)" : b.Title),
        ["Author"] = NotionProps.Rich(b.Author),
        ["Total pages"] = NotionProps.Number(b.TotalPages),
        ["Current page"] = NotionProps.Number(b.CurrentPage),
        ["Added"] = NotionProps.Date((DateOnly?)b.Added),
        ["Finish by"] = NotionProps.Date(b.FinishBy),
        ["Finished"] = NotionProps.Date(b.Finished),
        ["Picked at"] = NotionProps.Date((DateTime?)b.PickedAt),
        ["Deleted"] = NotionProps.Check(b.Deleted),
        ["Item ID"] = NotionProps.Rich(b.Id.ToString()),
        ["Device"] = NotionProps.Rich(b.DeviceId),
        ["System"] = NotionProps.Rich(NameOf(b.DeviceId)),
    };

    private static Book ReadBook(NotionPage page, Guid id)
    {
        var p = page.Properties;
        var deleted = NotionProps.GetBool(p, "Deleted");
        var total = Math.Clamp((int)(NotionProps.GetNumber(p, "Total pages") ?? 0), 0, Journal.MaxPages);
        var current = Math.Clamp((int)(NotionProps.GetNumber(p, "Current page") ?? 0), 0, total > 0 ? total : Journal.MaxPages);
        return new Book
        {
            Id = id,
            Title = deleted ? "" : Clip(NotionProps.GetText(p, "Title"), Journal.MaxName * 2),
            Author = deleted ? "" : Clip(NotionProps.GetText(p, "Author"), Journal.MaxName * 2),
            TotalPages = total,
            CurrentPage = current,
            Added = NotionProps.GetDay(p, "Added") ?? DateOnly.FromDateTime(page.Created.ToLocalTime()),
            FinishBy = NotionProps.GetDay(p, "Finish by"),
            Finished = NotionProps.GetDay(p, "Finished"),
            PickedAt = NotionProps.GetDateTime(p, "Picked at") ?? page.Created,
            Deleted = deleted,
            UpdatedAt = page.LastEdited,
            DeviceId = NotionProps.GetText(p, "Device") is { Length: > 0 } device ? device : "notion",
        };
    }

    private static string Clip(string text, int max) => text.Length <= max ? text : text[..max];
}
