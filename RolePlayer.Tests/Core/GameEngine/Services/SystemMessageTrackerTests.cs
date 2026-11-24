namespace RolePlayer.Tests.Core.GameEngine.Services;

using RolePlayer.Core.GameEngine.Services;
using Xunit;

public class SystemMessageTrackerTests {
    [Fact]
    public void IsSystemMessage_ShouldReturnTrue_WhenMessageWasTracked() {
        var tracker = new SystemMessageTracker();
        tracker.TrackMessage("Registration is open!");

        Assert.True(tracker.IsSystemMessage("Registration is open!"));
        Assert.True(tracker.IsSystemMessage("  registration is open!  "));
    }

    [Fact]
    public void IsSystemMessage_ShouldReturnFalse_WhenMessageWasNotTracked() {
        var tracker = new SystemMessageTracker();
        tracker.TrackMessage("Registration is open!");

        Assert.False(tracker.IsSystemMessage("!join"));
        Assert.False(tracker.IsSystemMessage(string.Empty));
    }

    [Fact]
    public void TrackMessage_ShouldEvictOldestMessages_WhenLimitExceeded() {
        var tracker = new SystemMessageTracker();

        for (int i = 1; i <= 55; i++) tracker.TrackMessage($"Message {i}");

        Assert.False(tracker.IsSystemMessage("Message 1"));
        Assert.False(tracker.IsSystemMessage("Message 5"));
        Assert.True(tracker.IsSystemMessage("Message 6"));
        Assert.True(tracker.IsSystemMessage("Message 55"));
    }
}