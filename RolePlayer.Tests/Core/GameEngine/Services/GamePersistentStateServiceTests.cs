namespace RolePlayer.Tests.Core.GameEngine.Services;

using Dalamud.Plugin;
using NSubstitute;
using RolePlayer.Core.GameEngine.Services;
using RolePlayer.Core.Logging.Contracts;
using System;
using System.IO;
using Xunit;

public class GamePersistentStateServiceTests {
    [Fact]
    public void SetValue_PerformsAtomicWriteWithoutResidualTempFileAndSkipsDuplicateWrites() {
        string tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try {
            var pluginInterface = Substitute.For<IDalamudPluginInterface>();
            pluginInterface.ConfigDirectory.Returns(new DirectoryInfo(tempDir));
            var logger = Substitute.For<ILoggerService>();

            var service = new GamePersistentStateService(pluginInterface, logger);
            service.SetValue("emote_slots_777_jackpot", "350000");

            string targetFile = Path.Combine(tempDir, "Games", "PersistentVariables.json");
            string tempFile = $"{targetFile}.tmp";

            Assert.True(File.Exists(targetFile));
            Assert.False(File.Exists(tempFile));
            Assert.Equal(350_000L, service.GetLongOrDefault("EMOTE_SLOTS_777_JACKPOT", 0L));

            // Backdate timestamp and verify duplicate value write is skipped
            DateTime backdatedUtc = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(targetFile, backdatedUtc);

            service.SetValue("emote_slots_777_jackpot", "350000");
            Assert.Equal(backdatedUtc, File.GetLastWriteTimeUtc(targetFile));

            // Distinct value updates the persisted file
            service.SetValue("emote_slots_777_jackpot", "400000");
            Assert.NotEqual(backdatedUtc, File.GetLastWriteTimeUtc(targetFile));
        }
        finally {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void TryGetValue_RecoversStateFromTemporaryFileIfPrimaryFileWasMissingAfterCrash() {
        string tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        string gamesDir = Path.Combine(tempDir, "Games");
        Directory.CreateDirectory(gamesDir);

        try {
            string targetFile = Path.Combine(gamesDir, "PersistentVariables.json");
            string tempFile = $"{targetFile}.tmp";
            File.WriteAllText(tempFile, "{ \"recovered_jackpot\": \"777000\" }");

            var pluginInterface = Substitute.For<IDalamudPluginInterface>();
            pluginInterface.ConfigDirectory.Returns(new DirectoryInfo(tempDir));
            var logger = Substitute.For<ILoggerService>();

            var service = new GamePersistentStateService(pluginInterface, logger);

            Assert.Equal(777_000L, service.GetLongOrDefault("recovered_jackpot", 0L));
            Assert.True(File.Exists(targetFile));
            Assert.False(File.Exists(tempFile));
        }
        finally {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }
}