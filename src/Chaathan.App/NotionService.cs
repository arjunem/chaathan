using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using Chaathan.Core;

namespace Chaathan.App;

/// <summary>Keeps the Notion token on disk encrypted with Windows DPAPI, so only your Windows account can read it.</summary>
internal sealed class NotionTokenStore(string folder)
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Chaathan.NotionToken.v1");

    private string FilePath => Path.Combine(folder, "notion-token.bin");

    public bool Has => File.Exists(FilePath);

    public void Save(string token)
    {
        Directory.CreateDirectory(folder);
        var sealedBytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(token), Entropy, DataProtectionScope.CurrentUser);
        var temp = FilePath + ".tmp";
        File.WriteAllBytes(temp, sealedBytes);
        File.Move(temp, FilePath, overwrite: true);
    }

    public string? Load()
    {
        if (!Has) return null;
        try
        {
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(FilePath), Entropy, DataProtectionScope.CurrentUser));
        }
        catch (CryptographicException)
        {
            File.Delete(FilePath); // from another PC or user: treat as no token
            return null;
        }
    }

    public void Delete()
    {
        if (Has) File.Delete(FilePath);
    }
}

/// <summary>
/// Runs the Notion sync: after changes (a little later, so a burst is one sync), on a timer, at
/// start and on request. Never blocks the app; a failure is shown in the menu and tried again.
/// </summary>
internal sealed class NotionService : IDisposable
{
    /// <summary>A burst of actions (typing a few notes, ticking a few boxes) is one sync, this long after the last.</summary>
    private static readonly TimeSpan AfterChange = TimeSpan.FromSeconds(3);
    /// <summary>How often Notion is read for edits made there.</summary>
    private static readonly TimeSpan Every = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan AtStart = TimeSpan.FromSeconds(10);
    /// <summary>One connection pool for every sync, so a sync a minute reuses the open TLS
    /// connection instead of making (and leaving in TIME_WAIT) a new one each time. Each sync still
    /// gets its own HttpClient, as NotionClient sets the token on the client's headers.</summary>
    private static readonly SocketsHttpHandler Connections = new() { PooledConnectionLifetime = TimeSpan.FromMinutes(10) };

    private readonly NotionSettings _settings;
    private readonly Action _saveSettings;
    private readonly string _deviceId;
    private readonly DashboardHost _host;
    private readonly Dispatcher _ui;
    private readonly NotionTokenStore _tokens;
    private readonly NotionSyncStateStore _stateStore;
    private readonly NotionSyncState _state;
    private readonly DispatcherTimer _soon;
    private readonly DispatcherTimer _every;
    private readonly Action<string, string> _notify;
    private bool _running;
    private bool _again; // something changed while a sync was running

