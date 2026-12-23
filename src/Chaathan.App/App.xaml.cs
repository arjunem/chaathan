using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Chaathan.Core;
using H.NotifyIcon;

namespace Chaathan.App;

/// <summary>
/// Tray app: no main window. Holds the settings, the reminder engine, the tray icon and
/// the companion window, and shows one appearance at a time from a queue.
/// </summary>
public partial class App : Application
{
    private readonly Queue<Appearance> _queue = new();
    private readonly Random _random = new();
    private Mutex? _singleInstance;
    private SettingsStore _store = null!;
    private AppSettings _settings = null!;
    private ReminderEngine _engine = null!;
    /// <summary>Course sessions are checked from here on; set at start, so old ones don't all fire.</summary>
    private DateTime _sessionsCheckedTo = DateTime.Now;
    private readonly List<(ReminderDefinition Reminder, string Message, DateTime At)> _sessionSnoozes = [];
    private CompanionWindow _companion = null!;
    private TaskbarIcon? _tray;
    private VitalsWindow? _vitals;
    private DispatcherTimer? _tick;
    private bool _draining;
    private BluetoothWindow? _bluetooth;
    private readonly BatteryAlerts _batteryAlerts = new();
    private DispatcherTimer? _batteryTick;
    private bool _checkingBattery;
    private MeetingsService _meetings = null!;
    private readonly MeetingAlerts _meetingAlerts = new();
    private MeetingsWindow? _meetingsWindow;
    private DashboardHost _dashboardHost = null!;
    private Dashboard.DashboardWindow? _dashboard;
    private GlobalHotkey? _hotkey;
    private string? _hotkeyProblem;
    private DashboardListener? _wakeListener;
    private NotionService _notion = null!;
    private MenuItem _notionStatusItem = null!;
    private MenuItem _notionAutoItem = null!;

    // Menu items whose text or ticks change.
    private MenuItem _nextItem = null!;
    private MenuItem _waterItem = null!;
    private MenuItem _intervalItem = null!;
    private MenuItem _pauseItem = null!;
    private MenuItem _sideItem = null!;
    private MenuItem _stopItem = null!;
    private MenuItem _characterItem = null!;
    private MenuItem _sizeItem = null!;
    private MenuItem _soundItem = null!;
    private MenuItem _voiceItem = null!;
    private MenuItem _themeItem = null!;
    private MenuItem _vitalsItem = null!;
    private MenuItem _batteryItem = null!;
    private MenuItem _startupItem = null!;
    private MenuItem _nextMeetingItem = null!;
    private MenuItem _meetingLeadItem = null!;
    private MenuItem _meetingNudgeItem = null!;
    private MenuItem _meetingToastItem = null!;
    private MenuItem _meetingAgendaItem = null!;
    private MenuItem _meetingAccountItem = null!;
    private MenuItem _dashboardItem = null!;
    private MenuItem _wakeItem = null!;
    private MenuItem _callsItem = null!;
    private MenuItem _captureItem = null!;
    /// <summary>The call app you are on ("Teams"...), or null. Checked on each tick.</summary>
    private string? _onCall;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstance = new Mutex(initiallyOwned: true, @"Local\Chaathan.DesktopCompanion", out var isFirst);
        if (!isFirst)
        {
            Shutdown(); // Chaathan is already running in the tray
            return;
        }

        DispatcherUnhandledException += OnUnhandledException;

        _store = new SettingsStore(SettingsStore.DefaultFolder);
        _settings = _store.Load();
        _settings.EnsureWater();
        // Before the first window: once WPF has made a graphics device, the drivers stay loaded.
        if (!_settings.GpuRendering) System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        _settings.StartWithWindows = StartupRegistration.IsEnabled();
        _engine = new ReminderEngine(_settings.Reminders);
        ApplyTheme(Resources, _settings.Theme);

        // A saved character that no longer exists (removed in an update) moves to the default.
        if (CharacterLibrary.Find(_settings.Character) is null)
        {
            Log($"Character '{_settings.Character}' is gone; switching to '{AppSettings.DefaultCharacter}'.");
            _settings.Character = AppSettings.DefaultCharacter;
            Save();
        }

        if (_settings.EnsureDeviceId()) Save();

        _companion = new CompanionWindow
        {
            SoundOn = _settings.Sound,
            VoiceOn = _settings.VoiceAnswers,
            HiddenFromCapture = _settings.HideFromScreenShare,
        };
        _companion.DashboardRequested += ShowDashboard;
        _meetings = new MeetingsService(_settings.Meetings, Save);
        _dashboardHost = new DashboardHost(_settings, Save, _journalStore = new JournalStore(SettingsStore.DefaultFolder),
            LoadJournal(), _meetings, JoinMeeting);
        _notion = new NotionService(SettingsStore.DefaultFolder, _settings.Notion, Save, _settings.DeviceId,
            _dashboardHost, Dispatcher, (title, text) => _tray?.ShowNotification(title, text));
        _dashboardHost.NotionState = () => new NotionView(_notion.HasToken, _notion.Syncing, _notion.Status, _notion.Enabled);
        _dashboardHost.SettingsState = SettingsState;
        _dashboardHost.ApplySetting = ApplySetting;
        _dashboardHost.CallChaathan = ShowWaterPreview;
        _dashboardHost.SyncNotionNow = () => _ = _notion.SyncAsync();
        _notion.StatusChanged += _dashboardHost.Refresh;
        LoadCharacter(_settings.Character);

        _tray = new TaskbarIcon
        {
            ToolTipText = "Chaathan",
            IconSource = new BitmapImage(new Uri("pack://application:,,,/Assets/chaathan.ico")),
            ContextMenu = BuildMenu(),
        };
        _tray.TrayMouseDoubleClick += (_, _) => ShowDashboard();
        _tray.ForceCreate(false); // efficiency mode would make the walk stutter

