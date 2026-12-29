using System.Text.Json.Nodes;
using Chaathan.Core;
using Xunit;

namespace Chaathan.Tests;

/// <summary>Projects (both ways) and the time log (sent, and the phone's read) with Notion.</summary>
public sealed class ProjectSyncTests
{
    private const string Projects = "ds-projects", TimeLog = "ds-time";
    private static readonly DateTime Noon = new(2026, 12, 20, 12, 0, 0, DateTimeKind.Local);
    private static readonly DateOnly Today = DateOnly.FromDateTime(Noon);
    private static readonly NotionSync.Marshal Direct = work => { work(); return Task.CompletedTask; };

    private static FakeNotion WithProjects()
    {
        var notion = new FakeNotion();
        notion.Titles[NotionSync.ProjectsTitle] = Projects;
        notion.Titles[NotionSync.TimeLogTitle] = TimeLog;
        return notion;
    }

    private sealed class Device(FakeNotion notion, string id)
    {
        public Journal Journal { get; } = new();
        public NotionSyncState State { get; } = new();

        public Task<SyncReport> SyncAsync() =>
            new NotionSync(notion, State, id, "PC-" + id).SyncAsync(Journal, Direct, () => { }, Today);

        public Change Now(int minutes = 0) => new(id, Noon.AddMinutes(minutes));
    }

    private static async Task<JsonObject> Single(FakeNotion notion, string ds) =>
        Assert.Single(await notion.QueryAsync(ds, null, default)).Properties;

    [Fact]
    public async Task Without_the_databases_the_rest_still_syncs()
    {
        var pc = new Device(new FakeNotion(), "pc1");
        var p = pc.Journal.AddProject(pc.Now(), "Chaathan")!;
        pc.Journal.LogWork(pc.Now(), p.Id, 30);
        pc.Journal.AddNote(pc.Now(), "Hello");

        Assert.Equal(new SyncReport(0, 1, 0), await pc.SyncAsync());
    }

    [Fact]
    public async Task A_project_reaches_another_pc_whole_and_then_nothing_more_is_sent()
    {
        var notion = WithProjects();
        var (a, b) = (new Device(notion, "pc1"), new Device(notion, "pc2"));
        var p = a.Journal.AddProject(a.Now(), "Garden", ProjectKind.Personal)!;
        a.Journal.EditProject(a.Now(1), p.Id, new ProjectDetails("Garden", ProjectKind.Personal, "#B48CFF", "Beds and paths", "Paused", 4.5, new DateOnly(2027, 3, 1)));
        a.Journal.ScheduleProject(a.Now(2), p.Id, [DayOfWeek.Saturday, DayOfWeek.Sunday], new TimeOnly(14, 30), false, 90);

        Assert.Equal(new SyncReport(0, 1, 0), await a.SyncAsync());
        Assert.Equal(new SyncReport(1, 0, 0), await b.SyncAsync());

        var got = Assert.Single(b.Journal.LiveProjects);
        Assert.Equal((p.Id, "Garden", ProjectKind.Personal, "#B48CFF", "Beds and paths", "Paused"),
            (got.Id, got.Name, got.Kind, got.Color, got.Description, got.Status));
        Assert.Equal((4.5, new DateOnly(2027, 3, 1), new TimeOnly(14, 30), 90), (got.WeeklyHours, got.Deadline!.Value, got.Time!.Value, got.Minutes));
        Assert.Equal([DayOfWeek.Saturday, DayOfWeek.Sunday], got.Days);
        Assert.Equal(new SyncReport(0, 0, 0), await a.SyncAsync());
        Assert.Equal(new SyncReport(0, 0, 0), await b.SyncAsync());
    }

