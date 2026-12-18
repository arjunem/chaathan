using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Chaathan.Core;

namespace Chaathan.App;

/// <summary>Today's and tomorrow's meetings, with a Join button for each call, and the
/// Google sign-in. Redraws when the list changes and every half minute while open.</summary>
public partial class MeetingsWindow : Window
{
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(30) };
    private readonly MeetingsService _meetings;
    private readonly Action<Meeting> _join;

    internal MeetingsWindow(MeetingsService meetings, Action<Meeting> join)
    {
        InitializeComponent();
        _meetings = meetings;
        _join = join;
        _meetings.Changed += Render;
        _clock.Tick += (_, _) => Render();
        Loaded += (_, _) => _clock.Start();
        Closed += (_, _) =>
        {
            _clock.Stop();
            _meetings.Changed -= Render;
        };
        Render();
    }

    private void Render()
    {
        var status = _meetings.Status;
        var signedIn = status is MeetingsStatus.Ready or MeetingsStatus.Problem or MeetingsStatus.Loading;

        SignInButton.Visibility = status is MeetingsStatus.SignedOut or MeetingsStatus.SigningIn
            ? Visibility.Visible : Visibility.Collapsed;
        SignInButton.Content = status == MeetingsStatus.SigningIn ? "Cancel" : "Sign in to Google";
        SignOutButton.Visibility = signedIn ? Visibility.Visible : Visibility.Collapsed;
        RefreshButton.Visibility = status == MeetingsStatus.SigningIn ? Visibility.Collapsed : Visibility.Visible;
        FolderButton.Visibility = status == MeetingsStatus.SetupNeeded ? Visibility.Visible : Visibility.Collapsed;

        AccountText.Text = status switch
        {
            MeetingsStatus.SetupNeeded => "",
            MeetingsStatus.SigningIn => "Finish signing in in your browser...",
            MeetingsStatus.SignedOut => "Not signed in.",
            _ => $"Google Calendar{(_meetings.Account is { } a ? $": {a}" : "")}"
                 + (_meetings.UpdatedAt is { } at ? $"  ·  updated {at:HH:mm}" : ""),
        };

        StatusText.Text = status switch
        {
            MeetingsStatus.SetupNeeded =>
                "To read your meetings, Chaathan needs a Google OAuth client file. Follow \"Meetings\" in " +
                "the README to make one, save it as\n" + GoogleCalendarSource.ClientFile + "\nthen click Refresh.",
            MeetingsStatus.SignedOut => _meetings.Problem ??
                "Sign in to let Chaathan read (only read) your Google Calendar and remind you before meetings.",
            MeetingsStatus.SigningIn =>
                "A browser window has opened. Choose your account and allow \"See and download any calendar " +
                "you can access\". Chaathan can't see your mail or change anything.",
            MeetingsStatus.Loading => "Reading your meetings...",
            MeetingsStatus.Problem => $"{_meetings.Problem}" +
                (_meetings.UpdatedAt is { } at ? $" Showing the list from {at:HH:mm}." : ""),
            _ => _meetings.Meetings.Count == 0 ? "No meetings today or tomorrow." : "",
        };
        StatusText.Visibility = string.IsNullOrEmpty(StatusText.Text) ? Visibility.Collapsed : Visibility.Visible;

        MeetingList.Children.Clear();
        if (!signedIn) return;
        var now = DateTime.Now;
        foreach (var day in new[] { now.Date, now.Date.AddDays(1) })
        {
            var those = _meetings.Meetings.Where(m => m.Start.Date == day || (m.IsAllDay && m.Start <= day && m.End > day))
                .OrderBy(m => !m.IsAllDay).ThenBy(m => m.Start).ToList();
            if (those.Count == 0) continue;
            MeetingList.Children.Add(Heading(day == now.Date ? "Today" : "Tomorrow"));
            foreach (var m in those)
                MeetingList.Children.Add(Row(m, now));
        }
    }

    private static TextBlock Heading(string text)
    {
        var heading = new TextBlock { Text = text, FontWeight = FontWeights.Bold, FontSize = 13, Margin = new Thickness(0, 4, 0, 6) };
        return heading;
    }

    private FrameworkElement Row(Meeting m, DateTime now)
    {
        var over = m.End <= now;
        var current = !m.IsAllDay && m.Start <= now && now < m.End;
        var faded = over || m.IsCancelled || m.Declined;

        var top = new DockPanel();
        if (MeetingLinks.IsSafe(m.JoinUrl) && !over && !m.IsCancelled)
        {
            var join = new Button { Content = "Join", FontSize = 12, Padding = new Thickness(10, 2, 10, 2), VerticalAlignment = VerticalAlignment.Center };
            join.SetResourceReference(StyleProperty, "BubbleButton");
            join.Click += (_, _) => _join(m);
            DockPanel.SetDock(join, Dock.Right);
            top.Children.Add(join);
        }
        var subject = new TextBlock
        {
            Text = m.Subject,
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            TextDecorations = m.IsCancelled ? TextDecorations.Strikethrough : null,
        };
        top.Children.Add(subject);

        var details = new List<string> { m.IsAllDay ? "All day" : $"{m.Start:HH:mm} – {m.End:HH:mm}" };
        if (current) details.Add("now");
        if (m.Platform is { } platform) details.Add(platform);
        else if (m.Location is { } place) details.Add(place);
        if (m.IsCancelled) details.Add("cancelled");
        else if (m.Declined) details.Add("declined");
        var line = new TextBlock
        {
            Text = string.Join("  ·  ", details),
            FontSize = 11,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        line.SetResourceReference(TextBlock.ForegroundProperty, "FaintInk");

        var body = new StackPanel { Opacity = faded ? 0.55 : 1 };
        body.Children.Add(top);
        body.Children.Add(line);

        var row = new Border
        {
            Child = body,
            Padding = new Thickness(8, 5, 8, 5),
            Margin = new Thickness(0, 0, 0, 6),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(current ? 1.5 : 0),
        };
        if (current)
        {
            row.SetResourceReference(Border.BackgroundProperty, "ButtonFill");
            row.SetResourceReference(Border.BorderBrushProperty, "BubbleOutline");
        }
        return row;
    }

    private async void OnSignInClick(object sender, RoutedEventArgs e)
    {
        if (_meetings.Status == MeetingsStatus.SigningIn) _meetings.CancelSignIn();
        else await _meetings.SignInAsync();
    }

    private async void OnSignOutClick(object sender, RoutedEventArgs e)
    {
        var answer = MessageBox.Show(this,
            "Sign out of Google Calendar? Chaathan will forget the sign-in and tell Google to remove its access.",
            "Chaathan", MessageBoxButton.OKCancel, MessageBoxImage.Question);
        if (answer == MessageBoxResult.OK) await _meetings.SignOutAsync();
    }

    private async void OnRefreshClick(object sender, RoutedEventArgs e) => await _meetings.RefreshAsync();

    private void OnFolderClick(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(SettingsStore.DefaultFolder);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{SettingsStore.DefaultFolder}\"") { UseShellExecute = true });
    }
}
