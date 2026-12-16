namespace SanfBox.Domain.Importing;

/// <summary>
/// Reading an upload without trusting it to be the size it claims. A declared length over the cap is refused before a
/// byte is read; an upload that declares nothing is read in chunks and stops the moment the cap is passed, so a chunked
/// body cannot allocate its way through the process. The answer is the bytes, or null when the upload is too big.
/// </summary>
public static class BoundedRead
{
    private const int Chunk = 81920;

    public static async Task<byte[]?> ReadAsync(Stream source, long maxBytes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);

        if (maxBytes <= 0)
        {
            return null;
        }

        // A stream that says how long it is can be refused without reading anything at all.
        if (source.CanSeek && source.Length - source.Position > maxBytes)
        {
            return null;
        }

        using var buffer = new MemoryStream();
        var chunk = new byte[Chunk];

        while (true)
        {
            var read = await source.ReadAsync(chunk, cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                return buffer.ToArray();
            }

            // Checked before the write, so the allocation never goes past the cap by more than one chunk.
            if (buffer.Length + read > maxBytes)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }
    }
}
