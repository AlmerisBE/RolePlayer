namespace RolePlayer.Core.GameEngine.Services;

using RolePlayer.Core.GameEngine.Models;
using System;
using System.Collections.Generic;
using System.Linq;

public enum CasinoRouteOutcomeKind {
    Ignored,
    GlobalCommand,
    RoutedToTable,
    Ambiguous
}

public sealed class CasinoRouteDecision {
    public CasinoRouteOutcomeKind Kind { get; init; } = CasinoRouteOutcomeKind.Ignored;
    public string GlobalCommand { get; init; } = string.Empty;
    public string GlobalArgument { get; init; } = string.Empty;
    public CasinoTableInstance? TargetTable { get; init; }
    public GameEvent? EffectiveEvent { get; init; }
    public IReadOnlyList<CasinoTableInstance> AmbiguousCandidates { get; init; } = Array.Empty<CasinoTableInstance>();
}

public class CasinoEventRouter {
    public CasinoRouteDecision Route(
        GameEvent gameEvent,
        IReadOnlyList<CasinoTableInstance> tables,
        IReadOnlyDictionary<string, Guid> playerSeatedTables,
        Guid? hostSelectedTableId = null) {

        if (gameEvent == null || tables == null) return new CasinoRouteDecision();

        var activeTables = new List<CasinoTableInstance>(tables.Count);
        for (int i = 0; i < tables.Count; i++) {
            var table = tables[i];
            if (table.Engine != null && table.Engine.IsRunning && !table.IsPaused) {
                activeTables.Add(table);
            }
        }

        if (gameEvent is ChatGameEvent chatEvent) {
            // 0. Global Casino Commands (intercepted before any table)
            string cmd = chatEvent.Command;
            if (cmd.Equals("!tables", StringComparison.OrdinalIgnoreCase) ||
                cmd.Equals("!join", StringComparison.OrdinalIgnoreCase) ||
                cmd.Equals("!leave", StringComparison.OrdinalIgnoreCase) ||
                cmd.Equals("!balance", StringComparison.OrdinalIgnoreCase) ||
                cmd.Equals("!cashout", StringComparison.OrdinalIgnoreCase) ||
                cmd.Equals("!help", StringComparison.OrdinalIgnoreCase)) {

                return new CasinoRouteDecision {
                    Kind = CasinoRouteOutcomeKind.GlobalCommand,
                    GlobalCommand = cmd.ToLowerInvariant(),
                    GlobalArgument = chatEvent.GetArgument(1),
                    EffectiveEvent = chatEvent
                };
            }

            if (activeTables.Count == 0) return new CasinoRouteDecision();

            // Priority 1: Explicit !<alias> prefix (e.g. "!derby bet 10k 2" -> "!bet 10k 2")
            if (cmd.Length > 1 && cmd[0] == '!') {
                string candidateAlias = cmd.Substring(1);
                var prefixedTable = FindTableByAlias(activeTables, candidateAlias);
                if (prefixedTable != null) {
                    if (string.IsNullOrWhiteSpace(chatEvent.RawArguments)) {
                        return new CasinoRouteDecision {
                            Kind = CasinoRouteOutcomeKind.GlobalCommand,
                            GlobalCommand = "!help",
                            GlobalArgument = prefixedTable.Alias,
                            EffectiveEvent = chatEvent
                        };
                    }

                    string rewrittenMessage = RewritePrefixedCommand(chatEvent.RawArguments);
                    var rewrittenEvent = new ChatGameEvent {
                        Sender = chatEvent.Sender,
                        Channel = chatEvent.Channel,
                        Message = rewrittenMessage,
                        IsLocalPlayer = chatEvent.IsLocalPlayer
                    };

                    return new CasinoRouteDecision {
                        Kind = CasinoRouteOutcomeKind.RoutedToTable,
                        TargetTable = prefixedTable,
                        EffectiveEvent = rewrittenEvent
                    };
                }
            }
        }

        if (activeTables.Count == 0) return new CasinoRouteDecision();

        // Priority 2: Active seated table for this player (or selected table for manual host dice)
        if (gameEvent is DiceRollGameEvent dice && dice.IsLocalPlayer) {
            if (hostSelectedTableId.HasValue) {
                var selected = activeTables.FirstOrDefault(t => t.TableId == hostSelectedTableId.Value);
                if (selected != null && selected.Engine!.CanHandleEvent(gameEvent)) {
                    return new CasinoRouteDecision {
                        Kind = CasinoRouteOutcomeKind.RoutedToTable,
                        TargetTable = selected,
                        EffectiveEvent = gameEvent
                    };
                }
            }
        }
        else if (!string.IsNullOrWhiteSpace(gameEvent.Sender) &&
                 playerSeatedTables.TryGetValue(gameEvent.Sender, out Guid seatedTableId)) {

            var seatedTable = activeTables.FirstOrDefault(t => t.TableId == seatedTableId);
            if (seatedTable != null) {
                return new CasinoRouteDecision {
                    Kind = CasinoRouteOutcomeKind.RoutedToTable,
                    TargetTable = seatedTable,
                    EffectiveEvent = gameEvent
                };
            }
        }

        // Priority 3: Unique fallback — if exactly one active table can handle this event
        var matchingTables = new List<CasinoTableInstance>();
        for (int i = 0; i < activeTables.Count; i++) {
            var table = activeTables[i];
            if (table.Engine!.CanHandleEvent(gameEvent)) matchingTables.Add(table);
        }

        if (matchingTables.Count == 1) {
            return new CasinoRouteDecision {
                Kind = CasinoRouteOutcomeKind.RoutedToTable,
                TargetTable = matchingTables[0],
                EffectiveEvent = gameEvent
            };
        }

        if (matchingTables.Count > 1) {
            return new CasinoRouteDecision {
                Kind = CasinoRouteOutcomeKind.Ambiguous,
                EffectiveEvent = gameEvent,
                AmbiguousCandidates = matchingTables
            };
        }

        return new CasinoRouteDecision();
    }

