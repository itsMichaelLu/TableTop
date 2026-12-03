# TableTop

TableTop is a modular C# framework for developing tabletop, board and card games.

The framework separates game logic, multiplayer functionality, networking, persistence and presentation, allowing games to be developed independently of their user interface and networking implementation.

## Features

- Game state, actions, turns and phases
- Configurable boards and game objects
- Action validation and transactional execution
- Game snapshots, action history and persistence
- Authoritative multiplayer with client-side prediction
- LAN lobby discovery, player slots and reconnection
- Transport-independent multiplayer architecture

## Project Structure

| Project | Description |
|---|---|
| `TableTop.Core` | Core game mechanics and state management |
| `TableTop.Persistence` | Game state serialization and persistence |
| `TableTop.Multiplayer` | Multiplayer sessions, lobbies and synchronization |
| `TableTop.Networking` | Network communication, protocols and transport abstractions |
| `TableTop.Networking.LiteNetLib` | LiteNetLib transport implementation |
| `TableTop.ConsoleApp` | Shared console application components |

## Example Games

- **TicTacToe** — A two-player board game.
- **SimpleRace** — A dice-based race game supporting 2–8 players.

## Requirements

- .NET 10 SDK
- C# 14

Framework libraries target .NET Standard 2.1 to support compatibility with Unity.

## Build

```sh
dotnet build
```

## Tests

```sh
dotnet test
```

## Run SimpleRace

```sh
dotnet run --project games/SimpleRace/SimpleRace.ConsoleApp
```

## Development Status

TableTop is currently under active development. APIs and implementations may change.


## Licence

TableTop is licensed under the MIT License. See [LICENSE](LICENSE) for details.