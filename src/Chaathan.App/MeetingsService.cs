using System.Net.Http;
using System.Windows;
using System.Windows.Threading;
using Chaathan.Core;
using Google;
using Google.Apis.Auth.OAuth2.Responses;
using Microsoft.Win32;

namespace Chaathan.App;

internal enum MeetingsStatus
{
    /// <summary>No google-client.json yet.</summary>
    SetupNeeded,
    SignedOut,
    SigningIn,
    Loading,
    Ready,
    /// <summary>The last read failed; <see cref="MeetingsService.Meetings"/> still holds the one before.</summary>
    Problem,
}

/// <summary>
/// Keeps today's and tomorrow's meetings, reading them again every few minutes and after the PC
/// wakes. Sign-in only ever happens from a click; in the background it never opens a browser.
/// </summary>
internal sealed class MeetingsService
{
    private static readonly TimeSpan Every = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan SlowestRetry = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan SignInTimeout = TimeSpan.FromMinutes(3);

    private readonly GoogleCalendarSource _source = new();
    private readonly MeetingSettings _settings;
    private readonly Action _save;
    private readonly DispatcherTimer _poll = new() { Interval = Every };
    private CancellationTokenSource? _signIn;
    private bool _reading;
    private int _failures;

    public MeetingsService(MeetingSettings settings, Action save)
    {
        _settings = settings;
        _save = save;
        _poll.Tick += async (_, _) => await RefreshAsync();
    }

    public MeetingsStatus Status { get; private set; } = MeetingsStatus.SignedOut;
    public string? Problem { get; private set; }
    public IReadOnlyList<Meeting> Meetings { get; private set; } = [];
    public DateTime? UpdatedAt { get; private set; }
    public string? Account => _settings.SignedInAs;
    public bool IsSignedIn => _source.IsSignedIn;

    /// <summary>After anything above changes. Always on the UI thread.</summary>
    public event Action? Changed;

    /// <summary>The sign-in stopped working in the background (expired or revoked).</summary>
    public event Action? SignInExpired;

    public async Task StartAsync()
    {
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        await ResumeAsync();
    }

    public void Stop()
    {
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        _poll.Stop();
        _signIn?.Cancel();
    }

    /// <summary>The next meeting you're going to that hasn't ended.</summary>
    public Meeting? Next(DateTime now) =>
        Meetings.Where(m => m.NeedsReminder && m.End > now).OrderBy(m => m.Start).FirstOrDefault();

    public async Task SignInAsync()
    {
        if (Status == MeetingsStatus.SigningIn) return;
        _signIn = new CancellationTokenSource(SignInTimeout);
        Problem = null;
        Set(MeetingsStatus.SigningIn);
        try
        {
            _settings.SignedInAs = await _source.SignInAsync(_signIn.Token);
            _save();
            App.Log("Signed in to Google Calendar.");
            await RefreshAsync();
        }
        catch (OperationCanceledException)
        {
            Problem = "Sign-in didn't finish. Try again when you're ready.";
            Set(MeetingsStatus.SignedOut);
        }
        catch (Exception ex)
        {
            App.Log("Google sign-in failed: " + ex.Message);
            Problem = Describe(ex);
            Set(GoogleCalendarSource.HasClientFile ? MeetingsStatus.SignedOut : MeetingsStatus.SetupNeeded);
        }
        finally
        {
            _signIn?.Dispose();
            _signIn = null;
        }
    }

    /// <summary>Stops waiting for the browser.</summary>
    public void CancelSignIn() => _signIn?.Cancel();

    public async Task SignOutAsync()
    {
        _poll.Stop();
        await _source.SignOutAsync();
        _settings.SignedInAs = null;
        _save();
        Meetings = [];
        UpdatedAt = null;
        Problem = null;
        App.Log("Signed out of Google Calendar.");
        Set(GoogleCalendarSource.HasClientFile ? MeetingsStatus.SignedOut : MeetingsStatus.SetupNeeded);
    }

