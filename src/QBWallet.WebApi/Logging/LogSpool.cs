using System.Text.Json;
using QBWallet.Domain.Entities;

namespace QBWallet.WebApi.Logging;

/// <summary>Entries waiting on this server for the database, one JSON object per line. Used by one writer only.</summary>
public sealed class LogSpool(string directory)
{
    private const int EntriesPerFile = 500;
    private string? _current;
    private int _count;
    private long _discardedFiles;

    public long DiscardedFiles => Interlocked.Read(ref _discardedFiles);

    public IReadOnlyList<FileInfo> Files() => Directory.Exists(directory)
        ? new DirectoryInfo(directory).GetFiles("spool-*.jsonl").OrderBy(file => file.Name, StringComparer.Ordinal).ToList()
        : [];

    public async Task AppendAsync(IReadOnlyCollection<LogEntry> entries, long maxBytes, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(directory);
        if (_current is null || _count >= EntriesPerFile)
        {
            _current = Path.Combine(directory, $"spool-{DateTime.UtcNow:yyyyMMddHHmmssfffffff}-{Guid.NewGuid():N}.jsonl");
            _count = 0;
        }
        await File.AppendAllLinesAsync(_current, entries.Select(entry => JsonSerializer.Serialize(entry)), cancellationToken);
        _count += entries.Count;

        // Oldest files go first when the limit is reached; the newest is always kept.
        var files = Files();
        var total = files.Sum(file => file.Length);
        foreach (var file in files.Take(files.Count - 1))
        {
            if (total <= maxBytes)
                break;
            total -= file.Length;
            file.Delete();
            Interlocked.Increment(ref _discardedFiles);
        }
    }

    public async Task<List<LogEntry>> ReadAsync(FileInfo file, CancellationToken cancellationToken)
    {
        _current = null;
        var entries = new List<LogEntry>();
        foreach (var line in await File.ReadAllLinesAsync(file.FullName, cancellationToken))
        {
            try
            {
                if (JsonSerializer.Deserialize<LogEntry>(line) is { } entry)
                    entries.Add(entry);
            }
            catch (JsonException)
            {
                // A crash can leave half a line; the rest of the file is still good.
            }
        }
        return entries;
    }
}
