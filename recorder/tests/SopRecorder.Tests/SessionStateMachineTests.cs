using SopRecorder.Core.Session;

namespace SopRecorder.Tests;

public class SessionStateMachineTests
{
    public static IEnumerable<object[]> Transitions()
    {
        yield return Row(SessionPhase.Idle, SessionCommand.Record, true, SessionPhase.Recording);
        yield return Row(SessionPhase.Idle, SessionCommand.Pause, false, SessionPhase.Idle);
        yield return Row(SessionPhase.Idle, SessionCommand.Resume, false, SessionPhase.Idle);
        yield return Row(SessionPhase.Idle, SessionCommand.Stop, false, SessionPhase.Idle);
        yield return Row(SessionPhase.Recording, SessionCommand.Record, false, SessionPhase.Recording);
        yield return Row(SessionPhase.Recording, SessionCommand.Pause, true, SessionPhase.Paused);
        yield return Row(SessionPhase.Recording, SessionCommand.Resume, false, SessionPhase.Recording);
        yield return Row(SessionPhase.Recording, SessionCommand.Stop, true, SessionPhase.Idle);
        yield return Row(SessionPhase.Paused, SessionCommand.Record, false, SessionPhase.Paused);
        yield return Row(SessionPhase.Paused, SessionCommand.Pause, false, SessionPhase.Paused);
        yield return Row(SessionPhase.Paused, SessionCommand.Resume, true, SessionPhase.Recording);
        yield return Row(SessionPhase.Paused, SessionCommand.Stop, true, SessionPhase.Idle);
    }

    [Theory(DisplayName = "Session state transitions")]
    [MemberData(nameof(Transitions))]
    public void Session_state_transitions(SessionPhase from, SessionCommand command, bool allowed, SessionPhase to)
    {
        var ok = SessionStateMachine.TryTransition(from, command, out var next);
        Assert.Equal(allowed, ok);

        if (allowed)
        {
            Assert.Equal(to, next);
            Assert.Equal(to, SessionStateMachine.Transition(from, command));
            return;
        }

        Assert.Equal(from, next);
        var error = Assert.Throws<InvalidOperationException>(() => SessionStateMachine.Transition(from, command));
        Assert.Contains(command.ToString(), error.Message);
        Assert.Contains(from.ToString(), error.Message);
    }

    [Fact(DisplayName = "Unknown session command is rejected")]
    public void Unknown_command_is_rejected()
    {
        Assert.False(SessionStateMachine.TryTransition(SessionPhase.Idle, (SessionCommand)99, out var next));
        Assert.Equal(SessionPhase.Idle, next);
        Assert.Throws<InvalidOperationException>(() => SessionStateMachine.Transition(SessionPhase.Recording, (SessionCommand)99));
    }

    [Fact(DisplayName = "Badge, tray icon, and menu follow the session phase")]
    public void Badge_tray_icon_and_menu_follow_the_phase()
    {
        Assert.Null(SessionStateMachine.BadgeText(SessionPhase.Idle));
        Assert.Equal("● Recording", SessionStateMachine.BadgeText(SessionPhase.Recording));
        Assert.Equal("Paused", SessionStateMachine.BadgeText(SessionPhase.Paused));
        Assert.Equal("Paused (blocked app)", SessionStateMachine.BadgeText(SessionPhase.Recording, blockedApp: true));
        Assert.Equal("● Recording", SessionStateMachine.BadgeText(SessionPhase.Recording, blockedApp: false));
        Assert.Equal("Paused", SessionStateMachine.BadgeText(SessionPhase.Paused, blockedApp: true));
        Assert.Null(SessionStateMachine.BadgeText(SessionPhase.Idle, blockedApp: true));

        Assert.False(SessionStateMachine.UsesRecordingTrayIcon(SessionPhase.Idle));
        Assert.True(SessionStateMachine.UsesRecordingTrayIcon(SessionPhase.Recording));
        Assert.True(SessionStateMachine.UsesRecordingTrayIcon(SessionPhase.Paused));

        var idle = SessionStateMachine.Menu(SessionPhase.Idle);
        Assert.True(idle.RecordEnabled);
        Assert.False(idle.PauseResumeEnabled);
        Assert.Equal("Pause", idle.PauseResumeLabel);
        Assert.False(idle.StopEnabled);

        var recording = SessionStateMachine.Menu(SessionPhase.Recording);
        Assert.False(recording.RecordEnabled);
        Assert.True(recording.PauseResumeEnabled);
        Assert.Equal("Pause", recording.PauseResumeLabel);
        Assert.True(recording.StopEnabled);

        var paused = SessionStateMachine.Menu(SessionPhase.Paused);
        Assert.False(paused.RecordEnabled);
        Assert.True(paused.PauseResumeEnabled);
        Assert.Equal("Resume", paused.PauseResumeLabel);
        Assert.True(paused.StopEnabled);
    }

    [Fact(DisplayName = "Record/stop and pause/resume hotkey commands")]
    public void Hotkey_toggles_map_to_commands()
    {
        Assert.Equal(SessionCommand.Record, SessionStateMachine.RecordStopToggle(SessionPhase.Idle));
        Assert.Equal(SessionCommand.Stop, SessionStateMachine.RecordStopToggle(SessionPhase.Recording));
        Assert.Equal(SessionCommand.Stop, SessionStateMachine.RecordStopToggle(SessionPhase.Paused));

        Assert.Null(SessionStateMachine.PauseResumeToggle(SessionPhase.Idle));
        Assert.Equal(SessionCommand.Pause, SessionStateMachine.PauseResumeToggle(SessionPhase.Recording));
        Assert.Equal(SessionCommand.Resume, SessionStateMachine.PauseResumeToggle(SessionPhase.Paused));
    }

    private static object[] Row(SessionPhase from, SessionCommand command, bool allowed, SessionPhase to) =>
        new object[] { from, command, allowed, to };
}
