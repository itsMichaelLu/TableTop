using ChineseCheckers.Actions;
using ChineseCheckers.Movement;
using TableTop.Core;
using TableTop.Core.Actions;
using TableTop.Core.Identifiers;

namespace ChineseCheckers.ConsoleApp;

internal sealed class ChineseCheckersMoveInput
{
    private ChineseCheckersGameController? _game;
    private ChineseCheckersMovePreview? _preview;

    public ChineseCheckersMovePreview? Preview
    {
        get
        {
            if (_preview is not null && !_preview.IsValid)
                Clear();

            return _preview;
        }
    }

    public void Clear()
    {
        _preview?.Invalidate();
        _preview = null;
    }

    public void Synchronize(ChineseCheckersGameController game)
    {
        if (!ReferenceEquals(_game, game))
        {
            Clear();
            _game = game;
        }

        if (_preview is not null && !_preview.IsValid)
            Clear();
    }

    public string BuildBoard(ChineseCheckersGameController game)
    {
        Synchronize(game);

        var preview = Preview;

        if (preview is null)
            return ChineseCheckersBoardRenderer.Build(game);

        IReadOnlyCollection<PositionId> path =
            preview.Path.Count == 0
                ? Array.Empty<PositionId>()
                : new[] { preview.OriginalPositionId }
                    .Concat(preview.Path)
                    .ToArray();

        return ChineseCheckersBoardRenderer.Build(
            game,
            preview.PieceId,
            preview.CurrentPositionId,
            preview.GetLegalDestinations(),
            path);
    }

    public bool TryHandleCommand(
        ChineseCheckersGameController game,
        PlayerId playerId,
        string command,
        out GameAction? action,
        out string? message)
    {
        Synchronize(game);

        action = null;
        message = null;

        var parts = command.Split(
            ' ',
            StringSplitOptions.RemoveEmptyEntries
            | StringSplitOptions.TrimEntries);

        if (parts.Length == 0)
            return false;

        var operation = parts[0].ToLowerInvariant();

        if (operation is not (
            "select" or "move" or "undo" or "reset"
            or "deselect" or "submit" or "pass"))
        {
            return false;
        }

        if (game.Status != GameStatus.InProgress
            || game.Turns.CurrentPlayerId != playerId)
        {
            Clear();
            message = "It is not your turn.";
            return true;
        }

        if (Preview is { } existingPreview
            && existingPreview.PlayerId != playerId)
        {
            Clear();
        }

        switch (operation)
        {
            case "select":
                message = SelectPiece(game, playerId, parts);
                break;

            case "move":
                message = MovePiece(parts);
                break;

            case "undo":
                message = UndoMove();
                break;

            case "reset":
                message = ResetMove();
                break;

            case "deselect":
                Clear();
                message = "Piece deselected.";
                break;

            case "submit":
                if (Preview is not { CanSubmit: true } preview)
                {
                    message = "The current movement cannot be submitted.";
                    break;
                }

                action = preview.CreateAction();
                break;

            case "pass":
                if (!game.CanPassTurn(playerId))
                {
                    message = "You cannot pass while legal moves are available.";
                    break;
                }

                action = new PassTurnAction(playerId);
                break;
        }

        return true;
    }

    private string SelectPiece(
        ChineseCheckersGameController game,
        PlayerId playerId,
        string[] parts)
    {
        if (!TryParsePosition(parts, out var positionId))
            return "Usage: select <position ID>";

        if (!game.Geometry.ContainsPosition(positionId))
            return "The position does not exist.";

        var position = game.Board.GetPosition(positionId);

        if (position.Objects.Count == 0)
            return "There is no piece at that position.";

        if (!game.TryGetPiece(position.Objects[0], out var piece)
            || piece is null)
        {
            return "The selected piece does not exist.";
        }

        if (piece.OwnerPlayerId != playerId)
            return "You do not own that piece.";

        Clear();

        _preview = game.CreateMovePreview(piece);

        return $"Selected piece at position {positionId.ToInt()}.";
    }

    private string MovePiece(string[] parts)
    {
        if (!TryParsePosition(parts, out var destination))
            return "Usage: move <position ID>";

        if (Preview is not { } preview)
            return "Select a piece first.";

        if (!preview.TryMove(destination))
            return "That movement is not legal.";

        return $"Preview moved to position {destination.ToInt()}.";
    }

    private string UndoMove()
    {
        if (Preview is not { } preview)
            return "Select a piece first.";

        if (!preview.Undo())
            return "There is no movement to undo.";

        return $"Returned to position {preview.CurrentPositionId.ToInt()}.";
    }

    private string ResetMove()
    {
        if (Preview is not { } preview)
            return "Select a piece first.";

        preview.Reset();

        return "Movement preview reset.";
    }

    private static bool TryParsePosition(
        string[] parts,
        out PositionId positionId)
    {
        positionId = default;

        if (parts.Length != 2
            || !int.TryParse(parts[1], out var value)
            || value < 0)
        {
            return false;
        }

        positionId = new PositionId(value);

        return true;
    }
}
