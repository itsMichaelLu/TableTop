using System;

namespace TableTop.Core.Identifiers;

public sealed class GameIdFactory
{
    private int _nextGameObjectId;
    private int _nextGameAreaId;
    private int _nextPlayerId;

    public GameObjectId CreateGameObjectId() => new(Next(ref _nextGameObjectId));

    public GameAreaId CreateGameAreaId() => new(Next(ref _nextGameAreaId));

    public PlayerId CreatePlayerId() => new(Next(ref _nextPlayerId));

    internal void Observe(GameObjectId id) => Observe(ref _nextGameObjectId, id.ToInt());

    internal void Observe(GameAreaId id) => Observe(ref _nextGameAreaId, id.ToInt());

    internal void Observe(PlayerId id) => Observe(ref _nextPlayerId, id.ToInt());

    internal GameIdFactoryState CaptureState() => new(_nextGameObjectId, _nextGameAreaId, _nextPlayerId);

    internal void RestoreState(GameIdFactoryState state)
    {
        _nextGameObjectId = state.NextGameObjectId;
        _nextGameAreaId = state.NextGameAreaId;
        _nextPlayerId = state.NextPlayerId;
    }


    public GameIdFactorySnapshot CaptureSnapshot() => new(_nextGameObjectId, _nextGameAreaId, _nextPlayerId);

    public void RestoreSnapshot(GameIdFactorySnapshot snapshot)
    {
        if (snapshot.NextGameObjectId < 0
            || snapshot.NextGameAreaId < 0
            || snapshot.NextPlayerId < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(snapshot), "ID factory counters cannot be negative.");
        }

        _nextGameObjectId = snapshot.NextGameObjectId;
        _nextGameAreaId = snapshot.NextGameAreaId;
        _nextPlayerId = snapshot.NextPlayerId;
    }



    private static int Next(ref int counter)
    {
        counter = checked(counter + 1);
        return counter;
    }

    private static void Observe(ref int counter, int value)
    {
        if (value > counter)
            counter = value;
    }
}
