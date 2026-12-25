namespace AtPet.Bridge.Packing;

internal static class PngFormat
{
    static readonly uint[] CrcTable = [.. Enumerable.Range(0, 256).Select(value =>
    {
        uint crc = (uint)value;
        for (int bit = 0; bit < 8; bit++) crc = (crc & 1) != 0 ? crc >> 1 ^ 0xEDB88320 : crc >> 1;
        return crc;
    })];

    public static ReadOnlySpan<byte> Signature => [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>The checksum at the end of a chunk, over its type and its content.</summary>
    public static uint Checksum(ReadOnlySpan<byte> bytes)
    {
        uint crc = uint.MaxValue;
        foreach (byte value in bytes) crc = CrcTable[(byte)(crc ^ value)] ^ crc >> 8;
        return ~crc;
    }

    /// <summary>The Paeth predictor: whichever neighbour is closest to left + above - diagonal.</summary>
    public static byte Predict(byte left, byte above, byte diagonal)
    {
        int estimate = left + above - diagonal;
        int toLeft = Math.Abs(estimate - left), toAbove = Math.Abs(estimate - above), toDiagonal = Math.Abs(estimate - diagonal);
        return toLeft <= toAbove && toLeft <= toDiagonal ? left : toAbove <= toDiagonal ? above : diagonal;
    }
}
