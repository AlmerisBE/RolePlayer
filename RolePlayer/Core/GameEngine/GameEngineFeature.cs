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
        services.AddSingleton<IDefaultGameTemplate, DartsTemplate>();

        services.AddSingleton<IGameTemplateProvider, DefaultGameTemplateProvider>();
        services.AddSingleton<ISystemMessageTracker, SystemMessageTracker>();
        services.AddSingleton<IBetAmountParser, BetAmountParser>();
        services.AddSingleton<IGamePersistentStateService, GamePersistentStateService>();

        services.AddSingleton<IGameLibraryService, GameLibraryService>();
        services.AddSingleton<IGameSerializerService, GameSerializerService>();
        services.AddSingleton<ISessionModeCoordinator, SessionModeCoordinator>();
        services.AddSingleton<IHostDiceCoordinator, HostDiceCoordinator>();
        services.AddSingleton<ICasinoLedgerService, CasinoLedgerService>();
        services.AddSingleton<IGameSessionService, GameSessionService>();
        services.AddSingleton<ICasinoSessionService, CasinoSessionService>();
        services.AddSingleton<IChatBroadcaster, ChatBroadcaster>();
        services.AddSingleton<IGameEngineFactory, GameEngineFactory>();
        services.AddSingleton<IConditionEvaluatorService, ConditionEvaluatorService>();

        // Stateless Action Handlers registered as Singletons
        services.AddSingleton<IGameActionHandler, RegisterPlayerHandler>();
        services.AddSingleton<IGameActionHandler, ClearParticipantsHandler>();
        services.AddSingleton<IGameActionHandler, SetVariableHandler>();
        services.AddSingleton<IGameActionHandler, IncrementVariableHandler>();
        services.AddSingleton<IGameActionHandler, ClearVariablesHandler>();
        services.AddSingleton<IGameActionHandler, BroadcastScoresHandler>();
        services.AddSingleton<IGameActionHandler, EndGameIfScoreReachedHandler>();
        services.AddSingleton<IGameActionHandler, ResolveBlackjackWinnerHandler>();
        services.AddSingleton<IGameActionHandler, EvaluateMinMaxHandler>();
        services.AddSingleton<IGameActionHandler, EvaluateEqualityHandler>();
        services.AddSingleton<IGameActionHandler, EvaluateThresholdHandler>();
        services.AddSingleton<IGameActionHandler, AdvanceTurnHandler>();
        services.AddSingleton<IGameActionHandler, BroadcastMessageHandler>();
        services.AddSingleton<IGameActionHandler, AdvanceStageHandler>();
        services.AddSingleton<IGameActionHandler, StopGameHandler>();

        // Stateless Casino & Betting Action Handlers registered as Singletons
        services.AddSingleton<IGameActionHandler, PlaceBetHandler>();
        services.AddSingleton<IGameActionHandler, ClearBetsHandler>();
        services.AddSingleton<IGameActionHandler, RollHostDiceHandler>();
        services.AddSingleton<IGameActionHandler, BroadcastPayoutsHandler>();
        services.AddSingleton<IGameActionHandler, RecordPayoutHandler>();
        services.AddSingleton<IGameActionHandler, LoadPersistentVariableHandler>();
        services.AddSingleton<IGameActionHandler, SavePersistentVariableHandler>();
        services.AddSingleton<IGameActionHandler, ResolveRouletteHandler>();
        services.AddSingleton<IGameActionHandler, ResolveSlots777Handler>();
        services.AddSingleton<IGameActionHandler, Slots777LedgerHandler>();
        services.AddSingleton<IGameActionHandler, ResolveCasinoBlackjackHandler>();
        services.AddSingleton<IGameActionHandler, InitChocoboDerbyHandler>();
        services.AddSingleton<IGameActionHandler, AdvanceChocoboDerbyHandler>();
        services.AddSingleton<IGameActionHandler, ChocoboDerbyLedgerHandler>();
        services.AddSingleton<IGameActionHandler, ChocoboDerbyStandingsHandler>();
        services.AddSingleton<IGameActionHandler, ResolveDicePokerHandler>();
        services.AddSingleton<IGameActionHandler, ResolveDartsHandler>();

        // Transient per-engine execution bus and engine instance to preserve event isolation
        services.AddTransient<IGameActionExecutionService, GameActionExecutionService>();
        services.AddTransient<StateMachineEngine>();
    }
}