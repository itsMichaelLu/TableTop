using System.Text;
using TableTop.Core.Identifiers;

namespace SimpleRace.ConsoleApp;

internal static class SimpleRaceBoardRenderer
{
    private const int CellWidth = 17;

    public static string Build(
        SimpleRaceGameController game)
    {
        var builder = new StringBuilder();

        var separator =
            "+" +
            string.Join(
                "+",
                Enumerable.Repeat(
                    new string('-', CellWidth),
                    5)) +
            "+";

        var playerNumbers = game.PlayerOrder
            .Select((id, index) => new
            {
                Id = id,
                Number = index + 1
            })
            .ToDictionary(
                player => player.Id,
                player => player.Number);

        var occupants =
            new Dictionary<int, List<int>>();

        foreach (var playerId in game.PlayerOrder)
        {
            var position = game
                .GetPiecePosition(playerId)
                .ToInt();

            if (!occupants.TryGetValue(
                    position,
                    out var players))
            {
                players = new List<int>();
                occupants.Add(position, players);
            }

            players.Add(playerNumbers[playerId]);
        }

        builder.AppendLine(separator);

        for (var row = 0; row < 5; row++)
        {
            var positions = Enumerable.Range(
                row * 5,
                5);

            if (row % 2 != 0)
                positions = positions.Reverse();

            var cells = positions.ToArray();

            builder.Append('|');

            foreach (var position in cells)
            {
                var label = position switch
                {
                    0 => "START",
                    24 => "FINISH",
                    _ => position.ToString("00")
                };

                builder.Append(Center(label));
                builder.Append('|');
            }

            builder.AppendLine();
            builder.Append('|');

            foreach (var position in cells)
            {
                var text = occupants.TryGetValue(
                    position,
                    out var players)
                    ? string.Join(" ", players)
                    : string.Empty;

                builder.Append(Center(text));
                builder.Append('|');
            }

            builder.AppendLine();
            builder.AppendLine(separator);
        }

        return builder.ToString();
    }

    private static string Center(string text)
    {
        var leftPadding =
            Math.Max(0, (CellWidth - text.Length) / 2);

        return text
            .PadLeft(text.Length + leftPadding)
            .PadRight(CellWidth);
    }
}