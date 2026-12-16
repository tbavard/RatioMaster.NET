namespace RatioMaster.Services;

public static class ByteSize
{
    public static string Format(long bytes) => RatioMaster.Core.ByteSize.Format(bytes);
}
