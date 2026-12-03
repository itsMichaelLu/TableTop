using System.Text;
using TableTop.Core.Identifiers;

namespace ChineseCheckers.ConsoleApp;

internal static class ChineseCheckersBoardRenderer
{
    public static string Build(
        ChineseCheckersGameController game,
        GameObjectId? selectedPieceId = null,
        PositionId? previewPositionId = null,
        IReadOnlyCollection<PositionId>? legalDestinations = null,
        IReadOnlyCollection<PositionId>? previewPath = null)
    {
        var builder = new StringBuilder();

        var occupants = new Dictionary<PositionId, int>();

        for (var i = 0; i < game.PlayerOrder.Count; i++)
        {
            var playerId = game.PlayerOrder[i];

            foreach (var piece in game.GetPieces(playerId))
            {
                var positionId = piece.Id == selectedPieceId
                    && previewPositionId.HasValue
                        ? previewPositionId.Value
                        : game.GetPiecePosition(piece);

                occupants.Add(positionId, i + 1);
            }
        }

        var positions = Enumerable.Range(0, game.Geometry.PositionCount)
            .Select(index =>
            {
                var id = new PositionId(index);
                var coordinate = game.Geometry.GetCoordinate(id);

                return new
                {
                    Id = id,
                    X = coordinate.Q * 2 + coordinate.R,
                    Y = coordinate.R
                };
            })
            .ToArray();

        var minimumX = positions.Min(position => position.X);

        var digits = (game.Geometry.PositionCount - 1)
            .ToString().Length;

        var cellWidth = digits + 3;

        if (cellWidth % 2 != 0)
            cellWidth++;

        foreach (var row in positions.GroupBy(position => position.Y)
                     .OrderBy(row => row.Key))
        {
            var currentColumn = 0;

            foreach (var position in row.OrderBy(position => position.X))
            {
                var targetColumn =
                    (position.X - minimumX) * (cellWidth / 2);

                builder.Append(
                    ' ',
                    Math.Max(0, targetColumn - currentColumn));

                var marker = GetMarker(
                    position.Id,
                    occupants,
                    previewPositionId,
                    legalDestinations,
                    previewPath);

                var label =
                    $"{position.Id.ToInt().ToString($"D{digits}")}:{marker}";

                builder.Append(label.PadRight(cellWidth));

                currentColumn = targetColumn + cellWidth;
            }

            builder.AppendLine();
        }

        builder.AppendLine();
        builder.AppendLine("1-6: Player pieces   .: Empty");
        builder.AppendLine("@: Selected        *: Legal destination");
        builder.AppendLine("+: Preview path    #: Path and legal destination");

        return builder.ToString();
    }

    private static char GetMarker(
        PositionId positionId,
        IReadOnlyDictionary<PositionId, int> occupants,
        PositionId? previewPositionId,
        IReadOnlyCollection<PositionId>? legalDestinations,
        IReadOnlyCollection<PositionId>? previewPath)
    {
        if (positionId == previewPositionId)
            return '@';

        if (occupants.TryGetValue(positionId, out var playerNumber))
            return (char)('0' + playerNumber);

        var isLegalDestination =
            legalDestinations?.Contains(positionId) == true;

        var isPreviewPath =
            previewPath?.Contains(positionId) == true;

        if (isLegalDestination && isPreviewPath)
            return '#';

        if (isLegalDestination)
            return '*';

        if (isPreviewPath)
            return '+';

        return '.';
    }
}
