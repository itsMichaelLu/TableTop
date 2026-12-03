using System;
using System.Collections.Generic;
using System.Linq;
using ChineseCheckers.Boards;
using ChineseCheckers.Objects;
using TableTop.Core;
using TableTop.Core.Identifiers;
using Xunit;

namespace ChineseCheckers.Tests;

public sealed class ChineseCheckersGameControllerTests
{
    private static ChineseCheckersGameController CreateStartedGame(
        int playerCount = 2,
        int armDepth = 4)
    {
        var configuration = new ChineseCheckersConfiguration(
            playerCount,
            armDepth);

        var game = new ChineseCheckersGameController(configuration);

        game.Start();

        return game;
    }

    #region Lifecycle

    [Fact]
    public void Constructor_DefaultConfiguration_IsCorrect()
    {
        var game = new ChineseCheckersGameController();

        Assert.Equal(2, game.Configuration.PlayerCount);
        Assert.Equal(4, game.Configuration.ArmDepth);
        Assert.Equal(GameStatus.NotStarted, game.Status);
    }

    [Fact]
    public void Constructor_CustomConfiguration_IsPreserved()
    {
        var configuration = new ChineseCheckersConfiguration(5, 3);

        var game = new ChineseCheckersGameController(configuration);

        Assert.Equal(configuration, game.Configuration);
    }

    [Fact]
    public void Start_InitializesGame()
    {
        var game = CreateStartedGame();

        Assert.Equal(GameStatus.InProgress, game.Status);
        Assert.NotNull(game.Board);
        Assert.NotNull(game.BoardLayout);
        Assert.Null(game.WinnerPlayerId);
    }

    [Fact]
    public void Start_AlreadyStartedGame_Throws()
    {
        var game = CreateStartedGame();

        Assert.Throws<InvalidOperationException>(() => game.Start());
    }

    #endregion

    #region Board Initialization

    [Fact]
    public void Start_DefaultBoard_Has121Positions()
    {
        var game = CreateStartedGame();

        Assert.Equal(121, game.Board.PositionCount);
        Assert.Equal(121, game.Geometry.PositionCount);
    }

    [Theory]
    [InlineData(1, 13)]
    [InlineData(2, 37)]
    [InlineData(3, 73)]
    [InlineData(4, 121)]
    [InlineData(8, 433)]
    public void Start_CustomArmDepth_CreatesExpectedBoard(
        int armDepth,
        int expectedPositionCount)
    {
        var game = CreateStartedGame(2, armDepth);

        Assert.Equal(expectedPositionCount, game.Board.PositionCount);
        Assert.Equal(armDepth, game.BoardLayout.ArmDepth);
    }

    [Fact]
    public void Start_BoardGeometryMatchesBoard()
    {
        var game = CreateStartedGame();

        for (var i = 0; i < game.Board.PositionCount; i++)
        {
            var positionId = new PositionId(i);
            var position = game.Board.GetPosition(positionId);

            Assert.Equal(
                game.Geometry.GetNeighbours(positionId),
                position.Neighbours);
        }
    }

    #endregion

