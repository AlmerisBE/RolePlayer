namespace RolePlayer.Core.GameEngine.Services;

using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

public class CasinoLedgerService : ICasinoLedgerService {
    private readonly object syncLock = new();
    private readonly Dictionary<string, CasinoPlayerAccount> accounts = new(StringComparer.OrdinalIgnoreCase);
    private readonly IBetAmountParser amountParser;
    private long settledBankNet;
    private long totalHouseCommission;

    public event Action? LedgerChanged;

    public CasinoLedgerService(IBetAmountParser amountParser) {
        this.amountParser = amountParser;
    }

    public void RecordRoundPayouts(string tableLabel, RoundPayoutEvent payoutEvent) {
        if (payoutEvent == null) return;

        bool changed = false;
        string normalizedTable = string.IsNullOrWhiteSpace(tableLabel) ? "Table" : tableLabel.Trim();

        lock (this.syncLock) {
            if (payoutEvent.BankCommissionDelta != 0L) {
                this.totalHouseCommission += payoutEvent.BankCommissionDelta;
                changed = true;
            }

            if (payoutEvent.Payouts != null) {
                for (int i = 0; i < payoutEvent.Payouts.Count; i++) {
                    var record = payoutEvent.Payouts[i];
                    if (string.IsNullOrWhiteSpace(record.PlayerName)) continue;

                    var account = this.GetOrCreateAccountLocked(record.PlayerName);
                    long delta = record.NetProfit;
                    account.CurrentBalance += delta;
                    account.TotalHistoricalNet += delta;
                    account.LastActivityUtc = DateTime.UtcNow;

                    if (account.CurrentBalance != 0L && account.Status == CasinoPlayerStatus.Settled) {
                        account.Status = CasinoPlayerStatus.InGame;
                    }

                    account.BreakdownByTable.TryGetValue(normalizedTable, out long existingTableNet);
                    account.BreakdownByTable[normalizedTable] = existingTableNet + delta;
                    changed = true;
                }
            }
        }

        if (changed) this.LedgerChanged?.Invoke();
    }

    public CasinoPlayerAccount? GetPlayerAccount(string playerName) {
        if (string.IsNullOrWhiteSpace(playerName)) return null;

        lock (this.syncLock) {
            return this.accounts.TryGetValue(playerName.Trim(), out var account) ? account : null;
        }
    }

    public IReadOnlyList<CasinoPlayerAccount> GetAllAccounts() {
        lock (this.syncLock) {
            return this.accounts.Values.ToList();
        }
    }

    public CasinoBankSummary GetBankSummary() {
        lock (this.syncLock) {
            long toCollect = 0L;
            long toPay = 0L;

            foreach (var account in this.accounts.Values) {
                if (account.CurrentBalance < 0L) toCollect += Math.Abs(account.CurrentBalance);
                else if (account.CurrentBalance > 0L) toPay += account.CurrentBalance;
            }

            long totalNet = this.settledBankNet + toCollect - toPay;

            return new CasinoBankSummary {
                TotalNet = totalNet,
                SettledNet = this.settledBankNet,
                ToCollectFromPlayers = toCollect,
                ToPayToPlayers = toPay,
                TotalHouseCommission = this.totalHouseCommission
            };
        }
    }

    public string FormatPlayerBalanceMessage(string playerName) {
        if (string.IsNullOrWhiteSpace(playerName)) return "[Casino] Aucun compte enregistré.";

        lock (this.syncLock) {
            if (!this.accounts.TryGetValue(playerName.Trim(), out var account) ||
                (account.CurrentBalance == 0L && account.BreakdownByTable.Count == 0)) {
                return "[Casino] Solde actuel : compte équilibré (0 gil).";
            }

            string breakdown = this.BuildBreakdownTextLocked(account);
            string actionLine = this.FormatExplicitAction(account.CurrentBalance);
            return string.IsNullOrEmpty(breakdown)
                ? $"[Casino] Solde actuel : {actionLine}"
                : $"[Casino] Solde actuel : {actionLine} | Détail : {breakdown}";
        }
    }

