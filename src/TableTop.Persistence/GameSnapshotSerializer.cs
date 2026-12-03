using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TableTop.Core;
using TableTop.Core.Snapshots;
using TableTop.Persistence.Serialization;

namespace TableTop.Persistence;

/// <summary>
/// Serializes and deserializes game snapshots.
/// </summary>
public sealed class GameSnapshotSerializer
{
    private readonly JsonSerializerOptions _options;

    private readonly long _maximumLoadSizeBytes;

    public GameSnapshotSerializer(GameDataTypeRegistry registry, bool writeIndented = false, long maximumLoadSizeBytes = 16 * 1024 * 1024)
    {
        if (registry is null)
        {
            throw new ArgumentNullException(nameof(registry));
        }

        if (maximumLoadSizeBytes < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumLoadSizeBytes));
        }

        _maximumLoadSizeBytes = maximumLoadSizeBytes;

        _options = GameDataJsonOptions.Configure(registry,
            new JsonSerializerOptions
            {
                WriteIndented = writeIndented,
                PropertyNameCaseInsensitive = false,
                AllowTrailingCommas = false,
                ReadCommentHandling = JsonCommentHandling.Disallow
            });
    }

    /// <summary>
    /// Writes a game snapshot to the supplied stream.
    /// The stream remains open after this operation.
    /// </summary>
    public async Task SaveAsync(Stream destination, GameSnapshot snapshot, CancellationToken cancellationToken = default)
    {
        if (destination is null)
        {
            throw new ArgumentNullException(nameof(destination));
        }

        if (snapshot is null)
        {
            throw new ArgumentNullException(nameof(snapshot));
        }

        if (!destination.CanWrite)
        {
            throw new ArgumentException("The destination stream must be writable.", nameof(destination));
        }

        await JsonSerializer.SerializeAsync(destination, snapshot, _options, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Reads a game snapshot from the supplied stream.
    /// The stream remains open after this operation.
    /// </summary>

    public async Task<GameSnapshot> LoadAsync(Stream source, CancellationToken cancellationToken = default)
    {
        if (source is null)
        {
            throw new ArgumentNullException(nameof(source));
        }

        if (!source.CanRead)
        {
            throw new ArgumentException("The source stream must be readable.", nameof(source));
        }

        using var buffer = new MemoryStream();

        var readBuffer = new byte[81920];
        long totalBytesRead = 0;

        while (true)
        {
            var bytesRead = await source.ReadAsync(readBuffer, 0, readBuffer.Length, cancellationToken).ConfigureAwait(false);

            if (bytesRead == 0)
            {
                break;
            }

            totalBytesRead += bytesRead;

            if (totalBytesRead > _maximumLoadSizeBytes)
            {
                throw new JsonException($"The save file exceeds the maximum allowed size of {_maximumLoadSizeBytes} bytes.");
            }

            await buffer.WriteAsync(readBuffer, 0, bytesRead, cancellationToken).ConfigureAwait(false);
        }

        buffer.Position = 0;

        var snapshot = await JsonSerializer.DeserializeAsync<GameSnapshot>(buffer, _options, cancellationToken).ConfigureAwait(false);

        if (snapshot is null)
        {
            throw new JsonException("The save data did not contain a game snapshot.");
        }

        if (snapshot.FormatVersion != GameSnapshot.CurrentFormatVersion)
        {
            throw new JsonException($"Unsupported snapshot format version '{snapshot.FormatVersion}'.");
        }

        if (!Enum.IsDefined(typeof(GameStatus), snapshot.Status))
        {
            throw new JsonException($"The save data contains an invalid game status '{snapshot.Status}'.");
        }

        return snapshot;
    }
}
