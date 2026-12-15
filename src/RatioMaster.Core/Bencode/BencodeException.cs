namespace RatioMaster.Core.Bencode;

public sealed class BencodeException : FormatException
{
    public BencodeException(string message, int position)
        : base($"{message} (at byte {position})")
    {
        Position = position;
    }

    public int Position { get; }
}