    public string RequestCashout(string playerName) {
        if (string.IsNullOrWhiteSpace(playerName)) return "[Casino] Aucun compte à solder.";

        bool changed = false;
        string response;

        lock (this.syncLock) {
            var account = this.GetOrCreateAccountLocked(playerName.Trim());
            account.LastActivityUtc = DateTime.UtcNow;

            if (account.CurrentBalance == 0L) {
                account.Status = CasinoPlayerStatus.Settled;
                changed = true;
                response = "[Casino] Demande de cashout : votre compte est déjà équilibré (0 gil). Merci de votre visite !";
            }
            else {
                account.Status = CasinoPlayerStatus.PendingCashout;
                changed = true;
                string breakdown = this.BuildBreakdownTextLocked(account);
                string actionLine = this.FormatExplicitAction(account.CurrentBalance);
                string detailPart = string.IsNullOrEmpty(breakdown) ? string.Empty : $" | Détail : {breakdown}";
                response = $"[Casino] Cashout demandé — Décompte final : {actionLine}{detailPart}. Présentez-vous au croupier pour valider l'échange.";
            }
        }

        if (changed) this.LedgerChanged?.Invoke();
        return response;
    }

    public CasinoSettlementRecord? ConfirmSettlement(string playerName) {
        if (string.IsNullOrWhiteSpace(playerName)) return null;

        CasinoSettlementRecord? record;
        lock (this.syncLock) {
            if (!this.accounts.TryGetValue(playerName.Trim(), out var account)) return null;

            long amount = account.CurrentBalance;
            var snapshot = new Dictionary<string, long>(account.BreakdownByTable, StringComparer.OrdinalIgnoreCase);

            record = new CasinoSettlementRecord {
                PlayerName = account.PlayerName,
                AmountSettled = amount,
                SettledAtUtc = DateTime.UtcNow,
                BreakdownSnapshot = snapshot
            };

            // Player balance > 0 means Bank paid player (Bank settled net decreases).
            // Player balance < 0 means Player paid Bank (Bank settled net increases).
            this.settledBankNet -= amount;

            account.CurrentBalance = 0L;
            account.BreakdownByTable.Clear();
            account.Status = CasinoPlayerStatus.Settled;
            account.LastActivityUtc = DateTime.UtcNow;
            account.SettlementHistory.Add(record);
        }

        this.LedgerChanged?.Invoke();
        return record;
    }

    public string FormatSettlementConfirmationMessage(CasinoSettlementRecord record) {
        if (record == null) return string.Empty;

        if (record.AmountSettled > 0L) {
            return $"[Casino] Règlement validé : la banque vous a versé {this.amountParser.Format(record.AmountSettled)} gils. Nouveau solde : 0 gil.";
        }

        if (record.AmountSettled < 0L) {
            return $"[Casino] Règlement validé : vous avez réglé {this.amountParser.Format(Math.Abs(record.AmountSettled))} gils à la banque. Nouveau solde : 0 gil.";
        }

        return "[Casino] Compte soldé (0 gil). Merci d'avoir joué !";
    }

    public void Reset() {
        lock (this.syncLock) {
            this.accounts.Clear();
            this.settledBankNet = 0L;
            this.totalHouseCommission = 0L;
        }

        this.LedgerChanged?.Invoke();
    }

    private CasinoPlayerAccount GetOrCreateAccountLocked(string playerName) {
        string trimmed = playerName.Trim();
        if (!this.accounts.TryGetValue(trimmed, out var account)) {
            account = new CasinoPlayerAccount {
                PlayerName = trimmed,
                Status = CasinoPlayerStatus.InGame,
                LastActivityUtc = DateTime.UtcNow
            };
            this.accounts[trimmed] = account;
        }
        return account;
    }

    private string FormatExplicitAction(long balance) {
        if (balance > 0L) return $"la banque vous doit {this.amountParser.Format(balance)} gils.";
        if (balance < 0L) return $"vous devez {this.amountParser.Format(Math.Abs(balance))} gils à la banque.";
        return "compte équilibré (0 gil).";
    }

    private string BuildBreakdownTextLocked(CasinoPlayerAccount account) {
        if (account.BreakdownByTable.Count == 0) return string.Empty;

        var parts = new List<string>(account.BreakdownByTable.Count);
        foreach (var kvp in account.BreakdownByTable.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase)) {
            string signed = kvp.Value > 0L
                ? $"+{this.amountParser.Format(kvp.Value)}g"
                : (kvp.Value < 0L ? $"-{this.amountParser.Format(Math.Abs(kvp.Value))}g" : "0g");
            parts.Add($"{kvp.Key}: {signed}");
        }
        return string.Join(", ", parts);
    }
}
