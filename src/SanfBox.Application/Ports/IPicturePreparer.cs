namespace SanfBox.Application.Ports;

/// <summary>
/// Brings a shop's picture down to what a printed pack can show. A shop can publish hundreds of
/// full-size photographs, and holding them all at full size is what runs a pack out of memory.
/// </summary>
public interface IPicturePreparer
{
    /// <summary>The same picture, smaller and in one format. The original is returned if it cannot be read.</summary>
    byte[] Prepare(byte[] original);
}
