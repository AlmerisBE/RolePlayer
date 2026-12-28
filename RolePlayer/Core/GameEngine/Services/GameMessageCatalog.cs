namespace RolePlayer.Core.GameEngine.Services;

using RolePlayer.Core.GameEngine.Models;
using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>
/// Centralized, zero-I/O localized chat message catalog for GameEngine & Casino player-facing messages.
/// Decouples chat output language from the host's UI language.
/// </summary>
public static class GameMessageCatalog {
    public static string Format(GameMessageLanguage language, string key, params object[] args) {
        string template = GetTemplate(language, key);
        if (args == null || args.Length == 0) return template;

        try {
            return string.Format(CultureInfo.InvariantCulture, template, args);
        }
        catch (FormatException) {
            return template;
        }
    }

    private static string GetTemplate(GameMessageLanguage language, string key) {
        if (Catalog.TryGetValue(key, out var entry)) {
            return language switch {
                GameMessageLanguage.French => entry.Fr,
                GameMessageLanguage.German => entry.De,
                GameMessageLanguage.Japanese => entry.Ja,
                _ => entry.En
            };
        }
        return key;
    }

    private readonly record struct LocalizedEntry(string En, string Fr, string De, string Ja);

    private static readonly Dictionary<string, LocalizedEntry> Catalog = new(StringComparer.OrdinalIgnoreCase) {
        // --- Casino Global Messages ---
        ["casino_no_tables_open"] = new(
            "[Casino] No table is currently open.",
            "[Casino] Aucune table n'est actuellement ouverte.",
            "[Casino] Derzeit ist kein Tisch geöffnet.",
            "[Casino] 現在開いているテーブルはありません。"
        ),
        ["casino_tables_header"] = new(
            "[Casino] Open tables ({0}):",
            "[Casino] Tables ouvertes ({0}) :",
            "[Casino] Geöffnete Tische ({0}):",
            "[Casino] 開いているテーブル ({0}):"
        ),
        ["casino_table_paused"] = new("Paused", "En pause", "Pausiert", "一時停止"),
        ["casino_table_running"] = new("Running", "En cours", "Läuft", "進行中"),
        ["casino_table_not_found"] = new(
            "[Casino] Table not found. Open tables: {0}",
            "[Casino] Table introuvable. Tables ouvertes : {0}",
            "[Casino] Tisch nicht gefunden. Geöffnete Tische: {0}",
            "[Casino] テーブルが見つかりません。開いているテーブル: {0}"
        ),
        ["casino_seated_at_table"] = new(
            "[Casino] You are seated at {0} (!{1}). Commands: {2} (or !help)",
            "[Casino] Vous êtes assis à la table {0} (!{1}). Commandes : {2} (ou !help)",
            "[Casino] Du sitzt am Tisch {0} (!{1}). Befehle: {2} (oder !help)",
            "[Casino] {0} (!{1}) に着席しました。コマンド: {2} (または !help)"
        ),
        ["casino_left_table"] = new(
            "[Casino] You left table !{0}.{1}",
            "[Casino] Vous avez quitté la table !{0}.{1}",
            "[Casino] Du hast den Tisch !{0} verlassen.{1}",
            "[Casino] テーブル !{0} から離席しました。{1}"
        ),
        ["casino_not_seated"] = new(
            "[Casino] You are not seated at any table.{0}",
            "[Casino] Vous n'êtes assis à aucune table.{0}",
            "[Casino] Du sitzt an keinem Tisch.{0}",
            "[Casino] どのテーブルにも着席していません。{0}"
        ),
        ["casino_balance_hint"] = new(
            " Remember to check !balance or !cashout before leaving.",
            " Pensez à vérifier !balance ou !cashout avant de partir.",
            " Vergiss nicht, vor dem Gehen !balance oder !cashout zu prüfen.",
            " 退出前に !balance または !cashout をご確認ください。"
        ),
        ["casino_ambiguity_help"] = new(
            "[Casino] Multiple tables accept this action. Sit down with !join <alias> or prefix the table: {0}",
            "[Casino] Plusieurs tables acceptent cette action. Asseyez-vous avec !join <alias> ou précisez la table : {0}",
            "[Casino] Mehrere Tische akzeptieren diese Aktion. Setz dich mit !join <alias> oder gib den Tisch an: {0}",
            "[Casino] 複数のテーブルがこの操作を受け付けています。!join <alias> で着席するか、テーブルを指定してください: {0}"
        ),
        ["casino_global_help"] = new(
            "[Casino] Commands: !tables (list open tables) | !join <alias> (sit at a table) | !leave (stand up) | !balance (check balance) | !cashout (request payout) | !help <alias> (rules for a game).",
            "[Casino] Commandes : !tables (tables ouvertes) | !join <alias> (s'asseoir) | !leave (quitter sa table) | !balance (solde) | !cashout (demander un règlement) | !help <alias> (règles d'un jeu).",
            "[Casino] Befehle: !tables (offene Tische) | !join <alias> (setzen) | !leave (aufstehen) | !balance (Kontostand) | !cashout (Auszahlung anfordern) | !help <alias> (Spielregeln).",
            "[Casino] コマンド: !tables (テーブル一覧) | !join <alias> (着席) | !leave (離席) | !balance (残高確認) | !cashout (精算申請) | !help <alias> (ルール確認)。"
        ),
        ["casino_help_table_footer"] = new(
            " (!join {0} to sit | !help casino for global commands)",
            " (!join {0} pour s'asseoir | !help casino pour l'aide générale)",
            " (!join {0} zum Hinsetzen | !help casino für allgemeine Befehle)",
            " (!join {0} で着席 | !help casino で全体ヘルプ)"
        ),
        ["casino_ad_default_intro"] = new(
            "[Casino] Tables are open!",
            "[Casino] Les tables sont ouvertes !",
            "[Casino] Die Tische sind geöffnet!",
            "[Casino] カジノのテーブルがオープンしました！"
        ),
        ["casino_ad_footer"] = new(
            "Type !tables or !help <game> to play!",
            "Tapez !tables ou !help <jeu> pour jouer !",
            "Tippe !tables oder !help <Spiel> zum Mitspielen!",
            "!tables または !help <ゲーム名> で参加できます！"
        ),

        // --- Casino Example Commands ---
        ["casino_ex_roulette"] = new(
            "!join {0} or !{0} bet <amount> <red|black|0-36>",
            "!join {0} ou !{0} bet <montant> <rouge|noir|0-36>",
            "!join {0} oder !{0} bet <Betrag> <red|black|0-36>",
            "!join {0} または !{0} bet <金額> <red|black|0-36>"
        ),
        ["casino_ex_derby"] = new(
            "!join {0} or !{0} bet <amount> <1-4>",
            "!join {0} ou !{0} bet <montant> <1-4>",
            "!join {0} oder !{0} bet <Betrag> <1-4>",
            "!join {0} または !{0} bet <金額> <1-4>"
        ),
        ["casino_ex_slots"] = new(
            "!join {0} then /poke or !{0} bet <amount>",
            "!join {0} puis /poke ou !{0} bet <montant>",
            "!join {0} dann /poke oder !{0} bet <Betrag>",
            "!join {0} のあと /poke または !{0} bet <金額>"
        ),
        ["casino_ex_darts"] = new(
            "!join {0} then !play, !aim <target> (e.g. T20, D16, 20, BULL) & /random 100",
            "!join {0} puis !play, !aim <cible> (ex. T20, D16, 20, BULL) & /random 100",
            "!join {0} dann !play, !aim <Ziel> (z.B. T20, D16, 20, BULL) & /random 100",
            "!join {0} のあと !play、!aim <狙い> (例: T20, D16, 20, BULL) と /random 100"
        ),
        ["casino_ex_default"] = new(
            "!join {0} or !{0} bet <amount>",
            "!join {0} ou !{0} bet <montant>",
            "!join {0} oder !{0} bet <Betrag>",
            "!join {0} または !{0} bet <金額>"
        ),

        // --- Darts X01 Messages ---
        ["darts_mode_straight"] = new("Straight Out", "Straight Out", "Straight Out", "ストレートアウト"),
        ["darts_mode_double"] = new("Double Out (Purist)", "Double Out (Puriste)", "Double Out (Purist)", "ダブルアウト (公式)"),

        ["darts_registration_open_free"] = new(
            "{0} Registration open! Mode: {1} ({2}), first to {3} leg(s). Type !play to join (or !help for targets & rules).",
            "{0} Inscriptions ouvertes ! Mode : {1} ({2}), premier à {3} manche(s). Tapez !play pour participer (ou !help pour les cibles et règles).",
            "{0} Anmeldung offen! Modus: {1} ({2}), zuerst auf {3} Leg(s). Tippe !play zum Beitreten (oder !help für Ziele & Regeln).",
            "{0} エントリー受付中！モード: {1} ({2})、{3} レグ先取。!play で参加 (!help で狙い方とルール確認)。"
        ),
        ["darts_registration_open_buyin"] = new(
            "{0} Tournament registration open! Mode: {1} ({2}), first to {3} leg(s). Buy-in: {4}g (bank fee {5}%). Type !play to join!",
            "{0} Tournoi ouvert ! Mode : {1} ({2}), premier à {3} manche(s). Mise de départ : {4}g (commission {5} %). Tapez !play pour participer !",
            "{0} Turnier-Anmeldung offen! Modus: {1} ({2}), zuerst auf {3} Leg(s). Startgeld: {4}g (Gebühr {5}%). Tippe !play zum Beitreten!",
            "{0} トーナメント受付中！モード: {1} ({2})、{3} レグ先取。参加費: {4}g (手数料 {5}%)。!play で参加！"
        ),
        ["darts_registered_free"] = new(
            "{0} {1} joined the darts game! ({2} player(s) ready)",
            "{0} {1} rejoint la partie de fléchettes ! ({2} joueur(s) inscrit(s))",
            "{0} {1} tritt dem Dartspiel bei! ({2} Spieler bereit)",
            "{0} {1} がダーツに参加しました！(計 {2} 人)"
        ),
        ["darts_registered_buyin"] = new(
            "{0} {1} entered the tournament ({2}g)! Players: {3} | Pot: {4}g | Winner prize: {5}g.",
            "{0} {1} s'inscrit au tournoi ({2}g) ! Joueurs : {3} | Cagnotte : {4}g | Prix vainqueur : {5}g.",
            "{0} {1} nimmt am Turnier teil ({2}g)! Spieler: {3} | Pot: {4}g | Siegerpreis: {5}g.",
            "{0} {1} がトーナメントに参加 ({2}g)！参加者: {3} | 総額: {4}g | 優勝賞金: {5}g。"
        ),
        ["darts_already_registered"] = new(
            "{0} You are already registered for this game.",
            "{0} Vous êtes déjà inscrit(e) à cette partie.",
            "{0} Du bist bereits für dieses Spiel angemeldet.",
            "{0} すでにこの試合に参加登録されています。"
        ),
        ["darts_unregistered"] = new(
            "{0} {1} left the registration list.",
            "{0} {1} s'est désinscrit(e) de la partie.",
            "{0} {1} hat sich vom Spiel abgemeldet.",
            "{0} {1} が参加登録を取り消しました。"
        ),
        ["darts_turn_start"] = new(
            "{0} {1}'s turn — Remaining: {2} (auto-aim: {3}). Roll /random 100 or set target with !aim <target> (examples: T20, D16, S20 or 20, 25, BULL, or '13 triple').",
            "{0} Tour de {1} — Reste : {2} (visée auto : {3}). Lancez /random 100 ou visez avec !aim <cible> (ex. T20, D16, S20 ou 20, 25, BULL, ou « 13 triple »).",
            "{0} {1} ist am Zug — Rest: {2} (Auto-Ziel: {3}). Würfle /random 100 oder ziele mit !aim <Ziel> (z.B. T20, D16, S20 oder 20, 25, BULL, oder '13 triple').",
            "{0} {1} の番 — 残り: {2} (自動狙い: {3})。/random 100 を振るか !aim <狙い> (例: T20, D16, S20/20, 25, BULL, '13 triple') で指定してください。"
        ),
        ["darts_not_your_turn"] = new(
            "{0} It is currently {1}'s turn.",
            "{0} C'est actuellement au tour de {1}.",
            "{0} Derzeit ist {1} am Zug.",
            "{0} 現在は {1} の番です。"
        ),
        ["darts_aim_confirmed"] = new(
            "{0} Target locked for your next dart: {1}. Roll /random 100!",
            "{0} Cible verrouillée pour votre prochaine fléchette : {1}. Lancez /random 100 !",
            "{0} Ziel für den nächsten Dart gesetzt: {1}. Würfle /random 100!",
            "{0} 次のダーツの狙いを {1} に設定しました。/random 100 を振ってください！"
        ),
        ["darts_aim_auto"] = new(
            "{0} Aim reset to automatic (next auto target: {1}). Roll /random 100!",
            "{0} Visée remise en mode automatique (prochaine cible auto : {1}). Lancez /random 100 !",
            "{0} Zielen auf Automatik zurückgesetzt (nächstes Auto-Ziel: {1}). Würfle /random 100!",
            "{0} 自動狙いに戻しました (次の自動目標: {1})。/random 100 を振ってください！"
        ),
        ["darts_aim_invalid"] = new(
            "{0} Unknown target. Valid examples: S20 (or 20), D16 (or '16 double'), T13 (or '13 triple'), 25 (outer bull), 50 or BULL (bullseye), AUTO.",
            "{0} Cible inconnue. Exemples valides : S20 (ou 20), D16 (ou « 16 double »), T13 (ou « 13 triple »), 25 (outer bull), 50 ou BULL (centre), AUTO.",
            "{0} Unbekanntes Ziel. Gültige Beispiele: S20 (oder 20), D16 (oder '16 double'), T13 (oder '13 triple'), 25 (Outer Bull), 50 oder BULL (Bullseye), AUTO.",
            "{0} 無効な狙いです。有効な例: S20 (または 20)、D16 ('16 double')、T13 ('13 triple')、25 (アウターブル)、50/BULL (ブルズアイ)、AUTO。"
        ),
        ["darts_throw_hit"] = new(
            "{0} {1} [{2}/{3}] (aim {4}) -> roll {5} -> {6} ({7} pts)! Remaining: {8}.",
            "{0} {1} [{2}/{3}] (vise {4}) -> dé {5} -> {6} ({7} pts) ! Reste : {8}.",
            "{0} {1} [{2}/{3}] (Ziel {4}) -> Wurf {5} -> {6} ({7} Pkt.)! Rest: {8}.",
            "{0} {1} [{2}/{3}] (狙い {4}) -> 出目 {5} -> {6} ({7} 点)！残り: {8}。"
        ),
        ["darts_throw_bust"] = new(
            "{0} {1} [{2}/{3}] (aim {4}) -> roll {5} -> {6} ({7} pts) -> BUST! Score reset to {8}. Turn over.",
            "{0} {1} [{2}/{3}] (vise {4}) -> dé {5} -> {6} ({7} pts) -> BUST ! Score restauré à {8}. Fin de volée.",
            "{0} {1} [{2}/{3}] (Ziel {4}) -> Wurf {5} -> {6} ({7} Pkt.) -> BUST! Punktestand zurück auf {8}. Zug beendet.",
            "{0} {1} [{2}/{3}] (狙い {4}) -> 出目 {5} -> {6} ({7} 点) -> バースト！スコアは {8} に戻ります。ターン終了。"
        ),
        ["darts_turn_end"] = new(
            "{0} End of visit for {1} ({2} pts scored, remaining: {3}).",
            "{0} Fin de volée pour {1} ({2} pts marqués, reste : {3}).",
            "{0} Aufnahme beendet für {1} ({2} Pkt. erzielt, Rest: {3}).",
            "{0} {1} のターン終了 ({2} 点獲得、残り: {3})。"
        ),
        ["darts_leg_won"] = new(
            "{0} CHECKOUT! {1} hits {2} ({3} pts) and wins Leg #{4}! Legs: {5}/{6}. Starting next leg...",
            "{0} CHECKOUT ! {1} touche {2} ({3} pts) et remporte la manche #{4} ! Manches : {5}/{6}. Manche suivante...",
            "{0} CHECKOUT! {1} trifft {2} ({3} Pkt.) und gewinnt Leg #{4}! Legs: {5}/{6}. Nächstes Leg startet...",
            "{0} チェックアウト！{1} が {2} ({3} 点) でレグ #{4} を獲得！({5}/{6}) 次のレグを開始します..."
        ),
        ["darts_match_won"] = new(
            "{0} GAME SHOT! {1} wins the match on {2} ({3} pts)! Stats: {4} dart(s), 3-dart avg: {5}.",
            "{0} VICTOIRE ! {1} remporte la partie sur {2} ({3} pts) ! Stats : {4} fléchette(s), moyenne/volée : {5}.",
            "{0} GAME SHOT! {1} gewinnt das Match mit {2} ({3} Pkt.)! Statistik: {4} Dart(s), 3-Dart-Schnitt: {5}.",
            "{0} ゲームショット！{1} が {2} ({3} 点) で勝利！記録: {4} 本、3本平均: {5}。"
        ),
        ["darts_standings"] = new(
            "{0} Standings: {1}",
            "{0} Classement : {1}",
            "{0} Spielstand: {1}",
            "{0} 現在の順位: {1}"
        ),
        ["darts_payout_summary"] = new(
            "{0} Tournament Payout — Pot: {1}g | Bank fee ({2}%): {3}g | Winner {4} receives {5}g (net +{6}g)!",
            "{0} Gains du tournoi — Cagnotte : {1}g | Commission banque ({2} %) : {3}g | {4} remporte {5}g (net +{6}g) !",
            "{0} Turnier-Auszahlung — Pot: {1}g | Bankgebühr ({2}%): {3}g | Sieger {4} erhält {5}g (netto +{6}g)!",
            "{0} トーナメント賞金 — 総額: {1}g | 手数料 ({2}%): {3}g | 優勝 {4} に {5}g (純利益 +{6}g)！"
        )
    };
}
