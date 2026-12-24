using System.Buffers.Binary;

namespace PCHealthBooster.Services;

/// <summary>The fields we use from the NVMe SMART / Health Information log (page 0x02).</summary>
internal sealed record NvmeHealthLog(byte CriticalWarning, int TemperatureKelvin, byte AvailableSpare,
    byte SpareThreshold, byte PercentageUsed, long PowerCycles, long PowerOnHours)
{
    public const int Size = 512;
    private const int QueryHeader = 8;          // PropertyId + QueryType, or Version + Size in the reply
    private const int ProtocolDataSize = 40;    // sizeof(STORAGE_PROTOCOL_SPECIFIC_DATA)
    public const int BufferSize = QueryHeader + ProtocolDataSize + Size;

    public double? TemperatureCelsius => TemperatureKelvin > 0 ? TemperatureKelvin - 273.15 : null;

    public static NvmeHealthLog Parse(ReadOnlySpan<byte> log)
    {
        if (log.Length < Size) throw new ArgumentException("NVMe health log must be 512 bytes.", nameof(log));
        return new NvmeHealthLog(log[0], BinaryPrimitives.ReadUInt16LittleEndian(log[1..]), log[3], log[4], log[5],
            BinaryPrimitives.ReadInt64LittleEndian(log[112..]), BinaryPrimitives.ReadInt64LittleEndian(log[128..]));
    }

    /// <summary>Builds the STORAGE_PROPERTY_QUERY input buffer.</summary>
    public static byte[] BuildQuery(uint propertyId)
    {
        var buffer = new byte[BufferSize];
        void Write(int offset, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), value);
        Write(0, propertyId);
        Write(8, 3);                    // ProtocolTypeNvme
        Write(12, 2);                   // NVMeDataTypeLogPage
        Write(16, 0x02);                // SMART / Health log
        Write(24, ProtocolDataSize);    // data offset, relative to the protocol-specific struct
        Write(28, Size);
        return buffer;
    }

    /// <summary>Extracts the log from a STORAGE_PROTOCOL_DATA_DESCRIPTOR reply; null if the reply is malformed or empty.</summary>
    public static NvmeHealthLog? FromReply(byte[] reply)
    {
        if (reply.Length < QueryHeader + ProtocolDataSize) return null;
        var offset = BinaryPrimitives.ReadUInt32LittleEndian(reply.AsSpan(24));
        var length = BinaryPrimitives.ReadUInt32LittleEndian(reply.AsSpan(28));
        if (offset < ProtocolDataSize || length < Size || QueryHeader + (long)offset + Size > reply.Length) return null;
        var log = reply.AsSpan(QueryHeader + (int)offset, Size);
        return log.IndexOfAnyExcept((byte)0) < 0 ? null : Parse(log);
    }
}
