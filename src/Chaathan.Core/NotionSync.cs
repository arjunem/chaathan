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
    public string? CoursesId { get; set; }
    public string? LogId { get; set; }
    public string? LessonsId { get; set; }
    /// <summary>Lessons by id.</summary>
    public Dictionary<string, SyncedItem> Lessons { get; set; } = [];
    /// <summary>Courses by id.</summary>
    public Dictionary<string, SyncedItem> Courses { get; set; } = [];
    /// <summary>Learning Log rows read into the journal: page id → last-edited time.</summary>
    public Dictionary<string, DateTime> LogRows { get; set; } = [];
    /// <summary>This device's study minutes last written per course and day ("course|date" → fingerprint).</summary>
    public Dictionary<string, string> StudyDays { get; set; } = [];
    public string? ProjectsId { get; set; }
    public string? TimeLogId { get; set; }
    /// <summary>Projects by id.</summary>
    public Dictionary<string, SyncedItem> Projects { get; set; } = [];
    /// <summary>This device's project minutes last written per project and day ("project|date" → fingerprint).</summary>
    public Dictionary<string, string> WorkDays { get; set; } = [];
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
    public const string CoursesTitle = "Chaathan Courses";
    public const string LogTitle = "Chaathan Learning Log";
    public const string LessonsTitle = "Chaathan Lessons";
    public const string ProjectsTitle = "Chaathan Projects";
    public const string TimeLogTitle = "Chaathan Time Log";
    public const int DailyDays = 30;
    /// <summary>The Device the mobile page (mobile/) writes on what it makes. It logs project time as
    /// rows of its own, which every PC reads; a PC's own rows are never read back.</summary>
    public const string PhoneId = "phone";
    /// <summary>Day pages this recent are always read; older ones only when their edit time moved.</summary>
    public const int AlwaysReadDays = 3;

    /// <summary>Runs work on the thread that owns the journal.</summary>
    public delegate Task Marshal(Action work);

    private enum NoteAct { Create, Update, Delete }

    private sealed record NotePush(NoteAct Act, Guid Id, string Text, bool Done, DateOnly Day, DateTime LocalUpdated);

    private sealed record BookPush(Guid Id, string? PageId, JsonObject Props, DateTime LocalUpdated);

    private sealed record DayPush(string Date, string? PageId, JsonObject Props, string Fingerprint);

    private sealed record CoursePush(Guid Id, string? PageId, JsonObject Props, DateTime LocalUpdated);

    private sealed record LessonPush(Guid Id, Guid CourseId, string? PageId, JsonObject Props, DateTime LocalUpdated);

    private sealed record StudyPush(string Key, string? PageId, JsonObject Props, string Fingerprint);

    private sealed record ProjectPush(Guid Id, string? PageId, JsonObject Props, DateTime LocalUpdated);

    private sealed record WorkPush(string Key, Guid ProjectId, string? PageId, JsonObject Props, string Fingerprint);

    private sealed record Seen(Stamped Item, DateTime Edited, string BlockId, string PageId);

    /// <summary>The name this system goes by in Notion (renamed there, it changes here); set by a sync.</summary>
    public string SystemName { get; private set; } = "";

    /// <summary>Machine id → system name, from the Devices table.</summary>
    private readonly Dictionary<string, string> _names = [];

    private string NameOf(string id) =>
        id == deviceId ? SystemName
        : _names.TryGetValue(id, out var name) ? name
        : id == "notion" ? "Notion"
        : id == PhoneId ? "Phone" : "";

    public async Task<SyncReport> SyncAsync(Journal journal, Marshal onJournal, Action saveJournal, DateOnly today,
        CancellationToken ct = default)
    {
        SystemName = machineName;
        state.NotesId ??= await FindAsync(NotesTitle, ct);
        state.BooksId ??= await FindAsync(BooksTitle, ct);
        state.DailyId ??= await FindAsync(DailyTitle, ct);
        state.DevicesId ??= await FindAsync(DevicesTitle, ct);
        await RegisterDeviceAsync(ct);
        // Learning came later: a page without these databases still syncs the rest.
        state.CoursesId ??= await api.FindDataSourceAsync(CoursesTitle, ct);
        state.LogId ??= await api.FindDataSourceAsync(LogTitle, ct);
        state.LessonsId ??= await api.FindDataSourceAsync(LessonsTitle, ct);
        // So did projects.
        state.ProjectsId ??= await api.FindDataSourceAsync(ProjectsTitle, ct);
        state.TimeLogId ??= await api.FindDataSourceAsync(TimeLogTitle, ct);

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

        // ---- read Notion: courses ----
        var courseRows = new Dictionary<Guid, NotionPage>();
        var courseSeen = new Dictionary<Guid, (Stamped Item, DateTime Edited)>();
        if (state.CoursesId is { } coursesId)
            foreach (var read in await api.QueryAsync(coursesId, null, ct))
            {
                if (NotionProps.GetText(read.Properties, "Title").Length == 0 && !NotionProps.GetBool(read.Properties, "Deleted")) continue;
                var (id, page) = await WithItemIdAsync(read, ct);
                courseRows[id] = page;
                if (!state.Courses.TryGetValue(id.ToString(), out var s) || s.LastEdited != page.LastEdited)
                {
                    var course = ReadCourse(page, id);
                    remote.Courses.Add(course);
                    courseSeen[id] = (course, page.LastEdited);
                }
            }
        var courseOfPage = courseRows.ToDictionary(r => Bare(r.Value.Id), r => r.Key);

        // ---- read Notion: the syllabus ----
        var lessonRows = new Dictionary<Guid, NotionPage>();
        var lessonSeen = new Dictionary<Guid, (Stamped Item, DateTime Edited)>();
        if (state.LessonsId is { } lessonsId)
            foreach (var read in await api.QueryAsync(lessonsId, null, ct))
            {
                if (NotionProps.GetText(read.Properties, "Lesson").Length == 0 && !NotionProps.GetBool(read.Properties, "Deleted")) continue;
                var course = NotionProps.GetRelation(read.Properties, "Course").Select(Bare)
                    .Select(id => courseOfPage.TryGetValue(id, out var c) ? c : (Guid?)null).FirstOrDefault(c => c is not null);
                if (course is null) continue; // a lesson needs its course
                var (id, page) = await WithItemIdAsync(read, ct);
                lessonRows[id] = page;
                if (!state.Lessons.TryGetValue(id.ToString(), out var s) || s.LastEdited != page.LastEdited)
                {
                    var lesson = ReadLesson(page, id, course.Value);
                    remote.Lessons.Add(lesson);
                    lessonSeen[id] = (lesson, page.LastEdited);
                }
            }

        // ---- read Notion: the learning log ----
        // Sessions from the AI chats, typed in, or other devices' study minutes; this device's own
        // minutes rows are only written, never read back.
        var logPages = new HashSet<string>();
        var studyRows = new Dictionary<string, string>(); // this device's rows: Item ID → page id
        if (state.LogId is { } logId)
            foreach (var page in await api.QueryAsync(logId, null, ct))
            {
                var p = page.Properties;
                if (NotionProps.GetSelect(p, "Source") == "App" && NotionProps.GetText(p, "Device") == deviceId)
                {
                    studyRows.TryAdd(NotionProps.GetText(p, "Item ID"), page.Id);
                    continue;
                }
                logPages.Add(page.Id);
                if (state.LogRows.TryGetValue(page.Id, out var seenAt) && seenAt == page.LastEdited) continue;
                remote.Study.Add(ReadStudy(page, courseOfPage));
                state.LogRows[page.Id] = page.LastEdited;
                pulled++;
            }

        // ---- read Notion: projects ----
        var projectRows = new Dictionary<Guid, NotionPage>();
        var projectSeen = new Dictionary<Guid, (Stamped Item, DateTime Edited)>();
        if (state.ProjectsId is { } projectsId)
            foreach (var read in await api.QueryAsync(projectsId, null, ct))
            {
                if (NotionProps.GetText(read.Properties, "Name").Length == 0 && !NotionProps.GetBool(read.Properties, "Deleted")) continue;
                var (id, page) = await WithItemIdAsync(read, ct);
                projectRows[id] = page;
                if (!state.Projects.TryGetValue(id.ToString(), out var s) || s.LastEdited != page.LastEdited)
                {
                    var project = ReadProject(page, id);
                    remote.Projects.Add(project);
                    projectSeen[id] = (project, page.LastEdited);
                }
            }

        // ---- read Notion: this system's rows in the time log and the daily log ----
        var mineFilter = new JsonObject { ["property"] = "Device", ["rich_text"] = new JsonObject { ["equals"] = deviceId } };
        var workRows = new Dictionary<string, string>(); // Item ID → page id
        var phoneWork = new Dictionary<Guid, WorkEntry>(); // time logged on the phone, by its row's id
        if (state.TimeLogId is { } timeLogId)
        {
            foreach (var page in await api.QueryAsync(timeLogId, (JsonObject)mineFilter.DeepClone(), ct))
                workRows.TryAdd(NotionProps.GetText(page.Properties, "Item ID"), page.Id);
            if (state.ProjectsId is not null)
            {
                var projectOfPage = projectRows.ToDictionary(r => Bare(r.Value.Id), r => r.Key);
                var phoneFilter = new JsonObject { ["property"] = "Device", ["rich_text"] = new JsonObject { ["equals"] = PhoneId } };
                foreach (var page in await api.QueryAsync(timeLogId, phoneFilter, ct))
                    if (ReadPhoneWork(page, projectOfPage) is { } entry) phoneWork[entry.Id] = entry;
            }
        }
        var dayRows = new Dictionary<DateOnly, string>();
        foreach (var page in await api.QueryAsync(state.DailyId, mineFilter, ct))
            if (NotionProps.GetDay(page.Properties, "Date") is { } day) dayRows.TryAdd(day, page.Id);

        // ---- merge into the journal, and decide what to send ----
        var notePushes = new List<NotePush>();
        var bookPushes = new List<BookPush>();
        var days = new List<DayPush>();
        var coursePushes = new List<CoursePush>();
        var lessonPushes = new List<LessonPush>();
        var studyPushes = new List<StudyPush>();
        var projectPushes = new List<ProjectPush>();
        var workPushes = new List<WorkPush>();
        await onJournal(() =>
        {
            // A Learning Log row deleted in Notion takes its session out of the journal.
            if (state.LogId is not null)
            {
                var removed = journal.Study.RemoveAll(x => x.FromNotion && x.PageId is { } id && !logPages.Contains(id));
                foreach (var gone in state.LogRows.Keys.Where(k => !logPages.Contains(k)).ToList()) state.LogRows.Remove(gone);
                pulled += removed;
            }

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

            // Notion knows nothing of projects: a note edited there keeps the project it had here.
            foreach (var note in remote.Notes)
                note.ProjectId ??= journal.Notes.FirstOrDefault(n => n.Id == note.Id)?.ProjectId;
            foreach (var p in remote.Projects)
                if (journal.Projects.FirstOrDefault(x => x.Id == p.Id) is { } local)
                    (p.Added, p.WorkStart, p.WorkEnd) = (local.Added, local.WorkStart, local.WorkEnd); // not in Notion
            // The phone's time is a copy of its rows: a row changed or deleted there changes here too.
            if (state.TimeLogId is not null && state.ProjectsId is not null)
            {
                var had = journal.Work.Where(x => x.DeviceId == PhoneId).ToDictionary(x => x.Id);
                var changed = phoneWork.Values.Count(x => !had.TryGetValue(x.Id, out var old)
                    || (old.ProjectId, old.Date, old.Minutes, old.Note) != (x.ProjectId, x.Date, x.Minutes, x.Note));
                var dropped = had.Keys.Count(id => !phoneWork.ContainsKey(id));
                if (changed + dropped > 0)
                {
                    journal.Work.RemoveAll(x => x.DeviceId == PhoneId);
                    journal.Work.AddRange(phoneWork.Values);
                    pulled += changed + dropped;
                }
            }
            journal.Merge(remote);
            // A project deleted in Notion lets go of its timer and notes, as one deleted here does.
            journal.ReleaseDeletedProjects(new Change(deviceId, DateTime.Now));
            foreach (var n in journal.Notes) VisitNote(n);
            foreach (var b in journal.Books) VisitBook(b);
            foreach (var x in journal.Lessons) VisitLesson(x);
            // Lessons that came from Notion move their course's counts.
            var refreshed = journal.RefreshCourses(new Change(deviceId, DateTime.Now)) > 0;
            if (state.CoursesId is not null)
                foreach (var x in journal.Courses) VisitCourse(x);
            if (state.ProjectsId is not null)
                foreach (var x in journal.Projects) VisitProject(x);
            if (pulled > 0 || refreshed) saveJournal();

            // This device's study minutes: one row per course and day, as the daily log does.
            if (state.LogId is not null)
                for (var d = today.AddDays(-DailyDays + 1); d <= today; d = d.AddDays(1))
                    foreach (var group in journal.Study.Where(x => x.Date == d && !x.FromNotion && x.DeviceId == deviceId && x.CourseId is not null)
                                 .GroupBy(x => x.CourseId!.Value))
                    {
                        if (journal.Courses.FirstOrDefault(x => x.Id == group.Key) is not { } course) continue;
                        var minutes = Math.Max(0, group.Sum(x => x.Minutes));
                        var key = $"{group.Key}|{d:yyyy-MM-dd}";
                        var itemId = DayRowId(group.Key, d).ToString();
                        var row = studyRows.GetValueOrDefault(itemId);
                        if (row is null && minutes == 0) continue;
                        var coursePage = courseRows.TryGetValue(course.Id, out var cp) ? cp.Id : null;
                        var fingerprint = string.Join('|', minutes, course.ShortName, coursePage);
                        if (row is not null && state.StudyDays.TryGetValue(key, out var last) && last == fingerprint) continue;
                        studyPushes.Add(new StudyPush(key, row, new JsonObject
                        {
                            ["Session"] = NotionProps.Title($"{d:yyyy-MM-dd} · {(course.Deleted ? "(deleted)" : course.ShortName)} · {SystemName}"),
                            ["Date"] = NotionProps.Date((DateOnly?)d),
                            ["Course"] = NotionProps.Relation(coursePage is null ? [] : [coursePage]),
                            ["Minutes"] = NotionProps.Number(minutes),
                            ["Source"] = NotionProps.Select("App"),
                            ["Item ID"] = NotionProps.Rich(itemId),
                            ["Device"] = NotionProps.Rich(deviceId),
                        }, fingerprint));
                    }

            // This device's project time: one row per project and day, for as far back as time can be
            // logged. The rows of a deleted project stay as they are.
            if (state.TimeLogId is not null)
                foreach (var group in journal.Work
                             .Where(x => x.DeviceId == deviceId && x.Date <= today && x.Date >= today.AddDays(-Journal.MaxLogDaysBack))
                             .GroupBy(x => (x.ProjectId, x.Date)).OrderBy(g => g.Key.Date))
                {
                    if (journal.LiveProject(group.Key.ProjectId) is not { } project) continue;
                    var minutes = Math.Max(0, group.Sum(x => x.Minutes));
                    var date = group.Key.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    var key = $"{project.Id}|{date}";
                    var itemId = DayRowId(project.Id, group.Key.Date).ToString();
                    var row = workRows.GetValueOrDefault(itemId);
                    if (row is null && minutes == 0) continue;
                    var note = string.Join("; ", group.Select(x => x.Note).Where(n => n.Length > 0).Distinct());
                    var fingerprint = string.Join('|', minutes, project.Name, SystemName, note);
                    var projectPage = projectRows.TryGetValue(project.Id, out var pp) ? pp.Id : null;
                    if (row is not null && state.WorkDays.TryGetValue(key, out var last) && last == $"{projectPage}|{fingerprint}") continue;
                    workPushes.Add(new WorkPush(key, project.Id, row, new JsonObject
                    {
                        ["Entry"] = NotionProps.Title($"{date} · {project.Name} · {SystemName}"),
                        ["Date"] = NotionProps.Date((DateOnly?)group.Key.Date),
                        ["Minutes"] = NotionProps.Number(minutes),
                        ["Notes"] = NotionProps.Rich(note),
                        ["Item ID"] = NotionProps.Rich(itemId),
                        ["Device"] = NotionProps.Rich(deviceId),
                        ["System"] = NotionProps.Rich(SystemName),
                    }, fingerprint));
                }

            var habits = journal.LiveHabits.ToList();
            for (var d = today.AddDays(-DailyDays + 1); d <= today; d = d.AddDays(1))
            {
                var sleep = journal.SleepOn(d)?.Hours;
                var due = habits.Where(h => Journal.IsDue(h, d)).ToList(); // a habit's days off don't count
                var done = due.Count(h => journal.IsDone(h, d));
                double water = journal.Glasses(d), minutes = journal.ReadingMinutes(d), pages = journal.ReadingPages(d);
                if (water + minutes + pages + done == 0 && sleep is null) continue;

                var date = d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var score = journal.DayScore(d);
                var fingerprint = string.Join('|', SystemName, water, minutes, pages, sleep, done, due.Count, score);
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
                    ["Habits total"] = NotionProps.Number(due.Count),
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

        void VisitLesson(CourseLesson item)
        {
            if (state.LessonsId is null) return;
            var key = item.Id.ToString();
            if (lessonSeen.TryGetValue(item.Id, out var c) && ReferenceEquals(c.Item, item))
            {
                state.Lessons[key] = new SyncedItem { LastEdited = c.Edited, LocalUpdated = item.UpdatedAt };
                pulled++;
                return;
            }
            var inSync = lessonRows.ContainsKey(item.Id) && !lessonSeen.ContainsKey(item.Id)
                && state.Lessons.TryGetValue(key, out var s) && s.LocalUpdated == item.UpdatedAt;
            if (!inSync)
                lessonPushes.Add(new LessonPush(item.Id, item.CourseId, lessonRows.TryGetValue(item.Id, out var row) ? row.Id : null,
                    LessonProps(item), item.UpdatedAt));
        }

        void VisitCourse(Course item)
        {
            var key = item.Id.ToString();
            if (courseSeen.TryGetValue(item.Id, out var c) && ReferenceEquals(c.Item, item))
            {
                state.Courses[key] = new SyncedItem { LastEdited = c.Edited, LocalUpdated = item.UpdatedAt };
                pulled++;
                return;
            }
            var inSync = courseRows.ContainsKey(item.Id) && !courseSeen.ContainsKey(item.Id)
                && state.Courses.TryGetValue(key, out var s) && s.LocalUpdated == item.UpdatedAt;
            if (!inSync)
                coursePushes.Add(new CoursePush(item.Id, courseRows.TryGetValue(item.Id, out var row) ? row.Id : null, CourseProps(item), item.UpdatedAt));
        }

        void VisitProject(Project item)
        {
            var key = item.Id.ToString();
            if (projectSeen.TryGetValue(item.Id, out var c) && ReferenceEquals(c.Item, item))
            {
                state.Projects[key] = new SyncedItem { LastEdited = c.Edited, LocalUpdated = item.UpdatedAt };
                pulled++;
                return;
            }
            var inSync = projectRows.TryGetValue(item.Id, out var row) && !projectSeen.ContainsKey(item.Id)
                && state.Projects.TryGetValue(key, out var s) && s.LocalUpdated == item.UpdatedAt;
            if (!inSync)
                projectPushes.Add(new ProjectPush(item.Id, row?.Id, ProjectProps(item), item.UpdatedAt));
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
        foreach (var p in coursePushes)
        {
            var written = p.PageId is null
                ? await api.CreateAsync(state.CoursesId!, p.Props, ct)
                : await api.UpdateAsync(p.PageId, p.Props, ct);
            state.Courses[p.Id.ToString()] = new SyncedItem { LastEdited = written.LastEdited, LocalUpdated = p.LocalUpdated };
            if (p.PageId is null) courseRows[p.Id] = written;
            pushed++;
        }
        foreach (var p in lessonPushes)
        {
            // A lesson goes to Notion once its course has a row there.
            if (!courseRows.TryGetValue(p.CourseId, out var coursePage)) continue;
            p.Props["Course"] = NotionProps.Relation([coursePage.Id]);
            var written = p.PageId is null
                ? await api.CreateAsync(state.LessonsId!, p.Props, ct)
                : await api.UpdateAsync(p.PageId, p.Props, ct);
            state.Lessons[p.Id.ToString()] = new SyncedItem { LastEdited = written.LastEdited, LocalUpdated = p.LocalUpdated };
            pushed++;
        }
        // Rows for courses made here just now can only point at their course on the next sync.
        foreach (var p in studyPushes)
        {
            if (p.PageId is null) await api.CreateAsync(state.LogId!, p.Props, ct);
            else await api.UpdateAsync(p.PageId, p.Props, ct);
            state.StudyDays[p.Key] = p.Fingerprint;
            pushed++;
        }
        foreach (var p in projectPushes)
        {
            var written = p.PageId is null
                ? await api.CreateAsync(state.ProjectsId!, p.Props, ct)
                : await api.UpdateAsync(p.PageId, p.Props, ct);
            state.Projects[p.Id.ToString()] = new SyncedItem { LastEdited = written.LastEdited, LocalUpdated = p.LocalUpdated };
            projectRows[p.Id] = written;
            pushed++;
        }
        foreach (var p in workPushes)
        {
            var projectPage = projectRows.TryGetValue(p.ProjectId, out var row) ? row.Id : null;
            p.Props["Project"] = NotionProps.Relation(projectPage is null ? [] : [projectPage]);
            if (p.PageId is null) await api.CreateAsync(state.TimeLogId!, p.Props, ct);
            else await api.UpdateAsync(p.PageId, p.Props, ct);
            state.WorkDays[p.Key] = $"{projectPage}|{p.Fingerprint}";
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

    // ---- learning ----

    private static readonly string[] DayNames = ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"];

    /// <summary>A Notion id without dashes, in lower case, to compare ids written either way.</summary>
    private static string Bare(string id) => id.Replace("-", "", StringComparison.Ordinal).ToLowerInvariant();

    /// <summary>The Item ID of this device's minutes row for a course or project and day: the same every sync.</summary>
    private Guid DayRowId(Guid ownerId, DateOnly day)
    {
        var bytes = System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes($"{deviceId}|{ownerId}|{day:yyyy-MM-dd}"));
        return new Guid(bytes);
    }

    private JsonObject CourseProps(Course x) => new()
    {
        ["Title"] = NotionProps.Title(x.Deleted || x.Title.Length == 0 ? "(deleted)" : x.Title),
        ["Short name"] = NotionProps.Rich(x.ShortName),
        ["Monogram"] = NotionProps.Rich(x.Monogram),
        ["Color"] = NotionProps.Rich(x.Color),
        ["Lessons done"] = NotionProps.Number(x.LessonsDone),
        ["Lessons total"] = NotionProps.Number(x.LessonsTotal),
        ["Next lesson"] = NotionProps.Rich(x.NextLesson),
        ["Days"] = NotionProps.MultiSelect(Journal.MondayFirst.Where(x.Days.Contains).Select(d => DayNames[(int)d])),
        ["Time"] = NotionProps.Rich(x.Time.ToString("HH:mm", CultureInfo.InvariantCulture)),
        ["Goal minutes"] = NotionProps.Number(x.Minutes),
        ["Show in calendar"] = NotionProps.Check(x.ShowInCalendar),
        ["Remind before"] = NotionProps.Check(x.RemindBefore),
        ["Target date"] = NotionProps.Date(x.TargetDate),
        ["Status"] = NotionProps.Select(x.Status),
        ["Modules"] = NotionProps.Rich(CourseModule.Format(x.Modules)),
        ["Deleted"] = NotionProps.Check(x.Deleted),
        ["Item ID"] = NotionProps.Rich(x.Id.ToString()),
        ["Device"] = NotionProps.Rich(x.DeviceId),
        ["System"] = NotionProps.Rich(NameOf(x.DeviceId)),
    };

    // ---- projects ----

    private JsonObject ProjectProps(Project x) => new()
    {
        ["Name"] = NotionProps.Title(x.Deleted || x.Name.Length == 0 ? "(deleted)" : x.Name),
        ["Kind"] = NotionProps.Select(x.Kind.ToString()),
        ["Status"] = NotionProps.Select(x.Status),
        ["Color"] = NotionProps.Rich(x.Color),
        ["Weekly hours"] = NotionProps.Number(x.WeeklyHours),
        ["Deadline"] = NotionProps.Date(x.Deadline),
        ["Description"] = NotionProps.Rich(x.Description),
        ["Days"] = NotionProps.MultiSelect(Journal.MondayFirst.Where(x.Days.Contains).Select(d => DayNames[(int)d])),
        ["Time"] = NotionProps.Rich(x.Time?.ToString("HH:mm", CultureInfo.InvariantCulture) ?? ""),
        ["Block minutes"] = NotionProps.Number(x.Minutes),
        ["Deleted"] = NotionProps.Check(x.Deleted),
        ["Item ID"] = NotionProps.Rich(x.Id.ToString()),
        ["Device"] = NotionProps.Rich(x.DeviceId),
        ["System"] = NotionProps.Rich(NameOf(x.DeviceId)),
    };

    private static Project ReadProject(NotionPage page, Guid id)
    {
        var p = page.Properties;
        var deleted = NotionProps.GetBool(p, "Deleted");
        var color = NotionProps.GetText(p, "Color");
        var status = NotionProps.GetSelect(p, "Status");
        return new Project
        {
            Id = id,
            Name = deleted ? "" : Clip(NotionProps.GetText(p, "Name").ReplaceLineEndings(" "), Journal.MaxName),
            Kind = NotionProps.GetSelect(p, "Kind") == nameof(ProjectKind.Personal) ? ProjectKind.Personal : ProjectKind.Work,
            Status = Journal.Statuses.Contains(status) ? status : "Active",
            Color = Journal.IsColor(color) ? color.ToUpperInvariant() : Project.Palette[0],
            WeeklyHours = Math.Round(Math.Clamp(NotionProps.GetNumber(p, "Weekly hours") ?? 0, 0, Journal.MaxWeeklyHours) * 2) / 2,
            Deadline = NotionProps.GetDay(p, "Deadline"),
            Description = deleted ? "" : Clip(NotionProps.GetText(p, "Description").ReplaceLineEndings(" "), Journal.MaxText),
            Days = [.. Journal.MondayFirst.Where(d => NotionProps.GetMultiSelect(p, "Days").Contains(DayNames[(int)d], StringComparer.OrdinalIgnoreCase))],
            Time = TimeOnly.TryParseExact(NotionProps.GetText(p, "Time"), ["H:mm", "HH:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : null,
            Minutes = (int)Math.Clamp(NotionProps.GetNumber(p, "Block minutes") ?? 60, 15, 600),
            Added = DateOnly.FromDateTime(page.Created.ToLocalTime()),
            Deleted = deleted,
            UpdatedAt = page.LastEdited,
            DeviceId = NotionProps.GetText(p, "Device") is { Length: > 0 } device ? device : "notion",
        };
    }

    /// <summary>Time logged on the phone; null for a row without its project, day or minutes.</summary>
    private static WorkEntry? ReadPhoneWork(NotionPage page, Dictionary<string, Guid> projectOfPage)
    {
        var p = page.Properties;
        var minutes = Math.Clamp((int)Math.Round(NotionProps.GetNumber(p, "Minutes") ?? 0), 0, Journal.MaxWorkMinutes);
        if (minutes == 0 || NotionProps.GetDay(p, "Date") is not { } day || !Guid.TryParse(page.Id, out var id)) return null;
        foreach (var project in NotionProps.GetRelation(p, "Project"))
            if (projectOfPage.TryGetValue(Bare(project), out var projectId))
                return new WorkEntry
                {
                    Id = id,
                    ProjectId = projectId,
                    Date = day,
                    Minutes = minutes,
                    Note = Clip(NotionProps.GetText(p, "Notes").ReplaceLineEndings(" "), Journal.MaxText),
                    UpdatedAt = page.LastEdited,
                    DeviceId = PhoneId,
                };
        return null;
    }

    private static readonly string[] StatusNames = ["To do", "Done", "Skipped"];

    private static JsonObject LessonProps(CourseLesson x) => new()
    {
        ["Lesson"] = NotionProps.Title(x.Deleted || x.Title.Length == 0 ? "(deleted)" : x.Title),
        ["Section"] = NotionProps.Rich(x.Section),
        ["Order"] = NotionProps.Number(x.Order),
        ["Status"] = NotionProps.Select(StatusNames[(int)x.State]),
        ["Done on"] = NotionProps.Date(x.DoneOn),
        ["Deleted"] = NotionProps.Check(x.Deleted),
        ["Item ID"] = NotionProps.Rich(x.Id.ToString()),
        ["Device"] = NotionProps.Rich(x.DeviceId),
    };

    private static CourseLesson ReadLesson(NotionPage page, Guid id, Guid courseId)
    {
        var p = page.Properties;
        var deleted = NotionProps.GetBool(p, "Deleted");
        var state = Array.IndexOf(StatusNames, NotionProps.GetSelect(p, "Status")) switch { 1 => LessonState.Done, 2 => LessonState.Skipped, _ => LessonState.Todo };
        return new CourseLesson
        {
            Id = id,
            CourseId = courseId,
            Title = deleted ? "" : Clip(NotionProps.GetText(p, "Lesson"), Journal.MaxName * 2),
            Section = Clip(NotionProps.GetText(p, "Section"), Journal.MaxName),
            Order = NotionProps.GetNumber(p, "Order") ?? 0,
            State = state,
            DoneOn = state == LessonState.Done ? NotionProps.GetDay(p, "Done on") ?? DateOnly.FromDateTime(page.LastEdited.ToLocalTime()) : null,
            Deleted = deleted,
            UpdatedAt = page.LastEdited,
            DeviceId = NotionProps.GetText(p, "Device") is { Length: > 0 } device ? device : "notion",
        };
    }

    private static Course ReadCourse(NotionPage page, Guid id)
    {
        var p = page.Properties;
        var deleted = NotionProps.GetBool(p, "Deleted");
        var title = deleted ? "" : Clip(NotionProps.GetText(p, "Title"), Journal.MaxName * 2);
        var shortName = Clip(NotionProps.GetText(p, "Short name"), 24);
        if (shortName.Length == 0 && title.Length > 0) shortName = Journal.ShortNameOf(title);
        var total = Math.Clamp((int)(NotionProps.GetNumber(p, "Lessons total") ?? 0), 0, Journal.MaxLessons);
        var color = NotionProps.GetText(p, "Color");
        var monogram = Clip(NotionProps.GetText(p, "Monogram"), 2);
        var status = NotionProps.GetSelect(p, "Status");
        var time = TimeOnly.TryParseExact(NotionProps.GetText(p, "Time"), ["H:mm", "HH:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)
            ? t : new TimeOnly(7, 0);
        return new Course
        {
            Id = id,
            Title = title,
            ShortName = shortName,
            Monogram = monogram.Length > 0 ? monogram : Journal.MonogramOf(shortName),
            Color = Journal.IsColor(color) ? color.ToUpperInvariant() : Course.Palette[0],
            LessonsTotal = total,
            LessonsDone = Math.Clamp((int)(NotionProps.GetNumber(p, "Lessons done") ?? 0), 0, total > 0 ? total : Journal.MaxLessons),
            NextLesson = Clip(NotionProps.GetText(p, "Next lesson"), Journal.MaxName * 2),
            Days = [.. Journal.MondayFirst.Where(d => NotionProps.GetMultiSelect(p, "Days").Contains(DayNames[(int)d], StringComparer.OrdinalIgnoreCase))],
            Time = time,
            Minutes = Math.Clamp((int)(NotionProps.GetNumber(p, "Goal minutes") ?? 30), 5, 600),
            ShowInCalendar = NotionProps.GetBool(p, "Show in calendar"),
            RemindBefore = NotionProps.GetBool(p, "Remind before"),
            TargetDate = NotionProps.GetDay(p, "Target date"),
            Status = Journal.Statuses.Contains(status) ? status : "Active",
            Modules = CourseModule.Parse(NotionProps.GetText(p, "Modules")),
            Added = DateOnly.FromDateTime(page.Created.ToLocalTime()),
            Deleted = deleted,
            UpdatedAt = page.LastEdited,
            DeviceId = NotionProps.GetText(p, "Device") is { Length: > 0 } device ? device : "notion",
        };
    }

    private static StudyEntry ReadStudy(NotionPage page, Dictionary<string, Guid> courseOfPage)
    {
        var p = page.Properties;
        var course = NotionProps.GetRelation(p, "Course").Select(Bare).Select(id => courseOfPage.TryGetValue(id, out var c) ? c : (Guid?)null)
            .FirstOrDefault(c => c is not null);
        var confidence = NotionProps.GetNumber(p, "Confidence");
        var timed = NotionProps.HasTime(p, "Date");
        var start = timed ? NotionProps.GetDateTime(p, "Date")?.ToLocalTime() : null;
        var end = timed ? NotionProps.GetDateTimeEnd(p, "Date")?.ToLocalTime() : null;
        var source = NotionProps.GetSelect(p, "Source");
        return new StudyEntry
        {
            Id = Guid.TryParse(page.Id, out var id) ? id : Guid.NewGuid(),
            CourseId = course,
            Date = NotionProps.GetDay(p, "Date") ?? DateOnly.FromDateTime(page.Created.ToLocalTime()),
            Minutes = Math.Clamp((int)Math.Round(NotionProps.GetNumber(p, "Minutes") ?? 0), 0, Journal.MaxStudyMinutes),
            Module = Clip(NotionProps.GetText(p, "Module"), Journal.MaxName),
            Lessons = Math.Clamp((int)(NotionProps.GetNumber(p, "Lessons completed") ?? 0), 0, 1000),
            Source = source.Length > 0 ? source : "Manual",
            Title = Clip(NotionProps.GetText(p, "Session"), Journal.MaxName * 3),
            Takeaways = Clip(NotionProps.GetText(p, "Key takeaways"), Journal.MaxText),
            NextStep = Clip(NotionProps.GetText(p, "Next step"), Journal.MaxName * 2),
            Confidence = confidence is { } c1 ? Math.Clamp((int)Math.Round(c1), 1, 5) : null,
            Start = start is { } st ? TimeOnly.FromDateTime(st) : null,
            End = end is { } en ? TimeOnly.FromDateTime(en) : null,
            PageId = page.Id,
            FromNotion = true,
            UpdatedAt = page.LastEdited,
            DeviceId = "notion",
        };
    }
}
