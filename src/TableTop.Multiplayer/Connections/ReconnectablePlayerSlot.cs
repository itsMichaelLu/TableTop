using TableTop.Multiplayer.Identifiers;

namespace TableTop.Multiplayer.Connections;

public sealed record ReconnectablePlayerSlot(
    LobbyPlayerId PlayerId,
    PlayerSlotId SlotId,
    string DisplayName);
