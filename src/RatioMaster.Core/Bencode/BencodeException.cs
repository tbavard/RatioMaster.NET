namespace RatioMaster.Core.Bencode;

public sealed class BencodeException(string message, int position) : FormatException($"{message} (at byte {position})")
{
    public int Position { get; } = position;
}
