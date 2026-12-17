namespace RolePlayer.Tests.API.GameData.Providers;

using RolePlayer.API.GameData.Providers;
using System;
using Xunit;

public class LuminaIdleEmoteClassifierTests {
    [Theory]
    [InlineData(0u)]
    [InlineData(50u)]
    [InlineData(51u)]
    [InlineData(52u)]
    [InlineData(53u)]
    [InlineData(90u)]
    public void IsIdleEmote_ReturnsTrueForKnownStandingAndSittingPostureIdsWithoutSheetLookup(uint emoteId) {
        int readerCalls = 0;
        var classifier = new LuminaIdleEmoteClassifier((uint _, out EmoteIdleMetadata? meta) => {
            readerCalls++;
            meta = null;
            return true;
        });

        Assert.True(classifier.IsIdleEmote(emoteId));
        Assert.Equal(0, readerCalls);
    }

    [Theory]
    [InlineData(false, "", "", "", 0u, "human_sp/c_pose01_loop", true)]
    [InlineData(false, "", "", "", 0u, "normal/idle_sp02", true)]
    [InlineData(false, "", "", "", 0u, "bt_common/b_idle_sp", true)]
    [InlineData(false, "", "", "", 0u, "bt_common/b_c_pose01_loop", true)]
    [InlineData(false, "", "", "", 0u, "ornament_sp/u_c_pose01_loop", true)]
    [InlineData(false, "", "", "", 0u, "normal/s_pose03_loop", true)]
    [InlineData(false, "", "", "", 0u, "normal/j_pose02_loop", true)]
    [InlineData(true, "/sit", "/asseoir", "S'asseoir", 64050u, "normal/s_pose01_start", true)]
    [InlineData(true, "/groundsit", "/sol", "S'asseoir par terre", 64052u, "normal/j_pose01_start", true)]
    [InlineData(true, "/changepose", "/posture", "Changer de posture", 64090u, "", true)]
    [InlineData(true, "/situps", "/abdos", "Sit-ups", 64200u, "emote_sp/situps_loop", false)]
    [InlineData(true, "/lean", "/adosser", "Lean", 64210u, "emote_sp/lean_loop", false)]
    [InlineData(true, "/doze", "/sommeiller", "Doze", 64013u, "emote/doze", false)]
    [InlineData(true, "/playdead", "/mort", "Play Dead", 64220u, "emote_sp/pdead_loop", false)]
    [InlineData(true, "/twirlumbrella", "/parapluie", "Twirl Umbrella", 64300u, "ornament_sp/twirl", false)]
    [InlineData(false, "", "", "Hug", 0u, "emote/hug_low", false)]
    public void IsIdleEmote_ClassifiesStandingAndSittingIdlesAccuratelyAndMemoizesResult(
        bool hasCommand,
        string enCmd,
        string locCmd,
        string name,
        uint iconId,
        string primaryTimeline,
        bool expectedIsIdle) {

        int readerCalls = 0;
        var classifier = new LuminaIdleEmoteClassifier((uint _, out EmoteIdleMetadata? meta) => {
            readerCalls++;
            meta = new EmoteIdleMetadata(
                hasCommand,
                enCmd,
                locCmd,
                name,
                iconId,
                primaryTimeline,
                string.IsNullOrEmpty(primaryTimeline) ? Array.Empty<string>() : new[] { primaryTimeline });
            return true;
        });

        Assert.Equal(expectedIsIdle, classifier.IsIdleEmote(500u));
        Assert.Equal(expectedIsIdle, classifier.IsIdleEmote(500u));
        Assert.Equal(1, readerCalls);
    }
}