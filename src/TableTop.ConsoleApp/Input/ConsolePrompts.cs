using TableTop.Networking.Discovery;

namespace TableTop.ConsoleApp.Input;

public static class ConsolePrompts
{
    public static string ReadRequired(string label, string defaultValue)
    {
        Console.Write($"{label} [{defaultValue}]: ");

        var input = Console.ReadLine()?.Trim();

        return string.IsNullOrWhiteSpace(input)
            ? defaultValue
            : input;
    }

    public static int ReadInteger(string label, int defaultValue, int minimum, int maximum)
    {
        while (true)
        {
            var input = ReadRequired(label, defaultValue.ToString());

            if (int.TryParse(input, out var value) && value >= minimum && value <= maximum)
            {
                return value;
            }

            Console.WriteLine($"Enter a number between " + $"{minimum} and {maximum}.");
        }
    }

    public static int ReadPort()
    {
        return ReadInteger("Port", LanDiscoveryDefaults.GamePort, 1, 65535);
    }

    public static string? ReadPassword()
    {
        Console.Write("Password (leave empty for none): ");

        var password = Console.ReadLine();

        return string.IsNullOrEmpty(password)
            ? null
            : password;
    }

    public static void ShowMessage(string message)
    {
        Console.WriteLine();
        Console.WriteLine(message);
        Console.WriteLine();
        Console.WriteLine("Press Enter to continue.");

        Console.ReadLine();
    }

    public static void Render(string content, ref string? previousContent)
    {
        if (content == previousContent)
            return;

        Console.Clear();
        Console.Write(content);

        previousContent = content;
    }
}
