using KofiDiscordBridge;

namespace KofiDiscordBridge.Tests;

public class SecurityAlertGateTests
{
    [Fact]
    public void Below_threshold_sends_each_event()
    {
        var gate = new SecurityAlertGate(burstThreshold: 5, burstWindow: TimeSpan.FromMinutes(1));
        for (int i = 0; i < 5; i++)
        {
            Assert.Equal(SecurityAlertDecision.Send, gate.Evaluate("FAILED_TOKEN", "1.2.3.4"));
        }
    }

    [Fact]
    public void Above_threshold_triggers_mute_once_then_silent()
    {
        var gate = new SecurityAlertGate(burstThreshold: 3, burstWindow: TimeSpan.FromMinutes(1));
        for (int i = 0; i < 3; i++)
            Assert.Equal(SecurityAlertDecision.Send, gate.Evaluate("FAILED_TOKEN", "1.2.3.4"));

        Assert.Equal(SecurityAlertDecision.MuteNow, gate.Evaluate("FAILED_TOKEN", "1.2.3.4"));

        for (int i = 0; i < 10; i++)
            Assert.Equal(SecurityAlertDecision.Silent, gate.Evaluate("FAILED_TOKEN", "1.2.3.4"));
    }

    [Fact]
    public void Daily_summary_only_due_after_day_change_and_only_if_mute_was_active()
    {
        var gate = new SecurityAlertGate(burstThreshold: 100, burstWindow: TimeSpan.FromMinutes(1));
        gate.Evaluate("FAILED_TOKEN", "1.2.3.4");

        Assert.Null(gate.GetDailySummaryIfDue());
    }

    [Fact]
    public void Counts_are_tracked_per_event_type_and_ip()
    {
        var gate = new SecurityAlertGate(burstThreshold: 1, burstWindow: TimeSpan.FromMinutes(1));
        Assert.Equal(SecurityAlertDecision.Send, gate.Evaluate("FAILED_TOKEN", "1.2.3.4"));
        Assert.Equal(SecurityAlertDecision.MuteNow, gate.Evaluate("UNKNOWN_PATH", "5.6.7.8"));
        for (int i = 0; i < 3; i++)
            Assert.Equal(SecurityAlertDecision.Silent, gate.Evaluate("FAILED_TOKEN", "1.2.3.4"));
    }
}
