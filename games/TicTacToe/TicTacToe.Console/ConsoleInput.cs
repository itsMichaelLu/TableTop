using System.Text;

namespace TicTacToe.ConsoleApp;

internal sealed class ConsoleInput
{
    private readonly StringBuilder _buffer = new();

    public string Text => _buffer.ToString();

    public bool TryReadLine(out string line)
    {
        while (Console.KeyAvailable)
        {
            var key = Console.ReadKey(intercept: true);

            switch (key.Key)
            {
                case ConsoleKey.Enter:
                    line = _buffer.ToString().Trim();
                    _buffer.Clear();
                    return true;

                case ConsoleKey.Backspace:
                    if (_buffer.Length > 0)
                        _buffer.Length--;

                    break;

                case ConsoleKey.Escape:
                    _buffer.Clear();
                    break;

                default:
                    if (!char.IsControl(key.KeyChar)
                        && _buffer.Length < 1024)
                    {
                        _buffer.Append(key.KeyChar);
                    }

                    break;
            }
        }

        line = string.Empty;
        return false;
    }
}