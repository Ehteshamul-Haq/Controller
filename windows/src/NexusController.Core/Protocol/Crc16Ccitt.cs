namespace NexusController.Core.Protocol;

/// <summary>
/// Zero-allocation CRC-16/CCITT-FALSE calculator (polynomial 0x1021, init 0xFFFF).
/// </summary>
public static class Crc16Ccitt
{
    private static readonly ushort[] LookupTable = CreateTable();

    private static ushort[] CreateTable()
    {
        var table = new ushort[256];
        const ushort poly = 0x1021;
        for (int i = 0; i < 256; i++)
        {
            ushort crc = (ushort)(i << 8);
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 0x8000) != 0
                    ? (ushort)((crc << 1) ^ poly)
                    : (ushort)(crc << 1);
            }
            table[i] = crc;
        }
        return table;
    }

    public static ushort Compute(ReadOnlySpan<byte> data)
    {
        ushort crc = 0xFFFF;
        for (int i = 0; i < data.Length; i++)
        {
            byte index = (byte)((crc >> 8) ^ data[i]);
            crc = (ushort)((crc << 8) ^ LookupTable[index]);
        }
        return crc;
    }
}
