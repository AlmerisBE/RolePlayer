namespace RolePlayer.Core.GameEngine.Contracts;

using RolePlayer.Core.GameEngine.Models;
using System;
using System.Collections.Generic;

public interface ICasinoLedgerService {
    event Action? LedgerChanged;

    void RecordRoundPayouts(string tableLabel, RoundPayoutEvent payoutEvent);
    CasinoPlayerAccount? GetPlayerAccount(string playerName);
    IReadOnlyList<CasinoPlayerAccount> GetAllAccounts();
    CasinoBankSummary GetBankSummary();
    string FormatPlayerBalanceMessage(string playerName);
    string RequestCashout(string playerName);
    CasinoSettlementRecord? ConfirmSettlement(string playerName);
    string FormatSettlementConfirmationMessage(CasinoSettlementRecord record);
    void Reset();
}
