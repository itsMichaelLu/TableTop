using TableTop.Core.Identifiers;

using TableTop.Multiplayer.Identifiers;

namespace TableTop.Multiplayer.Adapters;

public sealed record GamePlayerMapping(
    LobbyPlayerId LobbyPlayerId,
    PlayerId PlayerId);
