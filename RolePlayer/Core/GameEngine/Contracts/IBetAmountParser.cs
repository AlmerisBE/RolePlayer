namespace RolePlayer.Core.GameEngine.Contracts;

public interface IBetAmountParser {
    bool TryParse(string rawInput, out long amount);
    string Format(long amount);
}