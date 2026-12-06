using System;
using System.Collections.Generic;
using System.Linq;

namespace TableTop.Multiplayer.Lobbies.Configuration;

/// <summary>Optional required choice made by each assigned lobby participant.</summary>
public sealed class LobbyPlayerSelection
{
    public string Name { get; }
    public IReadOnlyList<string> Options { get; }
    public bool AllowDuplicates { get; }

    public LobbyPlayerSelection(string name, IReadOnlyList<string> options, bool allowDuplicates = false)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 128)
            throw new ArgumentException("Invalid selection name.", nameof(name));
        if (options is null)
            throw new ArgumentNullException(nameof(options));
        if (options.Count == 0 || options.Any(option => string.IsNullOrWhiteSpace(option) || option.Length > 256))
            throw new ArgumentException("Selection options must be non-empty keys of at most 256 characters.", nameof(options));
        if (options.Distinct(StringComparer.Ordinal).Count() != options.Count)
            throw new ArgumentException("Selection options must be unique.", nameof(options));

        Name = name;
        Options = Array.AsReadOnly(options.ToArray());
        AllowDuplicates = allowDuplicates;
    }
}