    /// <summary>Reads the meetings now. Before sign-in it checks again for the setup file and an
    /// earlier sign-in, so "Refresh" also works after you finish the setup.</summary>
    public async Task RefreshAsync()
    {
        if (Status == MeetingsStatus.SigningIn) return;
        if (!_source.IsSignedIn)
        {
            await ResumeAsync();
            return;
        }
        if (_reading) return;
        _reading = true;
        if (UpdatedAt is null) Set(MeetingsStatus.Loading);
        try
        {
            var now = DateTime.Now;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            Meetings = await _source.GetAsync(_settings.CalendarIds, now.AddHours(-1), now.Date.AddDays(2), timeout.Token);
            UpdatedAt = now;
            Problem = null;
            _failures = 0;
            _poll.Interval = Every;
            _poll.Start();
            App.Log($"Meetings: read {Meetings.Count}.");
            Set(MeetingsStatus.Ready);
        }
        catch (CalendarSignInNeededException ex)
        {
            App.Log("Google Calendar: " + ex.Message);
            _poll.Stop();
            await _source.SignOutAsync(); // the token is no good; Google has already let it go
            Meetings = [];
            UpdatedAt = null;
            Problem = "Your Google sign-in has expired or was removed. Sign in again to get meeting reminders.";
            Set(MeetingsStatus.SignedOut);
            SignInExpired?.Invoke();
        }
        catch (Exception ex)
        {
            // Keep the list we have and try again later, more slowly each time.
            _failures++;
            var wait = TimeSpan.FromTicks(Math.Min(SlowestRetry.Ticks, Every.Ticks << Math.Min(_failures - 1, 3)));
            _poll.Interval = wait;
            _poll.Start();
            App.Log($"Meetings read failed ({_failures}): {ex.Message}");
            Problem = Describe(ex);
            Set(MeetingsStatus.Problem);
        }
        finally
        {
            _reading = false;
        }
    }

    /// <summary>The meetings in a range, for the dashboard's week view, or null when they can't
    /// be read (signed out, offline). Doesn't change <see cref="Meetings"/> or the status.</summary>
    public async Task<IReadOnlyList<Meeting>?> FetchRangeAsync(DateTime from, DateTime to)
    {
        if (!_source.IsSignedIn || Status == MeetingsStatus.SigningIn) return null;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            return await _source.GetAsync(_settings.CalendarIds, from, to, timeout.Token);
        }
        catch (Exception ex)
        {
            App.Log("Week meetings read failed: " + ex.Message);
            return null;
        }
    }

    private async Task ResumeAsync()
    {
        if (!GoogleCalendarSource.HasClientFile)
        {
            Set(MeetingsStatus.SetupNeeded);
            return;
        }
        try
        {
            if (await _source.TryResumeAsync())
            {
                await RefreshAsync();
                return;
            }
        }
        catch (Exception ex)
        {
            App.Log("Could not pick up the Google sign-in: " + ex.Message);
            Problem = Describe(ex);
        }
        Set(MeetingsStatus.SignedOut);
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode != PowerModes.Resume) return;
        // Raised on a system thread; give the network a moment to come back.
        Application.Current?.Dispatcher.InvokeAsync(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(15));
            if (_source.IsSignedIn) await RefreshAsync();
        });
    }

    private void Set(MeetingsStatus status)
    {
        Status = status;
        Changed?.Invoke();
    }

    private static string Describe(Exception ex) => ex switch
    {
        TokenResponseException { Error.Error: "access_denied" } => "Access wasn't allowed, so Chaathan can't see your meetings.",
        TokenResponseException t => "Google sign-in failed: " + (t.Error?.ErrorDescription ?? t.Error?.Error ?? t.Message),
        GoogleApiException g => "Google said: " + (g.Error?.Message ?? g.Message),
        HttpRequestException => "Can't reach Google. Check your internet connection.",
        TaskCanceledException => "Google took too long to answer.",
        System.IO.FileNotFoundException => "The Google setup file is missing.",
        _ => ex.Message,
    };
}