    #region Player Initialization

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void Start_RegistersExpectedPlayers(int playerCount)
    {
        var game = CreateStartedGame(playerCount);

        Assert.Equal(playerCount, game.PlayerOrder.Count);

        foreach (var playerId in game.PlayerOrder)
        {
            Assert.True(game.State.TryGetPlayer(playerId, out _));
        }
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void Start_PlayerIdsAreUnique(int playerCount)
    {
        var game = CreateStartedGame(playerCount);

        Assert.Equal(
            playerCount,
            game.PlayerOrder.Distinct().Count());
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void Start_AssignsExpectedStartingRegions(int playerCount)
    {
        var game = CreateStartedGame(playerCount);

        var expectedRegions =
            ChineseCheckersBoardLayout.GetStartingRegions(playerCount);

        for (var i = 0; i < playerCount; i++)
        {
            Assert.Equal(
                expectedRegions[i],
                game.GetStartingRegion(game.PlayerOrder[i]));
        }
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void Start_AssignsUniqueDestinationRegions(int playerCount)
    {
        var game = CreateStartedGame(playerCount);

        var destinationRegions = game.PlayerOrder
            .Select(game.GetDestinationRegion)
            .ToArray();

        Assert.Equal(playerCount, destinationRegions.Distinct().Count());
    }

    [Fact]
    public void GetStartingRegion_UnknownPlayer_Throws()
    {
        var game = CreateStartedGame();

        Assert.Throws<ArgumentException>(
            () => game.GetStartingRegion(new PlayerId(100)));
    }

    [Fact]
    public void GetDestinationRegion_ReturnsOppositeRegion()
    {
        var game = CreateStartedGame(6);

        foreach (var playerId in game.PlayerOrder)
        {
            var startingRegion = game.GetStartingRegion(playerId);

            Assert.Equal(
                ChineseCheckersBoardLayout.GetOppositeRegion(startingRegion),
                game.GetDestinationRegion(playerId));
        }
    }

    #endregion

    #region Piece Initialization

    [Theory]
    [InlineData(2, 4, 20)]
    [InlineData(3, 4, 30)]
    [InlineData(4, 4, 40)]
    [InlineData(5, 4, 50)]
    [InlineData(6, 4, 60)]
    [InlineData(6, 1, 6)]
    [InlineData(4, 2, 12)]
    [InlineData(3, 3, 18)]
    [InlineData(6, 8, 216)]
    public void Start_CreatesExpectedNumberOfPieces(
        int playerCount,
        int armDepth,
        int expectedPieceCount)
    {
        var game = CreateStartedGame(playerCount, armDepth);

        var actualPieceCount = game.PlayerOrder
            .Sum(playerId => game.GetPieces(playerId).Count);

        Assert.Equal(expectedPieceCount, actualPieceCount);
        Assert.Equal(expectedPieceCount, game.Board.Count);
    }

    [Theory]
    [InlineData(2, 4)]
    [InlineData(3, 3)]
    [InlineData(4, 2)]
    [InlineData(5, 4)]
    [InlineData(6, 8)]
    public void Start_EveryPlayerHasExpectedNumberOfPieces(
        int playerCount,
        int armDepth)
    {
        var game = CreateStartedGame(playerCount, armDepth);

        foreach (var playerId in game.PlayerOrder)
        {
            Assert.Equal(
                game.Configuration.PiecesPerPlayer,
                game.GetPieces(playerId).Count);
        }
    }

    [Fact]
    public void Start_EveryPieceHasCorrectOwner()
    {
        var game = CreateStartedGame(6);

        foreach (var playerId in game.PlayerOrder)
        {
            foreach (var piece in game.GetPieces(playerId))
            {
                Assert.Equal(playerId, piece.OwnerPlayerId);
            }
        }
    }

    [Fact]
    public void Start_AllPieceIdsAreUnique()
    {
        var game = CreateStartedGame(6);
        var pieceIds = new HashSet<GameObjectId>();

        foreach (var playerId in game.PlayerOrder)
        {
            foreach (var piece in game.GetPieces(playerId))
            {
                Assert.True(pieceIds.Add(piece.Id));
            }
        }

        Assert.Equal(60, pieceIds.Count);
    }

    [Fact]
    public void Start_AllPiecesHaveValidLocations()
    {
        var game = CreateStartedGame(6);

        foreach (var playerId in game.PlayerOrder)
        {
            foreach (var piece in game.GetPieces(playerId))
            {
                Assert.True(
                    game.State.TryGetLocation(piece.Id, out var location));

                Assert.Equal(game.Board.Id, location.AreaId);
                Assert.NotNull(location.PositionId);

                var positionId = location.PositionId!.Value;

                Assert.True(game.Geometry.ContainsPosition(positionId));

                Assert.Contains(
                    piece.Id,
                    game.Board.GetPosition(positionId).Objects);
            }
        }
    }

    [Fact]
    public void GetPieces_UnknownPlayer_Throws()
    {
        var game = CreateStartedGame();

        Assert.Throws<ArgumentException>(
            () => game.GetPieces(new PlayerId(100)));
    }

    [Fact]
    public void GetPiecePosition_NullPiece_Throws()
    {
        var game = CreateStartedGame();

        Assert.Throws<ArgumentNullException>(
            () => game.GetPiecePosition(null!));
    }

    #endregion

    #region Initial Placement

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void Start_AllPiecesAreInTheirStartingRegions(int playerCount)
    {
        var game = CreateStartedGame(playerCount);

        foreach (var playerId in game.PlayerOrder)
        {
            var startingRegion = game.GetStartingRegion(playerId);

            foreach (var piece in game.GetPieces(playerId))
            {
                var positionId = game.GetPiecePosition(piece);

                Assert.Equal(
                    startingRegion,
                    game.BoardLayout.GetRegion(positionId));
            }
        }
    }

    [Fact]
    public void Start_EveryStartingRegionIsCompletelyFilled()
    {
        var game = CreateStartedGame(6);

        foreach (var playerId in game.PlayerOrder)
        {
            var startingPositions = game.GetStartingPositions(playerId);

            var expectedPositions = startingPositions.ToHashSet();

            var actualPositions = game.GetPieces(playerId)
                .Select(game.GetPiecePosition)
                .ToHashSet();

            Assert.True(expectedPositions.SetEquals(actualPositions));
        }
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void Start_NoPositionContainsMultiplePieces(int playerCount)
    {
        var game = CreateStartedGame(playerCount);

        for (var i = 0; i < game.Board.PositionCount; i++)
        {
            var position = game.Board.GetPosition(new PositionId(i));

            Assert.InRange(position.Objects.Count, 0, 1);
        }
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void Start_CentreRegionIsEmpty(int playerCount)
    {
        var game = CreateStartedGame(playerCount);

        var centrePositions = game.BoardLayout.GetRegionPositions(
            ChineseCheckersRegion.Centre);

        foreach (var positionId in centrePositions)
        {
            Assert.False(game.IsPositionOccupied(positionId));
        }
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void Start_UnusedStartingRegionsAreEmpty(int playerCount)
    {
        var game = CreateStartedGame(playerCount);

        var usedRegions = game.PlayerOrder
            .Select(game.GetStartingRegion)
            .ToHashSet();

        for (var i = 0; i < ChineseCheckersBoardLayout.StartingRegionCount; i++)
        {
            var region = (ChineseCheckersRegion)i;

            if (usedRegions.Contains(region))
                continue;

            foreach (var positionId in game.BoardLayout.GetRegionPositions(region))
            {
                Assert.False(game.IsPositionOccupied(positionId));
            }
        }
    }

    [Fact]
    public void IsPositionOccupied_ReturnsExpectedResult()
    {
        var game = CreateStartedGame();

        var playerId = game.PlayerOrder[0];
        var piece = game.GetPieces(playerId)[0];

        Assert.True(
            game.IsPositionOccupied(game.GetPiecePosition(piece)));

        var centreId = game.Geometry.GetPositionId(
            TableTop.Core.Geometry.HexCoordinate.Origin);

        Assert.False(game.IsPositionOccupied(centreId));
    }

    #endregion

    #region Destination Queries

    [Fact]
    public void GetDestinationPositions_ReturnsExpectedPositions()
    {
        var game = CreateStartedGame(6);

        foreach (var playerId in game.PlayerOrder)
        {
            var destinationRegion = game.GetDestinationRegion(playerId);
            var destinationPositions = game.GetDestinationPositions(playerId);

            Assert.Equal(
                game.Configuration.PiecesPerPlayer,
                destinationPositions.Count);

            foreach (var positionId in destinationPositions)
            {
                Assert.Equal(
                    destinationRegion,
                    game.BoardLayout.GetRegion(positionId));
            }
        }
    }

    [Fact]
    public void Start_NoPlayerHasCompletedPieces()
    {
        var game = CreateStartedGame(6);

        foreach (var playerId in game.PlayerOrder)
        {
            Assert.Equal(0, game.GetCompletedPieceCount(playerId));
            Assert.False(game.HasCompletedDestination(playerId));
        }
    }

    [Fact]
    public void IsInDestinationRegion_ReturnsExpectedResult()
    {
        var game = CreateStartedGame();

        var playerId = game.PlayerOrder[0];

        var startingPosition = game.GetStartingPositions(playerId)[0];
        var destinationPosition = game.GetDestinationPositions(playerId)[0];

        Assert.False(
            game.IsInDestinationRegion(playerId, startingPosition));

        Assert.True(
            game.IsInDestinationRegion(playerId, destinationPosition));
    }

    #endregion

    #region Determinism

    [Fact]
    public void Start_EquivalentConfigurations_ProduceEquivalentInitialStates()
    {
        var first = CreateStartedGame(5, 4);
        var second = CreateStartedGame(5, 4);

        Assert.Equal(first.Board.Id, second.Board.Id);
        Assert.Equal(first.PlayerOrder, second.PlayerOrder);

        foreach (var playerId in first.PlayerOrder)
        {
            Assert.Equal(
                first.GetStartingRegion(playerId),
                second.GetStartingRegion(playerId));

            var firstPieces = first.GetPieces(playerId);
            var secondPieces = second.GetPieces(playerId);

            Assert.Equal(firstPieces.Count, secondPieces.Count);

            for (var i = 0; i < firstPieces.Count; i++)
            {
                Assert.Equal(firstPieces[i].Id, secondPieces[i].Id);

                Assert.Equal(
                    first.GetPiecePosition(firstPieces[i]),
                    second.GetPiecePosition(secondPieces[i]));
            }
        }
    }

    [Fact]
    public void Start_SeparateGameInstances_DoNotSharePieces()
    {
        var first = CreateStartedGame();
        var second = CreateStartedGame();

        var playerId = first.PlayerOrder[0];

        Assert.NotSame(first.Board, second.Board);

        var firstPieces = first.GetPieces(playerId);
        var secondPieces = second.GetPieces(playerId);

        for (var i = 0; i < firstPieces.Count; i++)
        {
            Assert.NotSame(firstPieces[i], secondPieces[i]);
        }
    }

    #endregion
}
