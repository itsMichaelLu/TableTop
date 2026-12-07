namespace TicTacToe.ConsoleApp;

public sealed class MainMenu
{
    public void Run()
    {
        while (true)
        {
            Console.Clear();

            Console.WriteLine("========== TIC TAC TOE ==========");
            Console.WriteLine();
            Console.WriteLine("1. Local game");
            Console.WriteLine("2. Multiplayer");
            Console.WriteLine("0. Exit");
            Console.WriteLine();
            Console.Write("> ");

            switch (Console.ReadLine()?.Trim())
            {
                case "1":
                    new TicTacToeApplication().Run();
                    break;

                case "2":
                    new MultiplayerApplication().Run();
                    break;

                case "0":
                case null:
                    return;
            }
        }
    }
}
