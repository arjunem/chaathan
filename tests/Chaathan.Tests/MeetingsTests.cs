using Chaathan.Core;
using Xunit;

namespace Chaathan.Tests;

public class MeetingAlertsTests
{
    // 2026-12-07 is a Monday.
    private static readonly DateTime TenAm = new(2026, 12, 7, 10, 0, 0);

    private static Meeting At(DateTime start, string id = "standup", int minutes = 30) =>
        new(id, "Standup", start, start.AddMinutes(minutes), JoinUrl: "https://meet.google.com/abc-defg-hij");

    [Fact]
    public void Warns_once_inside_the_lead_time()
    {
        var alerts = new MeetingAlerts();
        var m = At(TenAm);

        Assert.Empty(alerts.Check([m], TenAm.AddMinutes(-6), 5, nudge: true));
        var first = alerts.Check([m], TenAm.AddMinutes(-5), 5, nudge: true);
        Assert.Equal([new MeetingAlert(m, MeetingAlertKind.Soon)], first);
        Assert.Empty(alerts.Check([m], TenAm.AddMinutes(-4), 5, nudge: true));
    }

    [Fact]
    public void Nudges_once_as_it_starts_when_not_handled()
    {
        var alerts = new MeetingAlerts();
        var m = At(TenAm);
        alerts.Check([m], TenAm.AddMinutes(-5), 5, nudge: true);

        var nudge = alerts.Check([m], TenAm, 5, nudge: true);
        Assert.Equal([new MeetingAlert(m, MeetingAlertKind.StartingNow)], nudge);
        Assert.Empty(alerts.Check([m], TenAm.AddMinutes(1), 5, nudge: true));
    }

    [Fact]
    public void No_nudge_after_join_or_ok()
    {
        var alerts = new MeetingAlerts();
        var m = At(TenAm);
        alerts.Check([m], TenAm.AddMinutes(-5), 5, nudge: true);
        alerts.Handled(m);

        Assert.Empty(alerts.Check([m], TenAm, 5, nudge: true));
    }

    [Fact]
    public void Nudge_can_be_turned_off_and_lead_can_be_zero()
    {
        var alerts = new MeetingAlerts();
        var m = At(TenAm);

        Assert.Empty(alerts.Check([m], TenAm.AddMinutes(-3), 0, nudge: false));
        Assert.Empty(alerts.Check([m], TenAm, 0, nudge: false));
    }

    [Fact]
    public void A_moved_meeting_is_told_again()
    {
        var alerts = new MeetingAlerts();
        var m = At(TenAm);
        alerts.Check([m], TenAm.AddMinutes(-5), 5, nudge: false);
        alerts.Handled(m);

        var moved = m with { Start = TenAm.AddHours(1), End = TenAm.AddHours(1.5) };
        var again = alerts.Check([moved], TenAm.AddMinutes(56), 5, nudge: false);
        Assert.Equal([new MeetingAlert(moved, MeetingAlertKind.Soon)], again);
    }

    [Theory]
    [InlineData("allday")]
    [InlineData("cancelled")]
    [InlineData("declined")]
    [InlineData("free")]
    public void Skips_meetings_you_are_not_going_to(string kind)
    {
        var m = At(TenAm);
        m = kind switch
        {
            "allday" => m with { IsAllDay = true },
            "cancelled" => m with { IsCancelled = true },
            "declined" => m with { Declined = true },
            _ => m with { IsFree = true },
        };
        var alerts = new MeetingAlerts();
        Assert.Empty(alerts.Check([m], TenAm.AddMinutes(-2), 5, nudge: true));
        Assert.Empty(alerts.Check([m], TenAm, 5, nudge: true));
    }

    [Fact]
    public void Snooze_comes_back_after_the_time_even_past_the_start_window()
    {
        var alerts = new MeetingAlerts();
        var m = At(TenAm);
        alerts.Check([m], TenAm.AddMinutes(-1), 5, nudge: true);
        alerts.Snooze(m, TenAm.AddMinutes(4));

        Assert.Empty(alerts.Check([m], TenAm, 5, nudge: true)); // the nudge waits for the snooze
        Assert.Empty(alerts.Check([m], TenAm.AddMinutes(3), 5, nudge: true));
        var back = alerts.Check([m], TenAm.AddMinutes(4), 5, nudge: true);
        Assert.Equal([new MeetingAlert(m, MeetingAlertKind.StartingNow)], back);
        Assert.Empty(alerts.Check([m], TenAm.AddMinutes(5), 5, nudge: true));
    }

    [Fact]
    public void Waking_after_a_meeting_ended_or_well_into_it_says_nothing()
    {
        var alerts = new MeetingAlerts();
        var m = At(TenAm);
        Assert.Empty(alerts.Check([m], TenAm.AddMinutes(20), 5, nudge: true));
        Assert.Empty(alerts.Check([m], TenAm.AddMinutes(45), 5, nudge: true));
    }

