namespace Chaathan.Core;

/// <summary>
/// Tells from the apps using the microphone whether you are on a call: Teams, Google Meet (in a
/// browser), Zoom and the like. While you are, Chaathan waits, so he never walks across a call or
/// a shared screen.
/// </summary>
public static class Calls
{
    // Process names, without ".exe". Browsers are here for Google Meet and other web calls; a
    // browser only holds the microphone while a page is using it.
    private static readonly Dictionary<string, string> Apps = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ms-teams"] = "Teams",
        ["Teams"] = "Teams",
        ["chrome"] = "a browser call",
        ["msedge"] = "a browser call",
        ["firefox"] = "a browser call",
        ["brave"] = "a browser call",
        ["opera"] = "a browser call",
        ["vivaldi"] = "a browser call",
        ["arc"] = "a browser call",
        // Apps such as the new Teams and Outlook run their calls in a WebView2 helper.
        ["msedgewebview2"] = "a call",
        ["Zoom"] = "Zoom",
        ["slack"] = "Slack",
        ["CiscoCollabHost"] = "Webex",
        ["webex"] = "Webex",
        ["atmgr"] = "Webex",
        ["Skype"] = "Skype",
        ["Discord"] = "Discord",
        ["WhatsApp"] = "WhatsApp",
        ["WhatsApp.Root"] = "WhatsApp",
        ["Telegram"] = "Telegram",
        ["Signal"] = "Signal",
    };

    /// <summary>The call app among the microphone's users, for the menu and the log; null when
    /// none of them is one.</summary>
    /// <param name="microphoneUsers">Process names, with or without ".exe".</param>
    public static string? Find(IEnumerable<string> microphoneUsers)
    {
        foreach (var user in microphoneUsers)
        {
            var name = user.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? user[..^4] : user;
            if (Apps.TryGetValue(name, out var app)) return app;
        }
        return null;
    }
}
