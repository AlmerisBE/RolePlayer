namespace RolePlayer.Tests.Core.GameEngine.Services;

using Dalamud.Plugin;
using NSubstitute;
using RolePlayer.Core.Configuration.Contracts;
using RolePlayer.Core.Configuration.Models;
using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using RolePlayer.Core.GameEngine.Services;
using RolePlayer.Core.Logging.Contracts;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

public class GameLibraryServiceTests : IDisposable {
    private string tempDirectory;
    private IDalamudPluginInterface mockPluginInterface;
    private ILoggerService mockLogger;
    private IGameTemplateProvider mockTemplateProvider;
    private IConfigurationService mockConfigService;

    public GameLibraryServiceTests() {
        this.tempDirectory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        Directory.CreateDirectory(this.tempDirectory);

        this.mockPluginInterface = Substitute.For<IDalamudPluginInterface>();
        this.mockPluginInterface.ConfigDirectory.Returns(new DirectoryInfo(this.tempDirectory));

        this.mockLogger = Substitute.For<ILoggerService>();

        this.mockTemplateProvider = Substitute.For<IGameTemplateProvider>();
        this.mockTemplateProvider.GetDefaultTemplates().Returns(new Dictionary<string, GameDefinition>(StringComparer.OrdinalIgnoreCase));

        this.mockConfigService = Substitute.For<IConfigurationService>();
        this.mockConfigService.GetConfig().Returns(new PluginConfiguration());
    }

    [Fact]
    public void RestoreDefaultGames_OnlyWritesMissingFiles() {
        // Arrange
        var mockTemplates = new Dictionary<string, GameDefinition> {
            { "MissingGame.json", new GameDefinition { Name = "Missing Game" } },
            { "ExistingGame.json", new GameDefinition { Name = "Existing Game" } }
        };
        this.mockTemplateProvider.GetDefaultTemplates().Returns(mockTemplates);

        var service = new GameLibraryService(this.mockPluginInterface, this.mockLogger, this.mockTemplateProvider, this.mockConfigService);

        // Pre-create the "ExistingGame.json" with custom content
        string existingPath = Path.Combine(service.LibraryDirectory, "ExistingGame.json");
        File.WriteAllText(existingPath, "custom user content");

        // Act
        service.RestoreDefaultGames();

        // Assert
        string missingPath = Path.Combine(service.LibraryDirectory, "MissingGame.json");
        Assert.True(File.Exists(missingPath)); // The missing file was successfully generated
        Assert.Equal("custom user content", File.ReadAllText(existingPath)); // The existing file was NOT overwritten
    }

    [Fact]
    public void SaveGame_CreatesValidJsonFile() {
        var service = new GameLibraryService(this.mockPluginInterface, this.mockLogger, this.mockTemplateProvider, this.mockConfigService);
        var game = new GameDefinition { Name = "Test Game" };

        service.SaveGame(game);

        string expectedPath = Path.Combine(service.LibraryDirectory, $"{game.Id}.json");
        Assert.True(File.Exists(expectedPath));
    }

    [Fact]
    public void DeleteGame_RemovesFile() {
        var service = new GameLibraryService(this.mockPluginInterface, this.mockLogger, this.mockTemplateProvider, this.mockConfigService);
        var game = new GameDefinition { Name = "Game To Delete" };

        service.SaveGame(game);
        string expectedPath = Path.Combine(service.LibraryDirectory, $"{game.Id}.json");
        Assert.True(File.Exists(expectedPath));

        service.DeleteGame(game.Id);

        Assert.False(File.Exists(expectedPath));
    }

    [Fact]
    public void DuplicateGame_CreatesCopy() {
        var service = new GameLibraryService(this.mockPluginInterface, this.mockLogger, this.mockTemplateProvider, this.mockConfigService);
        var game = new GameDefinition { Name = "Original Game" };

        service.SaveGame(game);
        service.DuplicateGame(game.Id);

        var games = service.GetAvailableGames().ToList();

        Assert.Contains(games, g => g.Name == "Original Game (Copy)");
        Assert.NotEqual(game.Id, games.First(g => g.Name == "Original Game (Copy)").Id);
    }

    [Fact]
    public void ReloadLibrary_IgnoresPersistentVariablesAndUnnamedJsonFiles() {
        var service = new GameLibraryService(this.mockPluginInterface, this.mockLogger, this.mockTemplateProvider, this.mockConfigService);
        service.SaveGame(new GameDefinition { Name = "Valid Game" });

        File.WriteAllText(
            Path.Combine(service.LibraryDirectory, "PersistentVariables.json"),
            "{\"chocobo_derby_jackpot\":\"9000\",\"chocobo_derby_house_bank\":\"1000\"}");
        File.WriteAllText(
            Path.Combine(service.LibraryDirectory, "Unnamed.json"),
            "{\"Name\":\"   \"}");

        service.ReloadLibrary();

        var games = service.GetAvailableGames().ToList();
        Assert.Single(games);
        Assert.Equal("Valid Game", games[0].Name);
    }

    public void Dispose() {
        if (Directory.Exists(this.tempDirectory)) Directory.Delete(this.tempDirectory, true);
    }
}