using System.Collections.Generic;
using TableTop.Core.Actions;
using TableTop.Core.Identifiers;
using TableTop.Multiplayer.Identifiers;

namespace TableTop.Multiplayer.Adapters;

public interface IGameMultiplayerAdapter
{
    IReadOnlyDictionary<LobbyPlayerId, PlayerId> PlayerMappings { get; }

    bool TryGetGamePlayerId(LobbyPlayerId lobbyPlayerId, out PlayerId playerId);

    GameAction CreateAction(GameActionData actionData);

    bool CanPlayerSubmitAction(LobbyPlayerId lobbyPlayerId, GameAction action, out string? errorMessage);
}
