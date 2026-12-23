using System.Text.Json;
using Chaathan.Core;
using Xunit;

namespace Chaathan.Tests;

public sealed class SettingsPageTests
{
    private static readonly DateTime Now = new(2026, 12, 23, 14, 30, 0, DateTimeKind.Local);
    private static readonly Change C = new("pc1", Now);

    private static CommandResult Send(object message) =>
        DashboardCommands.Apply(JsonSerializer.Serialize(message), new Journal(), new DashboardSettings(), C);

    [Theory]
    [InlineData("water", true, SettingKey.Water)]
    [InlineData("calls", false, SettingKey.QuietDuringCalls)]
    [InlineData("notionAuto", true, SettingKey.NotionAuto)]
    public void A_switch_becomes_a_setting_for_the_app(string key, bool on, SettingKey expected)
    {
        var r = Send(new { type = "setting.set", key, on });
        Assert.Equal(CommandEffect.Setting, r.Effect);
        Assert.Equal(new SettingChange(expected, On: on), r.Setting);
    }

    [Fact]
    public void Every_tray_choice_is_accepted()
    {
        foreach (var minutes in SettingChoices.Intervals)
            Assert.Equal(new SettingChange(SettingKey.WaterEvery, Number: minutes), Send(new { type = "setting.set", key = "every", value = minutes }).Setting);
        foreach (var percent in SettingChoices.BatteryAlerts)
            Assert.Equal(new SettingChange(SettingKey.BatteryAlert, Number: percent), Send(new { type = "setting.set", key = "battery", value = percent }).Setting);
    }

    [Theory]
    [InlineData("{\"type\":\"setting.set\",\"key\":\"every\",\"value\":5}")] // not one of the choices
    [InlineData("{\"type\":\"setting.set\",\"key\":\"every\",\"value\":\"45\"}")] // a string, not a number
    [InlineData("{\"type\":\"setting.set\",\"key\":\"battery\",\"value\":45.5}")]
    [InlineData("{\"type\":\"setting.set\",\"key\":\"water\",\"on\":\"true\"}")]
    [InlineData("{\"type\":\"setting.set\",\"key\":\"water\"}")]
    [InlineData("{\"type\":\"setting.set\",\"key\":\"startup\",\"on\":true}")] // not on the page yet
    [InlineData("{\"type\":\"setting.set\"}")]
    [InlineData("{\"type\":\"setting.do\",\"action\":\"exit\"}")]
    [InlineData("{\"type\":\"setting.do\"}")]
    public void Anything_else_is_refused(string json)
    {
        var r = DashboardCommands.Apply(json, new Journal(), new DashboardSettings(), C);
        Assert.Equal(CommandEffect.None, r.Effect);
        Assert.Null(r.Setting);
    }

    [Theory]
    [InlineData("pause", SettingKey.Pause)]
    [InlineData("notionToken", SettingKey.NotionTokenFromClipboard)]
    [InlineData("notionForget", SettingKey.NotionForget)]
    public void A_button_becomes_an_action_for_the_app(string action, SettingKey expected)
    {
        var r = Send(new { type = "setting.do", action });
        Assert.Equal(CommandEffect.Setting, r.Effect);
        Assert.Equal(expected, r.Setting!.Key);
    }

    [Fact]
    public void A_token_in_the_message_is_ignored_the_app_reads_the_clipboard_itself()
    {
        var r = Send(new { type = "setting.do", action = "notionToken", token = "ntn_should_not_be_used_0123456789" });
        Assert.Equal(new SettingChange(SettingKey.NotionTokenFromClipboard), r.Setting);
    }

    [Fact]
    public void The_snapshot_carries_the_settings_page_as_given()
    {
        var page = new SettingsView(new RemindersSettingsView(true, 45, SettingChoices.Intervals, false, "Next: Water at 14:55",
            true, 20, SettingChoices.BatteryAlerts));
        var snap = DashboardSnapshot.Build(new DashboardInput(new Journal(), new DashboardSettings(), Now,
            new MeetingsInfo("setup", null, null, null), [], Notion: new NotionView(true, false, "Ready", Auto: true), SettingsPage: page));
        Assert.Same(page, snap.SettingsPage);
        Assert.True(snap.Notion!.Auto);
        // camelCase on the wire, as the page reads it
        var json = JsonSerializer.Serialize(snap, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Contains("\"settingsPage\":{\"reminders\":{\"water\":true,\"every\":45", json);
    }
}