    [Fact]
    public async Task An_edit_in_Notion_comes_back_and_a_later_one_here_goes_out()
    {
        var notion = WithProjects();
        var pc = new Device(notion, "pc1");
        var p = pc.Journal.AddProject(pc.Now(), "Garden")!;
        p.Added = new DateOnly(2026, 1, 2);
        (p.WorkStart, p.WorkEnd) = (new TimeOnly(11, 0), new TimeOnly(23, 0));
        await pc.SyncAsync();

        notion.Edit(Projects, _ => true, x => { x["Status"] = NotionProps.Select("Done"); x["Time"] = NotionProps.Rich("soon"); });
        await pc.SyncAsync();
        var got = Assert.Single(pc.Journal.LiveProjects);
        Assert.Equal(("Done", null, new DateOnly(2026, 1, 2)), (got.Status, got.Time, got.Added));
        Assert.Equal((new TimeOnly(11, 0), new TimeOnly(23, 0)), (got.WorkStart, got.WorkEnd)); // kept: Notion doesn't have them

        pc.Journal.EditProject(new Change("pc1", new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Local)), p.Id,
            new ProjectDetails("Allotment", got.Kind, got.Color, "", "Active", 0, null));
        await pc.SyncAsync();
        Assert.Equal("Allotment", NotionProps.GetText(await Single(notion, Projects), "Name"));
        Assert.Equal(new SyncReport(0, 0, 0), await pc.SyncAsync());
    }

    [Fact]
    public async Task A_row_typed_in_Notion_becomes_one_project()
    {
        var notion = WithProjects();
        notion.AddByHand(Projects, new JsonObject { ["Name"] = NotionProps.Title("Typed here") });
        var pc = new Device(notion, "pc1");

        await pc.SyncAsync();
        await pc.SyncAsync();

        var got = Assert.Single(pc.Journal.LiveProjects);
        Assert.Equal(("Typed here", "Active", 60), (got.Name, got.Status, got.Minutes));
        Assert.Equal(got.Id.ToString(), NotionProps.GetText(await Single(notion, Projects), "Item ID"));
    }

    [Fact]
    public async Task Deleted_in_Notion_stops_the_timer_and_frees_the_notes()
    {
        var notion = WithProjects();
        var pc = new Device(notion, "pc1");
        var p = pc.Journal.AddProject(pc.Now(), "Garden")!;
        pc.Journal.AddNote(pc.Now(), "Buy seeds", p.Id);
        pc.Journal.LogWork(pc.Now(), p.Id, 30);
        await pc.SyncAsync();
        pc.Journal.StartTimer(pc.Now(), p.Id);

        notion.Edit(Projects, _ => true, x => x["Deleted"] = NotionProps.Check(true));
        await pc.SyncAsync();

        Assert.Empty(pc.Journal.LiveProjects);
        Assert.False(pc.Journal.Timer.Running);
        Assert.Null(Assert.Single(pc.Journal.LiveNotes).ProjectId);
        // the time already logged keeps its name
        Assert.Equal("2026-12-20 · Garden · PC-pc1", NotionProps.GetText(await Single(notion, TimeLog), "Entry"));
    }

    [Fact]
    public async Task Deleted_here_marks_the_row()
    {
        var notion = WithProjects();
        var pc = new Device(notion, "pc1");
        var p = pc.Journal.AddProject(pc.Now(), "Garden")!;
        await pc.SyncAsync();
        pc.Journal.DeleteProject(new Change("pc1", new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Local)), p.Id);
        await pc.SyncAsync();

        Assert.True(NotionProps.GetBool(await Single(notion, Projects), "Deleted"));
        Assert.Equal(new SyncReport(0, 0, 0), await pc.SyncAsync());
    }

    [Fact]
    public async Task Time_is_one_row_per_project_day_and_pc_linked_to_its_project()
    {
        var notion = WithProjects();
        var (a, b) = (new Device(notion, "pc1"), new Device(notion, "pc2"));
        var p = a.Journal.AddProject(a.Now(), "Garden")!;
        a.Journal.LogWork(a.Now(), p.Id, 30, "Dug");
        a.Journal.LogWork(a.Now(1), p.Id, 15, "Raked");
        a.Journal.LogWork(a.Now(2), p.Id, 60, date: Today.AddDays(-Journal.MaxLogDaysBack));
        await a.SyncAsync();
        await b.SyncAsync();
        b.Journal.LogWork(b.Now(), p.Id, 20);
        await b.SyncAsync();

        Assert.Equal(3, notion.Count(TimeLog));
        var page = Assert.Single(await notion.QueryAsync(Projects, null, default)).Id;
        var rows = await notion.QueryAsync(TimeLog, null, default);
        Assert.All(rows, r => Assert.Equal([page], NotionProps.GetRelation(r.Properties, "Project")));
        var today = rows.Single(r => NotionProps.GetText(r.Properties, "Entry") == "2026-12-20 · Garden · PC-pc1").Properties;
        Assert.Equal((45, "Dug; Raked"), (NotionProps.GetNumber(today, "Minutes"), NotionProps.GetText(today, "Notes")));
        Assert.Equal(new SyncReport(0, 0, 0), await a.SyncAsync());

        a.Journal.LogWork(a.Now(3), p.Id, -45);
        await a.SyncAsync();
        Assert.Equal(3, notion.Count(TimeLog)); // updated in place
        rows = await notion.QueryAsync(TimeLog, null, default);
        Assert.Equal(0, NotionProps.GetNumber(rows.Single(r => NotionProps.GetText(r.Properties, "Entry") == "2026-12-20 · Garden · PC-pc1").Properties, "Minutes"));
    }

    private static async Task<string> PhoneLogsAsync(FakeNotion notion, int minutes, string note = "On the train")
    {
        var project = Assert.Single(await notion.QueryAsync(Projects, null, default)).Id;
        return (await notion.CreateAsync(TimeLog, new JsonObject
        {
            ["Entry"] = NotionProps.Title("2026-12-20 · Garden · Phone"),
            ["Date"] = NotionProps.Date((DateOnly?)Today),
            ["Minutes"] = NotionProps.Number(minutes),
            ["Notes"] = NotionProps.Rich(note),
            ["Project"] = NotionProps.Relation([project]),
            ["Item ID"] = NotionProps.Rich(Guid.NewGuid().ToString()),
            ["Device"] = NotionProps.Rich(NotionSync.PhoneId),
        }, default)).Id;
    }

    [Fact]
    public async Task Time_logged_on_the_phone_counts_once_on_every_pc()
    {
        var notion = WithProjects();
        var (a, b) = (new Device(notion, "pc1"), new Device(notion, "pc2"));
        var p = a.Journal.AddProject(a.Now(), "Garden")!;
        a.Journal.LogWork(a.Now(), p.Id, 30);
        await a.SyncAsync();
        await PhoneLogsAsync(notion, 45);

        Assert.Equal(new SyncReport(1, 0, 0), await a.SyncAsync());
        Assert.Equal(75, a.Journal.WorkMinutes(Today, p.Id));
        Assert.Equal("On the train", a.Journal.Work.Single(w => w.DeviceId == NotionSync.PhoneId).Note);
        Assert.Equal(new SyncReport(0, 0, 0), await a.SyncAsync());
        Assert.Equal(75, a.Journal.WorkMinutes(Today, p.Id));

        await b.SyncAsync(); // the phone's time, but not the other PC's
        Assert.Equal(45, b.Journal.WorkMinutes(Today, p.Id));
        Assert.Equal(2, notion.Count(TimeLog)); // nobody sends the phone's time again
    }

    [Fact]
    public async Task Phone_time_changed_or_undone_in_Notion_follows_here()
    {
        var notion = WithProjects();
        var pc = new Device(notion, "pc1");
        var p = pc.Journal.AddProject(pc.Now(), "Garden")!;
        pc.Journal.LogWork(pc.Now(), p.Id, 30);
        await pc.SyncAsync();
        await PhoneLogsAsync(notion, 45);
        await pc.SyncAsync();
        static bool ByPhone(JsonObject x) => NotionProps.GetText(x, "Device") == NotionSync.PhoneId;

        notion.Edit(TimeLog, ByPhone, x => x["Minutes"] = NotionProps.Number(20));
        Assert.Equal(new SyncReport(1, 0, 0), await pc.SyncAsync());
        Assert.Equal(50, pc.Journal.WorkMinutes(Today, p.Id));

        notion.Remove(TimeLog, ByPhone);
        Assert.Equal(new SyncReport(1, 0, 0), await pc.SyncAsync());
        Assert.Equal(30, pc.Journal.WorkMinutes(Today, p.Id)); // its own time stays
    }

    [Fact]
    public async Task Taking_time_back_here_never_touches_the_phones()
    {
        var notion = WithProjects();
        var pc = new Device(notion, "pc1");
        var p = pc.Journal.AddProject(pc.Now(), "Garden")!;
        await pc.SyncAsync();
        await PhoneLogsAsync(notion, 45);
        await pc.SyncAsync();

        Assert.Equal(45, pc.Journal.LogWork(pc.Now(), p.Id, -30));
    }
}
