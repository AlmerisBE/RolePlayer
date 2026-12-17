namespace RolePlayer.Core.GameEngine;

using Microsoft.Extensions.DependencyInjection;
using RolePlayer.Core.Framework;
using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Engines;
using RolePlayer.Core.GameEngine.Services;
using RolePlayer.Core.GameEngine.Services.Handlers;
using RolePlayer.Core.GameEngine.Templates;

public class GameEngineFeature : IFeatureModule {
    public void RegisterServices(IServiceCollection services) {
        services.AddSingleton<IDefaultGameTemplate, DeathRollTemplate>();
        services.AddSingleton<IDefaultGameTemplate, RiddlesTemplate>();
        services.AddSingleton<IDefaultGameTemplate, TruthOrDareTemplate>();
        services.AddSingleton<IDefaultGameTemplate, BlackjackTemplate>();
        services.AddSingleton<IDefaultGameTemplate, NaughtyGamesTemplate>();
        services.AddSingleton<IDefaultGameTemplate, EorzeanRouletteTemplate>();
        services.AddSingleton<IDefaultGameTemplate, EmoteSlotsTemplate>();
        services.AddSingleton<IDefaultGameTemplate, CasinoBlackjackTemplate>();
        services.AddSingleton<IDefaultGameTemplate, ChocoboDerbyTemplate>();
        services.AddSingleton<IDefaultGameTemplate, DicePokerTemplate>();

        services.AddSingleton<IGameTemplateProvider, DefaultGameTemplateProvider>();
        services.AddSingleton<ISystemMessageTracker, SystemMessageTracker>();
        services.AddSingleton<IBetAmountParser, BetAmountParser>();
        services.AddSingleton<IGamePersistentStateService, GamePersistentStateService>();

        services.AddSingleton<IGameLibraryService, GameLibraryService>();
        services.AddSingleton<IGameSerializerService, GameSerializerService>();
        services.AddSingleton<IGameSessionService, GameSessionService>();
        services.AddSingleton<IChatBroadcaster, ChatBroadcaster>();
        services.AddSingleton<IGameEngineFactory, GameEngineFactory>();
        services.AddSingleton<IConditionEvaluatorService, ConditionEvaluatorService>();

        // Action Handlers (Strategy Pattern)
        services.AddTransient<IGameActionHandler, RegisterPlayerHandler>();
        services.AddTransient<IGameActionHandler, ClearParticipantsHandler>();
        services.AddTransient<IGameActionHandler, SetVariableHandler>();
        services.AddTransient<IGameActionHandler, IncrementVariableHandler>();
        services.AddTransient<IGameActionHandler, ClearVariablesHandler>();
        services.AddTransient<IGameActionHandler, BroadcastScoresHandler>();
        services.AddTransient<IGameActionHandler, EndGameIfScoreReachedHandler>();
        services.AddTransient<IGameActionHandler, ResolveBlackjackWinnerHandler>();
        services.AddTransient<IGameActionHandler, EvaluateMinMaxHandler>();
        services.AddTransient<IGameActionHandler, EvaluateEqualityHandler>();
        services.AddTransient<IGameActionHandler, EvaluateThresholdHandler>();
        services.AddTransient<IGameActionHandler, AdvanceTurnHandler>();
        services.AddTransient<IGameActionHandler, BroadcastMessageHandler>();
        services.AddTransient<IGameActionHandler, AdvanceStageHandler>();
        services.AddTransient<IGameActionHandler, StopGameHandler>();

        // Roulette & Emote Slots Handlers
        services.AddTransient<IGameActionHandler, ResolveRouletteHandler>();
        services.AddTransient<IGameActionHandler, ResolveSlots777Handler>();

        // Casino Blackjack & Chocobo Derby Handlers
        services.AddTransient<IGameActionHandler, ResolveCasinoBlackjackHandler>();
        services.AddTransient<IGameActionHandler, InitChocoboDerbyHandler>();
        services.AddTransient<IGameActionHandler, AdvanceChocoboDerbyHandler>();

        services.AddTransient<IGameActionHandler, ResolveDicePokerHandler>();

        // Casino & Betting Action Handlers
        services.AddTransient<IGameActionHandler, PlaceBetHandler>();
        services.AddTransient<IGameActionHandler, ClearBetsHandler>();
        services.AddTransient<IGameActionHandler, RollHostDiceHandler>();
        services.AddTransient<IGameActionHandler, BroadcastPayoutsHandler>();
        services.AddTransient<IGameActionHandler, LoadPersistentVariableHandler>();
        services.AddTransient<IGameActionHandler, SavePersistentVariableHandler>();

        services.AddTransient<IGameActionExecutionService, GameActionExecutionService>();
        services.AddTransient<StateMachineEngine>();
    }
}