        _tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        _tick.Tick += (_, _) => CheckReminders();
        _tick.Start();

        _batteryTick = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        _batteryTick.Tick += async (_, _) => await CheckBatteriesAsync();
        _batteryTick.Start();
        _ = CheckBatteriesAsync();

        _meetings.SignInExpired += () =>
        {
            _meetingAlerts.Reset();
            _tray?.ShowNotification("Chaathan: meetings",
                "Your Google sign-in has expired. Sign in again from Meetings in the tray menu.");
        };
        _ = _meetings.StartAsync();
        _notion.Start();

        if (_settings.ShowVitals) ShowVitals(true);

        _hotkey = GlobalHotkey.TryRegister(_settings.Dashboard.Hotkey, ShowDashboard, out _hotkeyProblem);
        if (_hotkeyProblem is not null) Log("Dashboard hotkey: " + _hotkeyProblem);
        if (_settings.Dashboard.ListenForVoice) SetWakeListening(true);

        if (!_settings.HasGreeted)
        {
            _settings.HasGreeted = true;
            Save();
            Enqueue(new Appearance(
                "Namaskaram! Njan Chaathan. I'll remind you to drink water. " +
                "Right-click my face near the clock for options.",
                Mood.Laugh, Pose.Walk, BubbleKind.Info));
        }
        Log("Started.");
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tick?.Stop();
        _batteryTick?.Stop();
        _meetings?.Stop();
        _notion?.Dispose();
        _dashboard?.Close();
        _hotkey?.Dispose();
        _wakeListener?.Dispose();
        _companion?.Close(); // lets go of the microphone
        _tray?.Dispose();
        _singleInstance?.Dispose();
        base.OnExit(e);
    }

    // ---- reminders ---------------------------------------------------------------------

    private void CheckReminders()
    {
        CheckCall();
        foreach (var r in _engine.CollectDue())
            Enqueue(new Appearance(r.PickMessage(_random), r.Mood, r.Pose, BubbleKind.Drink, r));
        CheckSessions();
        CheckMeetings();
    }

    /// <summary>Walks in 10 minutes before each course session, and peeks in 15 minutes after it started.</summary>
    private void CheckSessions()
    {
        var now = DateTime.Now;
        var since = _sessionsCheckedTo;
        _sessionsCheckedTo = now;
        if (_engine.IsPaused) return;
        foreach (var s in SessionReminders.Due(_dashboardHost.Journal, since, now))
            Enqueue(new Appearance(s.Message, Mood.Happy, s.Late ? Pose.Peek : Pose.Walk, BubbleKind.Drink,
                new ReminderDefinition { Id = s.Id, Title = s.Course.ShortName, SnoozeMinutes = 10 }));
        foreach (var snooze in _sessionSnoozes.Where(x => x.At <= now).ToList())
        {
            _sessionSnoozes.Remove(snooze);
            Enqueue(new Appearance(snooze.Message, Mood.Happy, Pose.Peek, BubbleKind.Drink, snooze.Reminder));
        }
    }

    private void ShowWaterPreview()
    {
        var water = _settings.EnsureWater();
        // A preview isn't tied to the schedule, so the answer doesn't change anything.
        // You asked for him, so he comes even during a call.
        Enqueue(new Appearance(water.PickMessage(_random), water.Mood, water.Pose, BubbleKind.Drink, Requested: true));
    }

    /// <summary>Looks whether a call app (Teams, Meet in a browser, Zoom...) has the microphone.</summary>
    private bool CheckCall()
    {
        var app = _settings.QuietDuringCalls ? Calls.Find(MicrophoneUsers.Read()) : null;
        if (app != _onCall)
            Log(app is null ? "Call over: reminders can come again." : $"On a call ({app}): reminders wait.");
        _onCall = app;
        return app is not null;
    }

    private void Enqueue(Appearance appearance)
    {
        // Don't stack the same reminder twice if one is already waiting.
        if (appearance.Reminder is { } r && _queue.Any(q => q.Reminder?.Id == r.Id))
            return;
        if (appearance.Meeting is { } m && _queue.Any(q => q.Meeting?.Id == m.Id))
            return;
        _queue.Enqueue(appearance);
        _ = DrainQueueAsync();
    }

    private async Task DrainQueueAsync()
    {
        if (_draining) return;
        _draining = true;
        try
        {
            while (_queue.Count > 0)
            {
                // During a call he waits in the wings, and comes once it is over. One water
                // reminder waits, not one per interval: Enqueue leaves out repeats. Only one you
                // asked for comes now, ahead of the ones waiting.
                Appearance a;
                if (CheckCall())
                {
                    if (!_queue.Any(q => q.Requested))
                    {
                        await Task.Delay(TimeSpan.FromSeconds(5));
                        continue;
                    }
                    a = TakeRequested();
                }
                else
                {
                    a = _queue.Dequeue();
                }
                // A meeting reminder that waited in the queue until the meeting was over.
                if (a.Meeting is { } over && DateTime.Now >= over.End)
                    continue;
                var outcome = await _companion.PresentAsync(a, _settings.StaySeconds,
                    _settings.ComeFrom, _settings.StopPercent, _settings.Size);
                // Either answer leaves the schedule alone: he is next due one interval on.
                if (a.Reminder is { } r)
                {
                    Log($"{r.Title}: {outcome}");
                    // A yes to the water question is a glass on the dashboard. A preview from the
                    // tray isn't tied to the reminder, so it doesn't count.
                    if (r.Id == ReminderDefinition.WaterId && outcome == ReminderOutcome.Done)
                        _dashboardHost.CountGlass();
                    // A course session: yes ticks it off on the dashboard; "next time" comes back in 10 minutes.
                    if (r.Id.StartsWith("course:", StringComparison.Ordinal) && Guid.TryParse(r.Id["course:".Length..], out var courseId))
                    {
                        if (outcome == ReminderOutcome.Done) _dashboardHost.MarkSessionDone(courseId);
                        else if (outcome == ReminderOutcome.NextTime)
                            _sessionSnoozes.Add((r, a.Message, DateTime.Now.AddMinutes(r.SnoozeMinutes)));
                    }
                }
                if (a.Meeting is { } m)
                    OnMeetingAnswered(m, outcome);
            }
        }
        catch (Exception ex)
        {
            Log("Appearance failed: " + ex);
        }
        finally
        {
            _draining = false;
        }
    }

    /// <summary>Takes the first appearance you asked for out of the queue; the rest keep their order.</summary>
    private Appearance TakeRequested()
    {
        var all = _queue.ToList();
        var asked = all.First(q => q.Requested);
        all.Remove(asked);
        _queue.Clear();
        foreach (var rest in all) _queue.Enqueue(rest);
        return asked;
    }

    // ---- bluetooth ---------------------------------------------------------------------

    private void ShowBluetooth()
    {
        if (_bluetooth is null)
        {
            _bluetooth = new BluetoothWindow(_settings);
            _bluetooth.Closed += (_, _) => _bluetooth = null;
        }
        _bluetooth.Show();
        _bluetooth.WindowState = WindowState.Normal;
        _bluetooth.Activate();
    }

    /// <summary>Sends a Windows notification, and Chaathan to say it, for each connected
    /// device whose battery has gone below the limit.</summary>
    private async Task CheckBatteriesAsync()
    {
        if (_checkingBattery || _settings.BatteryAlertPercent <= 0) return;
        _checkingBattery = true;
        try
        {
            var devices = await Task.Run(BluetoothReader.Read);
            // The limit may have changed while reading, so take it now.
            var limit = _settings.BatteryAlertPercent;
            foreach (var d in _batteryAlerts.Check(devices, limit))
            {
                var message = $"{d.Name} battery is at {d.BatteryPercent}%, below your {limit}% limit.";
                Log(message);
                _tray?.ShowNotification("Chaathan: battery alert", message);
                if (!_engine.IsPaused)
                    Enqueue(new Appearance(message, Mood.Surprised, Pose.Walk, BubbleKind.Info));
            }
        }
        catch (Exception ex)
        {
            Log("Battery check failed: " + ex.Message);
        }
        finally
        {
            _checkingBattery = false;
        }
    }

    // ---- meetings ----------------------------------------------------------------------

    /// <summary>Says when a meeting is close or starting, and gives the morning agenda.
    /// Runs on the reminder tick, from the list <see cref="MeetingsService"/> keeps.</summary>
    private void CheckMeetings()
    {
        if (_meetings.UpdatedAt is null) return; // nothing read yet
        var now = DateTime.Now;
        var s = _settings.Meetings;

        foreach (var alert in _meetingAlerts.Check(_meetings.Meetings, now, s.LeadMinutes, s.StartingNudge))
            SayMeeting(alert, now);

        // The agenda waits for today's list and for the end of a pause, so it isn't lost.
        if (s.MorningAgenda && _meetings.UpdatedAt?.Date == now.Date && !_engine.IsPaused
            && Agenda.IsDue(s.LastAgendaDate, now, s.AgendaAfter))
        {
            s.LastAgendaDate = DateOnly.FromDateTime(now);
            Save();
            var ahead = Agenda.Ahead(_meetings.Meetings, now);
            if (Agenda.WorthSaying(ahead.Count, now))
                Enqueue(new Appearance(Agenda.Build(ahead), Mood.Thinking, Pose.Peek, BubbleKind.Info));
        }
    }

    private void SayMeeting(MeetingAlert alert, DateTime now)
    {
        var m = alert.Meeting;
        var via = m.Platform is { } platform ? $" on {platform}"
            : m.Location is { } place ? $" at {(place.Length > 40 ? place[..39] + "…" : place)}"
            : "";
        var minutes = Math.Max(1, (int)Math.Ceiling((m.Start - now).TotalMinutes));
        var message = alert.Kind == MeetingAlertKind.Soon
            ? $"{m.Subject} starts in {minutes} min{via}."
            : $"{m.Subject} is starting now{via}!";
        Log($"Meeting alert: {alert.Kind}"); // the title stays out of the log

        // The notification comes even while paused; the walk-in doesn't. On a call he can't
        // walk in (he would only come after it, too late), so the notification comes instead.
        var onCall = _onCall is not null;
        if (_settings.Meetings.Toast || onCall)
            _tray?.ShowNotification("Chaathan: meeting", message);
        if (!_engine.IsPaused && !onCall)
            Enqueue(new Appearance(message, Mood.Surprised,
                alert.Kind == MeetingAlertKind.Soon ? Pose.Walk : Pose.Run, BubbleKind.Meeting, Meeting: m));
    }

    private void OnMeetingAnswered(Meeting m, ReminderOutcome outcome)
    {
        switch (outcome)
        {
            case ReminderOutcome.Join:
                JoinMeeting(m);
                break;
            case ReminderOutcome.Done:
                _meetingAlerts.Handled(m);
                break;
            case ReminderOutcome.NextTime:
                _meetingAlerts.Snooze(m, DateTime.Now.AddMinutes(2));
                break;
            // Missed: no answer, so the "starting now" nudge still comes.
        }
    }

    /// <summary>Opens the call in the browser or its app. Only https links are opened.</summary>
    private void JoinMeeting(Meeting m)
    {
        _meetingAlerts.Handled(m);
        if (!MeetingLinks.IsSafe(m.JoinUrl))
        {
            Log("Not opening a meeting link that isn't https.");
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(m.JoinUrl!) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log("Could not open the meeting link: " + ex.Message);
        }
    }

    private void ShowMeetings()
    {
        if (_meetingsWindow is null)
        {
            _meetingsWindow = new MeetingsWindow(_meetings, JoinMeeting);
            _meetingsWindow.Closed += (_, _) => _meetingsWindow = null;
        }
        _meetingsWindow.Show();
        _meetingsWindow.WindowState = WindowState.Normal;
        _meetingsWindow.Activate();
    }

    private MenuItem BuildMeetingsMenu()
    {
        var meetings = new MenuItem { Header = "Meetings" };
        meetings.Items.Add(Item("Show meetings...", ShowMeetings));

        _meetingLeadItem = new MenuItem { Header = "Remind me" };
        foreach (var minutes in SettingChoices.MeetingLeads)
        {
            var choice = new MenuItem
            {
                Header = minutes == 0 ? "Off" : $"{minutes} minute{(minutes == 1 ? "" : "s")} before",
                Tag = minutes,
                IsCheckable = true,
            };
            choice.Click += (_, _) => SetMeetingLead(minutes);
            _meetingLeadItem.Items.Add(choice);
        }
        meetings.Items.Add(_meetingLeadItem);

        _meetingNudgeItem = Toggle("Nudge again when it starts", SetMeetingNudge);
        _meetingToastItem = Toggle("Windows notification", SetMeetingToast);
        _meetingAgendaItem = Toggle("Morning agenda", SetMeetingAgenda);
        meetings.Items.Add(_meetingNudgeItem);
        meetings.Items.Add(_meetingToastItem);
        meetings.Items.Add(_meetingAgendaItem);
        meetings.Items.Add(new Separator());

        // Signing out happens in the window, which asks first.
        _meetingAccountItem = new MenuItem();
        _meetingAccountItem.Click += (_, _) => _ = OpenMeetingsAccountAsync();
        meetings.Items.Add(_meetingAccountItem);
        return meetings;

        MenuItem Toggle(string header, Action<bool> set)
        {
            var item = new MenuItem { Header = header, IsCheckable = true };
            item.Click += (_, _) => set(item.IsChecked);
            return item;
        }
    }

    private void RefreshMeetingsMenu()
    {
        var next = _meetings.Next(DateTime.Now);
        _nextMeetingItem.Header = next is null ? "" : $"Meeting: {Shorten(next.Subject)} at {FormatWhen(next.Start)}";
        _nextMeetingItem.Visibility = next is null ? Visibility.Collapsed : Visibility.Visible;

        var s = _settings.Meetings;
        foreach (MenuItem choice in _meetingLeadItem.Items)
            choice.IsChecked = (int)choice.Tag == s.LeadMinutes;
        _meetingNudgeItem.IsChecked = s.StartingNudge;
        _meetingToastItem.IsChecked = s.Toast;
        _meetingAgendaItem.IsChecked = s.MorningAgenda;
        _meetingAccountItem.Header = _meetings.Status switch
        {
            MeetingsStatus.SetupNeeded => "Set up Google Calendar...",
            MeetingsStatus.SigningIn => "Signing in...",
            MeetingsStatus.SignedOut => "Sign in to Google...",
            _ => $"Signed in{(_meetings.Account is { } a ? $" as {a}" : "")}...",
        };

        static string Shorten(string text) => text.Length <= 30 ? text : text[..29] + "…";
    }

    // ---- notion --------------------------------------------------------------------------

    private MenuItem BuildNotionMenu()
    {
        var notion = new MenuItem { Header = "Notion sync" };
        _notionStatusItem = new MenuItem { IsEnabled = false };
        notion.Items.Add(_notionStatusItem);
        notion.Items.Add(new Separator());
        notion.Items.Add(Item("Sync now", () => _ = _notion.SyncAsync()));
        _notionAutoItem = new MenuItem { Header = "Sync automatically", IsCheckable = true };
        _notionAutoItem.Click += (_, _) => SetNotionAuto(_notionAutoItem.IsChecked);
        notion.Items.Add(_notionAutoItem);
        notion.Items.Add(Item("Use token from clipboard", () => _ = _notion.UseClipboardTokenAsync()));
        notion.Items.Add(Item("Forget token", _notion.Forget));
        return notion;
    }

    // ---- dashboard -----------------------------------------------------------------------

    private JournalStore _journalStore = null!;

    private Journal LoadJournal()
    {
        try
        {
            var journal = _journalStore.Load();
            journal.Prune(DateOnly.FromDateTime(DateTime.Now));
            return journal;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log("Could not read the journal: " + ex.Message);
            return new Journal();
        }
    }

    /// <summary>Opens the full-screen dashboard, or brings it to the front.</summary>
    private void ShowDashboard()
    {
        if (_dashboard is null)
        {
            var web = Path.Combine(AppContext.BaseDirectory, "Dashboard");
            var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Chaathan", "WebView2");
            _dashboard = new Dashboard.DashboardWindow(_dashboardHost, web, data);
            _dashboard.Closed += (_, _) => _dashboard = null;
            _dashboard.Show();
        }
        if (_dashboard.WindowState == WindowState.Minimized) _dashboard.WindowState = WindowState.Normal;
        _dashboard.Activate();
    }

    /// <summary>Asks for the name the dashboard greets with, and redraws an open dashboard.</summary>
    private void AskName()
    {
        var window = new NameWindow(_settings.Dashboard.ProfileName);
        if (window.ShowDialog() != true || window.ChosenName == _settings.Dashboard.ProfileName) return;
        _settings.Dashboard.ProfileName = window.ChosenName;
        Save();
        _dashboardHost.Refresh();
    }

    private void SetWakeListening(bool on)
    {
        if (on)
        {
            _wakeListener ??= new DashboardListener(Dispatcher, ShowDashboard);
            if (!_wakeListener.Start())
                _tray?.ShowNotification("Chaathan: dashboard",
                    "Can't listen for \"Chaathan dashboard\": no microphone or speech recognizer was found.");
        }
        else
        {
            _wakeListener?.Dispose();
            _wakeListener = null;
        }
    }

    // ---- theme -------------------------------------------------------------------------

    /// <summary>Recolours the speech bubbles, including any already showing.</summary>
    public static void ApplyTheme(ResourceDictionary resources, AppTheme theme) =>
        resources.MergedDictionaries[0] = new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/Chaathan;component/Themes/{theme}.xaml"),
        };

    // ---- vitals widget -----------------------------------------------------------------

    private void ShowVitals(bool show)
    {
        if (show)
        {
            if (_vitals is null)
            {
                _vitals = new VitalsWindow(_settings, Save);
                _vitals.Dismissed += () => SetVitals(false); // closed from the widget: the page and tray follow
                DressVitals();
            }
            _vitals.Show();
        }
        else
        {
            _vitals?.Close(); // a fresh one starts with fresh peaks
            _vitals = null;
        }
    }

    /// <summary>Gives the widget its own copy of the current character's head.</summary>
    private void DressVitals()
    {
        if (_vitals is null) return;
        var info = CharacterLibrary.Find(_settings.Character) ?? CharacterLibrary.Find(CharacterLibrary.FallbackName);
        if (info is null) return;
        try
        {
            _vitals.SetCharacter(CharacterLibrary.Load(info));
        }
        catch (Exception ex)
        {
            Log($"Could not show '{info.Name}' on the vitals widget: {ex.Message}");
        }
    }

    // ---- characters --------------------------------------------------------------------

    private void LoadCharacter(string name)
    {
        foreach (var candidate in new[] { name, CharacterLibrary.FallbackName })
        {
            var info = CharacterLibrary.Find(candidate);
            if (info is null)
            {
                Log($"Character '{candidate}' not found in {CharacterLibrary.BuiltInFolder} or {CharacterLibrary.UserFolder}.");
                continue;
            }
            try
            {
                _companion.SetCharacter(CharacterLibrary.Load(info), LoadVoice(info), info.FilePath);
                if (!candidate.Equals(name, StringComparison.OrdinalIgnoreCase))
                    Log($"Using '{candidate}' instead of '{name}'.");
                return;
            }
            catch (Exception ex)
            {
                Log($"Could not load character '{candidate}': {ex.Message}");
            }
        }
        MessageBox.Show("No character could be loaded. Check the Characters folder next to Chaathan.exe.",
            "Chaathan", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    /// <summary>The character's own lines; a broken voice file only costs the lines.</summary>
    private static CharacterVoice LoadVoice(CharacterInfo info)
    {
        try
        {
            return CharacterVoice.LoadFor(info.FilePath);
        }
        catch (Exception ex)
        {
            Log($"Could not read the voice file for '{info.Name}': {ex.Message}");
            return new CharacterVoice();
        }
    }

    // ---- tray menu ---------------------------------------------------------------------

    private ContextMenu BuildMenu()
    {
        var menu = new ContextMenu();

        menu.Items.Add(new MenuItem { Header = "Chaathan", IsEnabled = false, FontWeight = FontWeights.Bold });
        _nextItem = new MenuItem { IsEnabled = false };
        menu.Items.Add(_nextItem);
        _nextMeetingItem = new MenuItem { IsEnabled = false, Visibility = Visibility.Collapsed };
        menu.Items.Add(_nextMeetingItem);
        menu.Items.Add(new Separator());

        _dashboardItem = Item("Dashboard...", ShowDashboard);
        _dashboardItem.FontWeight = FontWeights.SemiBold;
        menu.Items.Add(_dashboardItem);
        menu.Items.Add(Item("Call Chaathan now", ShowWaterPreview));
        menu.Items.Add(Item("Your name...", AskName));

        _wakeItem = new MenuItem { Header = "Listen for \"Chaathan dashboard\"", IsCheckable = true,
            ToolTip = "Keeps the microphone open (offline) for these two words. Off unless you turn it on." };
        _wakeItem.Click += (_, _) => SetWakeWord(_wakeItem.IsChecked);

        _vitalsItem = new MenuItem { Header = "Vitals widget", IsCheckable = true };
        _vitalsItem.Click += (_, _) => SetVitals(_vitalsItem.IsChecked);
        menu.Items.Add(_vitalsItem);

        menu.Items.Add(BuildMeetingsMenu());
        menu.Items.Add(BuildNotionMenu());

        menu.Items.Add(Item("Bluetooth devices...", ShowBluetooth));

        _batteryItem = new MenuItem { Header = "Battery alert" };
        foreach (var percent in SettingChoices.BatteryAlerts)
        {
            var choice = new MenuItem
            {
                Header = percent == 0 ? "Off" : $"Below {percent}%",
                Tag = percent,
                IsCheckable = true,
            };
            choice.Click += (_, _) => SetBatteryAlert(percent);
            _batteryItem.Items.Add(choice);
        }
        menu.Items.Add(_batteryItem);

        _waterItem = new MenuItem { Header = "Water reminder", IsCheckable = true };
        _waterItem.Click += (_, _) => SetWater(_waterItem.IsChecked);
        menu.Items.Add(_waterItem);

        _intervalItem = new MenuItem { Header = "Remind me every" };
        foreach (var minutes in SettingChoices.Intervals)
        {
            var choice = new MenuItem { Header = $"{minutes} minutes", Tag = minutes, IsCheckable = true };
            choice.Click += (_, _) => SetWaterEvery(minutes);
            _intervalItem.Items.Add(choice);
        }
        menu.Items.Add(_intervalItem);

        _pauseItem = Item("Pause for 1 hour", TogglePause);
        menu.Items.Add(_pauseItem);

        menu.Items.Add(new Separator());

        _sideItem = new MenuItem { Header = "Comes from" };
        foreach (var side in Enum.GetValues<ScreenSide>())
        {
            var choice = new MenuItem { Header = side.ToString(), Tag = side, IsCheckable = true };
            choice.Click += (_, _) => SetComeFrom(side);
            _sideItem.Items.Add(choice);
        }
        menu.Items.Add(_sideItem);

        _stopItem = new MenuItem { Header = "Stops at" };
        foreach (var percent in SettingChoices.StopPercents)
        {
            var choice = new MenuItem { Header = $"{percent}% from the edge", Tag = percent, IsCheckable = true };
            choice.Click += (_, _) => SetStopAt(percent);
            _stopItem.Items.Add(choice);
        }
        menu.Items.Add(_stopItem);

        _characterItem = new MenuItem { Header = "Character" };
        menu.Items.Add(_characterItem);

        _sizeItem = new MenuItem { Header = "Size" };
        foreach (var size in Enum.GetValues<CharacterSize>())
        {
            var choice = new MenuItem { Header = size.ToString(), Tag = size, IsCheckable = true };
            choice.Click += (_, _) => SetSize(size);
            _sizeItem.Items.Add(choice);
        }
        menu.Items.Add(_sizeItem);

        _themeItem = new MenuItem { Header = "Theme" };
        foreach (var theme in Enum.GetValues<AppTheme>())
        {
            var choice = new MenuItem { Header = theme.ToString(), Tag = theme, IsCheckable = true };
            choice.Click += (_, _) => SetBubbleTheme(theme);
            _themeItem.Items.Add(choice);
        }
        menu.Items.Add(_themeItem);

        _soundItem = new MenuItem { Header = "Sound", IsCheckable = true };
        _soundItem.Click += (_, _) => SetSound(_soundItem.IsChecked);
        menu.Items.Add(_soundItem);

        _voiceItem = new MenuItem { Header = "Answer by voice", IsCheckable = true };
        _voiceItem.Click += (_, _) => SetVoiceAnswers(_voiceItem.IsChecked);
        menu.Items.Add(_voiceItem);
        menu.Items.Add(_wakeItem);

        _callsItem = new MenuItem { Header = "Wait while I'm on a call", IsCheckable = true,
            ToolTip = "Teams, Google Meet, Zoom and the like: he waits while one of them has the microphone." };
        _callsItem.Click += (_, _) => SetQuietDuringCalls(_callsItem.IsChecked);
        menu.Items.Add(_callsItem);

        _captureItem = new MenuItem { Header = "Hide me from screen sharing", IsCheckable = true,
            ToolTip = "Screen sharing, screenshots and recordings leave him out. Turn off to record him." };
        _captureItem.Click += (_, _) => SetHideFromScreenShare(_captureItem.IsChecked);
        menu.Items.Add(_captureItem);

        _startupItem = new MenuItem { Header = "Start with Windows", IsCheckable = true };
        _startupItem.Click += (_, _) => SetStartWithWindows(_startupItem.IsChecked);
        menu.Items.Add(_startupItem);

        menu.Items.Add(Item("Open settings folder", OpenSettingsFolder));

        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Exit", Shutdown));

        menu.Opened += (_, _) => RefreshMenu();
        RefreshMenu();
        return menu;
    }

    // ---- settings, shared by the tray menu and the dashboard's Settings page --------------

    /// <summary>The reminders' state in a few words, for the tray's top line and the Settings page.</summary>
    private string ReminderStatus() =>
        _engine.IsPaused
            ? $"Paused until {_engine.PausedUntil:HH:mm}"
            : _onCall is { } call
                ? $"On a call ({call}): I'll wait"
            : _engine.Soonest() is { } next
                ? $"Next: {next.Reminder.Title} at {FormatWhen(next.At)}"
                : "No reminders scheduled";

    private SettingsView SettingsState()
    {
        var water = _settings.EnsureWater();
        var m = _settings.Meetings;
        return new SettingsView(
            new RemindersSettingsView(
                water.Enabled, water.IntervalMinutes, SettingChoices.Intervals, _engine.IsPaused, ReminderStatus(),
                _settings.QuietDuringCalls, _settings.BatteryAlertPercent, SettingChoices.BatteryAlerts),
            new CharacterSettingsView(
                CharacterLibrary.Find(_settings.Character)?.Name ?? _settings.Character,
                [.. CharacterLibrary.Discover().Select(c => c.Name)], _companion.IsPresenting,
                _settings.ComeFrom.ToString(), SettingChoices.Sides, _settings.StopPercent, SettingChoices.StopPercents,
                _settings.Size.ToString(), SettingChoices.Sizes, _settings.Sound, _settings.VoiceAnswers,
                _settings.Dashboard.ListenForVoice, _settings.HideFromScreenShare),
            new MeetingsSettingsView(
                _meetings.Status switch
                {
                    MeetingsStatus.SetupNeeded => "setup",
                    MeetingsStatus.SignedOut => "signedOut",
                    MeetingsStatus.SigningIn => "signingIn",
                    _ => "ready",
                },
                _meetings.Account, m.LeadMinutes, SettingChoices.MeetingLeads, m.StartingNudge, m.Toast, m.MorningAgenda),
            new AppSettingsView(
                _settings.Theme.ToString(), SettingChoices.BubbleThemes, StartupRegistration.IsEnabled(), _settings.ShowVitals,
                _hotkey is null ? "" : Hotkey.Parse(_settings.Dashboard.Hotkey)?.ToString() ?? "", _hotkeyProblem));
    }

    /// <summary>A setting from the Settings page (already checked against the choices).</summary>
    private void ApplySetting(SettingChange change)
    {
        switch (change.Key)
        {
            case SettingKey.Water: SetWater(change.On); break;
            case SettingKey.WaterEvery: SetWaterEvery(change.Number); break;
            case SettingKey.Pause: TogglePause(); break;
            case SettingKey.QuietDuringCalls: SetQuietDuringCalls(change.On); break;
            case SettingKey.BatteryAlert: SetBatteryAlert(change.Number); break;
            case SettingKey.NotionAuto: SetNotionAuto(change.On); break;
            // The app reads the clipboard itself, so the token never passes through the page.
            case SettingKey.NotionTokenFromClipboard: _ = _notion.UseClipboardTokenAsync(); break;
            case SettingKey.NotionForget: _notion.Forget(); _dashboardHost.Refresh(); break;

            case SettingKey.Character: SetCharacter(change.Text ?? ""); break;
            case SettingKey.ComeFrom: SetComeFrom((ScreenSide)change.Number); break;
            case SettingKey.StopAt: SetStopAt(change.Number); break;
            case SettingKey.Size: SetSize((CharacterSize)change.Number); break;
            case SettingKey.Sound: SetSound(change.On); break;
            case SettingKey.VoiceAnswers: SetVoiceAnswers(change.On); break;
            case SettingKey.WakeWord: SetWakeWord(change.On); break;
            case SettingKey.HideFromScreenShare: SetHideFromScreenShare(change.On); break;
            case SettingKey.OpenCharactersFolder: OpenCharactersFolder(); break;

            case SettingKey.MeetingLead: SetMeetingLead(change.Number); break;
            case SettingKey.MeetingNudge: SetMeetingNudge(change.On); break;
            case SettingKey.MeetingToast: SetMeetingToast(change.On); break;
            case SettingKey.MeetingAgenda: SetMeetingAgenda(change.On); break;
            case SettingKey.ShowMeetings: ShowMeetings(); break;
            case SettingKey.MeetingsAccount: _ = OpenMeetingsAccountAsync(); break;

            case SettingKey.BubbleTheme: SetBubbleTheme((AppTheme)change.Number); break;
            case SettingKey.StartWithWindows: SetStartWithWindows(change.On); break;
            case SettingKey.Vitals: SetVitals(change.On); break;
            case SettingKey.ShowBluetooth: ShowBluetooth(); break;
            case SettingKey.OpenSettingsFolder: OpenSettingsFolder(); break;
        }
    }

    /// <summary>Saves the settings and redraws an open dashboard, so the tray and the page agree.</summary>
    private void SettingsChanged()
    {
        Save();
        _dashboardHost.Refresh();
    }

    private void SetWater(bool on)
    {
        var water = _settings.EnsureWater();
        water.Enabled = on;
        _engine.Reschedule(water.Id);
        SettingsChanged();
    }

    private void SetWaterEvery(int minutes)
    {
        var water = _settings.EnsureWater();
        water.IntervalMinutes = minutes;
        _engine.Reschedule(water.Id);
        SettingsChanged();
    }

    private void TogglePause()
    {
        if (_engine.IsPaused) _engine.Resume();
        else _engine.Pause(TimeSpan.FromHours(1));
        _dashboardHost.Refresh(); // a pause is not saved: it ends with the app
    }

    private void SetQuietDuringCalls(bool on)
    {
        _settings.QuietDuringCalls = on;
        CheckCall();
        SettingsChanged();
    }

    private void SetBatteryAlert(int percent)
    {
        _settings.BatteryAlertPercent = percent;
        _batteryAlerts.Reset();
        _bluetooth?.ShowAlertSetting();
        SettingsChanged();
        _ = CheckBatteriesAsync();
    }

    private void SetNotionAuto(bool on)
    {
        _notion.SetEnabled(on); // saves
        _dashboardHost.Refresh();
    }

    /// <summary>Only a character the library has; while he is on screen, he is switched once he has walked off (ignored now).</summary>
    private void SetCharacter(string name)
    {
        if (_companion.IsPresenting) { _dashboardHost.Refresh(); return; } // switch once he has walked off
        if (CharacterLibrary.Find(name) is not { } info) return;
        _settings.Character = info.Name;
        LoadCharacter(info.Name);
        DressVitals();
        SettingsChanged();
    }

    private void SetComeFrom(ScreenSide side) { _settings.ComeFrom = side; SettingsChanged(); }

    private void SetStopAt(int percent) { _settings.StopPercent = percent; SettingsChanged(); }

    private void SetSize(CharacterSize size) { _settings.Size = size; SettingsChanged(); }

    private void SetSound(bool on) { _settings.Sound = _companion.SoundOn = on; SettingsChanged(); }

    private void SetVoiceAnswers(bool on) { _settings.VoiceAnswers = _companion.VoiceOn = on; SettingsChanged(); }

    private void SetWakeWord(bool on)
    {
        _settings.Dashboard.ListenForVoice = on;
        SetWakeListening(on);
        SettingsChanged();
    }

    private void SetHideFromScreenShare(bool on) { _settings.HideFromScreenShare = _companion.HiddenFromCapture = on; SettingsChanged(); }

    private void SetMeetingLead(int minutes) { _settings.Meetings.LeadMinutes = minutes; SettingsChanged(); }

    private void SetMeetingNudge(bool on) { _settings.Meetings.StartingNudge = on; SettingsChanged(); }

    private void SetMeetingToast(bool on) { _settings.Meetings.Toast = on; SettingsChanged(); }

    private void SetMeetingAgenda(bool on) { _settings.Meetings.MorningAgenda = on; SettingsChanged(); }

    /// <summary>Signing out happens in the meetings window, which asks first; signed out, it starts signing in.</summary>
    private async Task OpenMeetingsAccountAsync()
    {
        ShowMeetings();
        if (_meetings.Status == MeetingsStatus.SignedOut)
            await _meetings.SignInAsync();
    }

    private void SetBubbleTheme(AppTheme theme)
    {
        _settings.Theme = theme;
        ApplyTheme(Resources, theme);
        SettingsChanged();
    }

    private void SetStartWithWindows(bool on)
    {
        StartupRegistration.Set(on);
        _settings.StartWithWindows = on;
        SettingsChanged();
    }

    private void SetVitals(bool on)
    {
        _settings.ShowVitals = on;
        ShowVitals(on);
        SettingsChanged();
    }

    private void OpenSettingsFolder() => OpenFolder(_store.Folder);

    private void OpenCharactersFolder() => OpenFolder(CharacterLibrary.UserFolder);

    private static void OpenFolder(string folder)
    {
        Directory.CreateDirectory(folder);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
    }

    private void RefreshMenu()
    {
        var water = _settings.EnsureWater();

        _nextItem.Header = ReminderStatus();

        _waterItem.IsChecked = water.Enabled;
        foreach (MenuItem choice in _intervalItem.Items)
            choice.IsChecked = (int)choice.Tag == water.IntervalMinutes;
        _pauseItem.Header = _engine.IsPaused ? "Resume reminders" : "Pause for 1 hour";
        _startupItem.IsChecked = StartupRegistration.IsEnabled();
        RefreshMeetingsMenu();
        _notionStatusItem.Header = _notion.Status;
        _notionAutoItem.IsChecked = _notion.Enabled;
        _soundItem.IsChecked = _settings.Sound;
        _voiceItem.IsChecked = _settings.VoiceAnswers;
        _wakeItem.IsChecked = _wakeListener?.IsListening == true;
        _callsItem.IsChecked = _settings.QuietDuringCalls;
        _captureItem.IsChecked = _settings.HideFromScreenShare;
        _dashboardItem.InputGestureText = _hotkey is null ? "" : Hotkey.Parse(_settings.Dashboard.Hotkey)?.ToString() ?? "";
        _dashboardItem.ToolTip = _hotkeyProblem is null ? null : $"Hotkey not set: {_hotkeyProblem}. Change \"Dashboard\" > \"Hotkey\" in settings.json.";
        _vitalsItem.IsChecked = _settings.ShowVitals;
        foreach (MenuItem choice in _batteryItem.Items)
            choice.IsChecked = (int)choice.Tag == _settings.BatteryAlertPercent;
        foreach (MenuItem choice in _sideItem.Items)
            choice.IsChecked = (ScreenSide)choice.Tag == _settings.ComeFrom;
        foreach (MenuItem choice in _stopItem.Items)
            choice.IsChecked = (int)choice.Tag == _settings.StopPercent;

        foreach (MenuItem choice in _themeItem.Items)
            choice.IsChecked = (AppTheme)choice.Tag == _settings.Theme;

        foreach (MenuItem choice in _sizeItem.Items)
            choice.IsChecked = (CharacterSize)choice.Tag == _settings.Size;

        _characterItem.Items.Clear();
        foreach (var c in CharacterLibrary.Discover())
        {
            var item = new MenuItem
            {
                Header = c.Name,
                IsCheckable = true,
                IsChecked = c.Name.Equals(_settings.Character, StringComparison.OrdinalIgnoreCase),
            };
            item.Click += (_, _) => SetCharacter(c.Name);
            _characterItem.Items.Add(item);
        }
        _characterItem.Items.Add(new Separator());
        _characterItem.Items.Add(Item("Open my characters folder", OpenCharactersFolder));
    }

    private static string FormatWhen(DateTime at) =>
        at.Date == DateTime.Today ? at.ToString("HH:mm")
        : at.Date == DateTime.Today.AddDays(1) ? "tomorrow " + at.ToString("HH:mm")
        : at.ToString("ddd HH:mm");

    private static MenuItem Item(string header, Action onClick)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => onClick();
        return item;
    }

    // ---- housekeeping ------------------------------------------------------------------

    private void Save()
    {
        try { _store.Save(_settings); }
        catch (Exception ex) { Log("Could not save settings: " + ex.Message); }
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log("Unhandled: " + e.Exception);
        e.Handled = true; // keep the tray app alive; details are in log.txt
    }

    /// <summary>Past this, log.txt becomes log.old.txt (replacing the one before) and starts again.</summary>
    private const long LogLimit = 512 * 1024;

    internal static void Log(string line)
    {
        try
        {
            Directory.CreateDirectory(SettingsStore.DefaultFolder);
            var path = Path.Combine(SettingsStore.DefaultFolder, "log.txt");
            if (new FileInfo(path) is { Exists: true, Length: > LogLimit })
                File.Move(path, Path.Combine(SettingsStore.DefaultFolder, "log.old.txt"), overwrite: true);
            File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {line}{Environment.NewLine}");
        }
        catch
        {
            // logging must never crash the app
        }
    }
}
