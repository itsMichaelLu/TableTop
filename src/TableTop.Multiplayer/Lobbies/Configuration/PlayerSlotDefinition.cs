using System;
using TableTop.Multiplayer.Identifiers;

namespace TableTop.Multiplayer.Lobbies.Configuration;

public sealed record PlayerSlotDefinition
{
    public PlayerSlotId Id { get; }

    public string Name { get; }

    public bool IsRequired { get; }

    public PlayerSlotDefinition(PlayerSlotId id, string name, bool isRequired = true)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("A slot name is required.", nameof(name));
        }

        Id = id;
        Name = name;
        IsRequired = isRequired;
    }
}
