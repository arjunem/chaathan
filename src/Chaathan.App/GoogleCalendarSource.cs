using System.Globalization;
using System.IO;
using System.Net;
using Chaathan.Core;
using Google;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Auth.OAuth2.Flows;
using Google.Apis.Auth.OAuth2.Responses;
using Google.Apis.Calendar.v3;
using Google.Apis.Calendar.v3.Data;
using Google.Apis.Services;

namespace Chaathan.App;

/// <summary>
/// Reads your meetings from Google Calendar. It asks only for read-only calendar access, signs
/// in through your browser, and keeps the token encrypted for your Windows account.
/// </summary>
internal sealed class GoogleCalendarSource : ICalendarSource
{
    /// <summary>See and download your calendars. Nothing else: no mail, no changes.</summary>
    private static readonly string[] Scopes = [CalendarService.Scope.CalendarReadonly];

    private const string User = "user";

    // Only what's needed for a reminder: no attendee list, no attachments.
    private const string EventFields =
        "nextPageToken,items(id,summary,start,end,status,location,description,hangoutLink," +
        "conferenceData/entryPoints(entryPointType,uri),attendees(self,responseStatus),transparency)";

    /// <summary>The OAuth client you create in Google Cloud (see the README). Kept out of git.</summary>
    public static string ClientFile { get; } = Path.Combine(SettingsStore.DefaultFolder, "google-client.json");

    public static string TokenFolder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Chaathan", "Google");

    private readonly DpapiDataStore _store = new(TokenFolder);
    private UserCredential? _credential;
    private CalendarService? _service;

    public string Name => "Google Calendar";

    public bool IsSignedIn => _service is not null;

    public static bool HasClientFile => File.Exists(ClientFile);

    /// <summary>Picks up an earlier sign-in without showing anything. False when there is none.</summary>
    public async Task<bool> TryResumeAsync(CancellationToken ct = default)
    {
        if (!HasClientFile) return false;
        var flow = CreateFlow();
        var token = await flow.LoadTokenAsync(User, ct);
        if (token is null) return false;
        Use(new UserCredential(flow, User, token));
        return true;
    }

    /// <summary>Opens the browser to sign in and returns the account's address.
    /// Only ever called from a click.</summary>
    public async Task<string?> SignInAsync(CancellationToken ct)
    {
        if (!HasClientFile)
            throw new FileNotFoundException("Google client file not found.", ClientFile);
        var flow = CreateFlow();
        var app = new AuthorizationCodeInstalledApp(flow, new LocalServerCodeReceiver());
        Use(await app.AuthorizeAsync(User, ct));
        return await AccountAsync(ct);
    }

    /// <summary>Tells Google to forget the sign-in, and deletes the token here.</summary>
    public async Task SignOutAsync()
    {
        try
        {
            if (_credential is not null)
                await _credential.RevokeTokenAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            App.Log("Google revoke failed (the token is deleted here anyway): " + ex.Message);
        }
        finally
        {
            await _store.ClearAsync();
            _service?.Dispose();
            _service = null;
            _credential = null;
        }
    }

    /// <summary>Your primary calendar's id, which is your Google address.</summary>
    public async Task<string?> AccountAsync(CancellationToken ct = default)
    {
        var service = _service ?? throw new CalendarSignInNeededException("Not signed in.");
        var calendar = await Call(() => service.Calendars.Get("primary").ExecuteAsync(ct));
        return calendar.Id;
    }

    public Task<IReadOnlyList<Meeting>> GetAsync(DateTime from, DateTime to, CancellationToken ct = default) =>
        GetAsync(["primary"], from, to, ct);

