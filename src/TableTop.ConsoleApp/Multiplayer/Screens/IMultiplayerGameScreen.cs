namespace TableTop.ConsoleApp.Multiplayer.Screens;

public interface IMultiplayerGameScreen
{
    string Build();

    string? HandleCommand(string command);
}