    public NotionService(string folder, NotionSettings settings, Action saveSettings, string deviceId,
        DashboardHost host, Dispatcher ui, Action<string, string> notify)
    {
        _settings = settings;
        _saveSettings = saveSettings;
        _deviceId = deviceId;
        _host = host;
        _ui = ui;
        _notify = notify;
        _tokens = new NotionTokenStore(folder);
        _stateStore = new NotionSyncStateStore(folder);
        _state = _stateStore.Load();

        _soon = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = AfterChange };
        _soon.Tick += (_, _) => { _soon.Stop(); _ = SyncAsync(); };
        _every = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = Every };
        _every.Tick += (_, _) => _ = SyncAsync();
        host.Saved += RequestSync;
    }

    /// <summary>What the menu says: the last result, or what is needed.</summary>
    public string Status
    {
        get => _status;
        private set
        {
            if (_status == value) return;
            _status = value;
            StatusChanged?.Invoke();
        }
    }
    private string _status = "Not connected";

    /// <summary>A sync is running now.</summary>
    public bool Syncing => _running;

    /// <summary>Raised on the UI thread when <see cref="Status"/> or <see cref="Syncing"/> changes, for the dashboard's button.</summary>
    public event Action? StatusChanged;

    public bool Enabled => _settings.Enabled;

    public bool HasToken => _tokens.Has;

    public void Start()
    {
        Status = HasToken ? (_state.LastSyncUtc is { } at ? $"Last synced {at.ToLocalTime():HH:mm}" : "Ready") : "Not connected";
        if (!_settings.Enabled) return;
        _every.Start();
        _ = SyncAfterStartAsync();
    }

    private async Task SyncAfterStartAsync()
    {
        await Task.Delay(AtStart); // let the app finish starting first
        if (_settings.Enabled) await SyncAsync();
    }

    public void SetEnabled(bool on)
    {
        _settings.Enabled = on;
        _saveSettings();
        if (on) { _every.Start(); RequestSync(); }
        else { _every.Stop(); _soon.Stop(); }
    }

    /// <summary>Soon, not now: a burst of changes makes one sync.</summary>
    public void RequestSync()
    {
        if (!_settings.Enabled || !HasToken) return;
        _soon.Stop();
        _soon.Start();
    }

    /// <summary>Takes the token from the clipboard, checks it with Notion, keeps it, and syncs.</summary>
    public async Task UseClipboardTokenAsync()
    {
        string token;
        try { token = (Clipboard.GetText() ?? "").Trim(); }
        catch (System.Runtime.InteropServices.ExternalException) { token = ""; } // clipboard busy
        if (!(token.StartsWith("ntn_", StringComparison.Ordinal) || token.StartsWith("secret_", StringComparison.Ordinal)) || token.Length < 20)
        {
            _notify("Chaathan: Notion", "Copy the connection's token first (it starts with ntn_), then choose this again.");
            return;
        }
        try
        {
            using var http = new HttpClient(Connections, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(30) };
            var name = await new NotionClient(http, token).WhoAmIAsync();
            _tokens.Save(token);
            try { Clipboard.Clear(); } catch (System.Runtime.InteropServices.ExternalException) { /* busy: leave it */ }
            _notify("Chaathan: Notion", $"Connected as {name}. Syncing now.");
            if (!_settings.Enabled) SetEnabled(true);
            await SyncAsync();
        }
        catch (Exception ex) when (ex is NotionException or HttpRequestException or TaskCanceledException)
        {
            Status = ex.Message;
            App.Log("Notion token check failed: " + ex.Message);
            _notify("Chaathan: Notion", ex.Message);
        }
    }

    public void Forget()
    {
        _tokens.Delete();
        _soon.Stop();
        _every.Stop();
        _settings.Enabled = false;
        _saveSettings();
        Status = "Not connected";
    }

    public async Task SyncAsync()
    {
        if (_tokens.Load() is not { } token) return;
        if (_running)
        {
            _again = true; // not lost: one more sync follows this one
            return;
        }
        _running = true;
        Status = "Syncing...";
        try
        {
            using var http = new HttpClient(Connections, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(60) };
            var sync = new NotionSync(new NotionClient(http, token), _state, _deviceId, Environment.MachineName);
            var today = DateOnly.FromDateTime(DateTime.Now);
            var report = await Task.Run(() => sync.SyncAsync(_host.Journal,
                work => _ui.InvokeAsync(work).Task, () => _host.SaveJournalQuietly(), today));
            _stateStore.Save(_state);
            Status = $"Synced {DateTime.Now:HH:mm}: {report}";
            if (report.Pulled > 0) _host.Refresh();
            if (report.Pulled + report.Pushed + report.Days > 0) App.Log("Notion sync: " + report); // "Up to date" every minute is noise
        }
        catch (Exception ex) when (ex is NotionException or HttpRequestException or TaskCanceledException or IOException)
        {
            Status = "Sync failed: " + ex.Message;
            App.Log("Notion sync failed: " + ex.Message);
            try { _stateStore.Save(_state); } catch (IOException) { /* next sync starts from what Notion has */ }
        }
        finally
        {
            _running = false;
            StatusChanged?.Invoke(); // the button stops turning
            if (_again)
            {
                _again = false;
                RequestSync();
            }
        }
    }

    public void Dispose()
    {
        _soon.Stop();
        _every.Stop();
        _host.Saved -= RequestSync;
    }
}
