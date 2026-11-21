using System.Text;

namespace Pipely.Nodes;

/// <summary>Size limits from the spec: 10 MB per item, 1 MB of captured script output per node.</summary>
internal static class Limits
{
    public const int MaxItemBytes = 10 * 1024 * 1024;
    public const int MaxCapturedOutputBytes = 1024 * 1024;

    /// <summary>Reads at most <paramref name="maxBytes"/> as UTF-8; reports whether the stream had more.</summary>
    public static async Task<(string Text, bool Truncated)> ReadBoundedAsync(Stream stream, int maxBytes, CancellationToken ct)
    {
        var buffer = new byte[maxBytes + 1];
        var total = 0;
        int read;
        while (total < buffer.Length && (read = await stream.ReadAsync(buffer.AsMemory(total), ct)) > 0)
        {
            total += read;
        }

        var truncated = total > maxBytes;
        return (Encoding.UTF8.GetString(buffer, 0, Math.Min(total, maxBytes)), truncated);
    }
}