    [Fact]
    public void Two_meetings_at_once_both_come()
    {
        var alerts = new MeetingAlerts();
        var a = At(TenAm, "a");
        var b = At(TenAm, "b");
        Assert.Equal(2, alerts.Check([a, b], TenAm.AddMinutes(-5), 5, nudge: true).Count);
    }
}

public class MeetingLinksTests
{
    [Theory]
    [InlineData("Join: https://meet.google.com/abc-defg-hij now", "https://meet.google.com/abc-defg-hij", "Meet")]
    [InlineData("<a href=\"https://us02web.zoom.us/j/123456?pwd=x\">Zoom</a>", "https://us02web.zoom.us/j/123456?pwd=x", "Zoom")]
    [InlineData("https://teams.microsoft.com/l/meetup-join/19%3ameeting_x%40thread.v2/0 (Teams)",
        "https://teams.microsoft.com/l/meetup-join/19%3ameeting_x%40thread.v2/0", "Teams")]
    [InlineData("https://acme.webex.com/meet/someone", "https://acme.webex.com/meet/someone", "Webex")]
    public void Finds_call_links(string text, string url, string platform)
    {
        Assert.Equal(url, MeetingLinks.Find(text));
        Assert.Equal(platform, MeetingLinks.PlatformOf(url));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Room 4B, second floor")]
    [InlineData("http://meet.google.com/abc-defg-hij")]
    public void Finds_nothing_without_an_https_call_link(string? text) => Assert.Null(MeetingLinks.Find(text));

    [Theory]
    [InlineData("https://meet.google.com/abc-defg-hij", true)]
    [InlineData("http://meet.google.com/abc-defg-hij", false)]
    [InlineData("file:///C:/Windows/System32/calc.exe", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData(null, false)]
    public void Only_https_is_safe_to_open(string? url, bool safe) => Assert.Equal(safe, MeetingLinks.IsSafe(url));
}

public class AgendaTests
{
    private static readonly DateTime Monday = new(2026, 12, 7);

    private static Meeting M(string subject, double hour, bool declined = false) =>
        new(subject, subject, Monday.AddHours(hour), Monday.AddHours(hour + 0.5), Declined: declined);

    [Fact]
    public void Lists_what_is_still_ahead_today()
    {
        var meetings = new[]
        {
            M("Design review", 13.5), M("Standup", 10), M("Early sync", 8),
            M("Skipped", 11, declined: true), M("Tomorrow", 34),
        };
        var ahead = Agenda.Ahead(meetings, Monday.AddHours(9));
        Assert.Equal("2 meetings today: 10:00 Standup, 13:30 Design review.", Agenda.Build(ahead));
    }

    [Fact]
    public void Says_how_many_more_past_the_limit()
    {
        var ahead = Agenda.Ahead(Enumerable.Range(0, 6).Select(i => M($"M{i}", 9 + i)), Monday.AddHours(8));
        Assert.EndsWith(", and 2 more.", Agenda.Build(ahead));
    }

    [Fact]
    public void An_empty_day_says_so() => Assert.StartsWith("No meetings today", Agenda.Build([]));

    [Fact]
    public void Due_once_a_day_after_the_time()
    {
        var after = new TimeOnly(8, 30);
        Assert.False(Agenda.IsDue(null, Monday.AddHours(8), after));
        Assert.True(Agenda.IsDue(null, Monday.AddHours(8.5), after));
        Assert.True(Agenda.IsDue(DateOnly.FromDateTime(Monday.AddDays(-1)), Monday.AddHours(15), after));
        Assert.False(Agenda.IsDue(DateOnly.FromDateTime(Monday), Monday.AddHours(15), after));
    }

    [Fact]
    public void Quiet_on_an_empty_weekend()
    {
        Assert.False(Agenda.WorthSaying(0, Monday.AddDays(5)));
        Assert.True(Agenda.WorthSaying(1, Monday.AddDays(5)));
        Assert.True(Agenda.WorthSaying(0, Monday));
    }
}

public class MeetingSettingsTests
{
    [Fact]
    public void Old_settings_without_meetings_get_defaults_and_round_trip()
    {
        var folder = Path.Combine(Path.GetTempPath(), "chaathan-test-" + Guid.NewGuid());
        try
        {
            Directory.CreateDirectory(folder);
            var store = new SettingsStore(folder);
            File.WriteAllText(store.FilePath, """{ "Version": 1, "Character": "Chaathan Fluid", "Meetings": null }""");

            var loaded = store.Load();
            Assert.Equal(5, loaded.Meetings.LeadMinutes);
            Assert.Equal(["primary"], loaded.Meetings.CalendarIds);

            loaded.Meetings.LastAgendaDate = new DateOnly(2026, 12, 7);
            loaded.Meetings.LeadMinutes = 10;
            store.Save(loaded);
            var again = store.Load();
            Assert.Equal(new DateOnly(2026, 12, 7), again.Meetings.LastAgendaDate);
            Assert.Equal(10, again.Meetings.LeadMinutes);
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }
}