    public static string BuildExampleCommand(CasinoTableInstance table, GameMessageLanguage language = GameMessageLanguage.English) {
        string alias = table.Alias;
        string gameName = table.Game.Name;
        if (gameName.Contains("Roulette", StringComparison.OrdinalIgnoreCase))
            return GameMessageCatalog.Format(language, "casino_ex_roulette", alias);
        if (gameName.Contains("Derby", StringComparison.OrdinalIgnoreCase))
            return GameMessageCatalog.Format(language, "casino_ex_derby", alias);
        if (gameName.Contains("Slot", StringComparison.OrdinalIgnoreCase))
            return GameMessageCatalog.Format(language, "casino_ex_slots", alias);
        if (gameName.Contains("Dart", StringComparison.OrdinalIgnoreCase))
            return GameMessageCatalog.Format(language, "casino_ex_darts", alias);
        return GameMessageCatalog.Format(language, "casino_ex_default", alias);
    }

    public static string BuildTablesListMessage(IReadOnlyList<CasinoTableInstance> tables, GameMessageLanguage language = GameMessageLanguage.English) {
        var active = tables.Where(t => t.Engine != null && t.Engine.IsRunning).ToList();
        if (active.Count == 0) {
            return GameMessageCatalog.Format(language, "casino_no_tables_open");
        }

        var lines = new List<string>(active.Count + 1) {
            GameMessageCatalog.Format(language, "casino_tables_header", active.Count)
        };

        foreach (var table in active) {
            string stateLabel = table.IsPaused
                ? GameMessageCatalog.Format(language, "casino_table_paused")
                : (string.IsNullOrWhiteSpace(table.Engine!.CurrentStageName)
                    ? GameMessageCatalog.Format(language, "casino_table_running")
                    : table.Engine!.CurrentStageName);
            string example = BuildExampleCommand(table, language);
            lines.Add($"• {table.Game.Name} (!{table.Alias}) [{stateLabel}] — {example}");
        }

        return string.Join("\n", lines);
    }

    public static string BuildAmbiguityHelpMessage(GameEvent gameEvent, IReadOnlyList<CasinoTableInstance> candidates, GameMessageLanguage language = GameMessageLanguage.English) {
        var examples = new List<string>(candidates.Count);
        for (int i = 0; i < candidates.Count; i++) {
            var table = candidates[i];
            if (gameEvent is ChatGameEvent chat && chat.Command.StartsWith('!')) {
                string bareCmd = chat.Command.TrimStart('!');
                examples.Add($"!{table.Alias} {bareCmd} ...");
            }
            else {
                examples.Add($"!join {table.Alias}");
            }
        }

        return GameMessageCatalog.Format(language, "casino_ambiguity_help", string.Join(" | ", examples));
    }

    private static CasinoTableInstance? FindTableByAlias(List<CasinoTableInstance> tables, string alias) {
        for (int i = 0; i < tables.Count; i++) {
            if (tables[i].Alias.Equals(alias, StringComparison.OrdinalIgnoreCase)) return tables[i];
        }
        return null;
    }

    private static string RewritePrefixedCommand(string rawArguments) {
        string trimmed = rawArguments.Trim();
        if (trimmed.StartsWith('!')) return trimmed;
        return $"!{trimmed}";
    }
}