    public async Task<IReadOnlyList<Meeting>> GetAsync(IEnumerable<string> calendarIds, DateTime from, DateTime to,
        CancellationToken ct = default)
    {
        var service = _service ?? throw new CalendarSignInNeededException("Not signed in.");
        var meetings = new List<Meeting>();
        foreach (var calendarId in calendarIds.Distinct())
        {
            string? page = null;
            do
            {
                var request = service.Events.List(calendarId);
                request.TimeMinDateTimeOffset = from;
                request.TimeMaxDateTimeOffset = to;
                request.SingleEvents = true; // one entry per occurrence of a repeating meeting
                request.OrderBy = EventsResource.ListRequest.OrderByEnum.StartTime;
                request.ShowDeleted = false;
                request.MaxResults = 100;
                request.Fields = EventFields;
                request.PageToken = page;
                var events = await Call(() => request.ExecuteAsync(ct));
                meetings.AddRange(events.Items?.Select(e => ToMeeting(calendarId, e)).OfType<Meeting>() ?? []);
                page = events.NextPageToken;
            } while (page is not null);
        }
        // The same meeting can be on two of your calendars.
        return meetings
            .GroupBy(m => (m.Subject, m.Start, m.End))
            .Select(g => g.First())
            .OrderBy(m => m.Start)
            .ToList();
    }

    internal static Meeting? ToMeeting(string calendarId, Event e)
    {
        if (e.Start is null || e.End is null) return null;
        var allDay = e.Start.DateTimeDateTimeOffset is null;
        DateTime start, end;
        if (allDay)
        {
            if (!TryDate(e.Start.Date, out start) || !TryDate(e.End.Date, out end)) return null;
        }
        else
        {
            start = e.Start.DateTimeDateTimeOffset!.Value.LocalDateTime;
            end = e.End.DateTimeDateTimeOffset?.LocalDateTime ?? start;
        }

        var video = e.ConferenceData?.EntryPoints?.FirstOrDefault(p => p.EntryPointType == "video")?.Uri;
        var join = new[] { e.HangoutLink, video, MeetingLinks.Find(e.Location), MeetingLinks.Find(e.Description) }
            .FirstOrDefault(MeetingLinks.IsSafe);
        var me = e.Attendees?.FirstOrDefault(a => a.Self == true);

        return new Meeting(
            Id: $"{calendarId}/{e.Id}",
            Subject: string.IsNullOrWhiteSpace(e.Summary) ? "(No title)" : e.Summary.Trim(),
            Start: start,
            End: end,
            IsAllDay: allDay,
            Location: string.IsNullOrWhiteSpace(e.Location) ? null : e.Location.Trim(),
            JoinUrl: join,
            IsCancelled: e.Status == "cancelled",
            Declined: me?.ResponseStatus == "declined",
            IsFree: e.Transparency == "transparent");
    }

    private static bool TryDate(string? text, out DateTime date) =>
        DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    /// <summary>Turns "signed out" answers from Google into one exception the app understands.</summary>
    private static async Task<T> Call<T>(Func<Task<T>> request)
    {
        try
        {
            return await request();
        }
        catch (TokenResponseException ex)
        {
            throw new CalendarSignInNeededException("Google sign-in expired or was revoked.", ex);
        }
        catch (GoogleApiException ex) when (ex.HttpStatusCode == HttpStatusCode.Unauthorized)
        {
            throw new CalendarSignInNeededException("Google sign-in is no longer valid.", ex);
        }
    }

    private void Use(UserCredential credential)
    {
        _service?.Dispose();
        _credential = credential;
        _service = new CalendarService(new BaseClientService.Initializer
        {
            HttpClientInitializer = credential,
            ApplicationName = "Chaathan",
        });
    }

    private PkceGoogleAuthorizationCodeFlow CreateFlow()
    {
        using var stream = File.OpenRead(ClientFile);
        return new PkceGoogleAuthorizationCodeFlow(new GoogleAuthorizationCodeFlow.Initializer
        {
            ClientSecrets = GoogleClientSecrets.FromStream(stream).Secrets,
            Scopes = Scopes,
            DataStore = _store,
        });
    }
}
