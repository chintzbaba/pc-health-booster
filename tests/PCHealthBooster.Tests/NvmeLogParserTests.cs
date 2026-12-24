using System.Buffers.Binary;
using PCHealthBooster.Services;

namespace PCHealthBooster.Tests;

public class NvmeLogParserTests
{
    private static byte[] BuildReply(uint dataOffset = 40, uint dataLength = 512, bool empty = false)
    {
        var reply = new byte[NvmeHealthLog.BufferSize];
        BinaryPrimitives.WriteUInt32LittleEndian(reply.AsSpan(24), dataOffset);
        BinaryPrimitives.WriteUInt32LittleEndian(reply.AsSpan(28), dataLength);
        if (empty) return reply;
        var log = reply.AsSpan(48);
        BinaryPrimitives.WriteUInt16LittleEndian(log[1..], 310);
        log[3] = 100; log[4] = 10; log[5] = 7;
        BinaryPrimitives.WriteInt64LittleEndian(log[112..], 1234);
        BinaryPrimitives.WriteInt64LittleEndian(log[128..], 5678);
        return reply;
    }

    [Fact]
    public void Reply_IsReadAtTheDocumentedOffsets()
    {
        var log = NvmeHealthLog.FromReply(BuildReply());

        Assert.Equal(new NvmeHealthLog(0, 310, 100, 10, 7, 1234, 5678), log);
        Assert.Equal(36.85, log!.TemperatureCelsius!.Value, 2);
    }

    [Fact]
    public void Query_MatchesTheWindowsStructLayout()
    {
        var query = NvmeHealthLog.BuildQuery(50);
        uint At(int offset) => BinaryPrimitives.ReadUInt32LittleEndian(query.AsSpan(offset));

        Assert.Equal(560, query.Length);
        Assert.Equal((50u, 0u, 3u, 2u, 2u, 40u, 512u), (At(0), At(4), At(8), At(12), At(16), At(24), At(28)));
    }

    [Theory]
    [InlineData(41u, 512u)]          // would run past the end
    [InlineData(0u, 512u)]           // overlaps the header
    [InlineData(uint.MaxValue, 512u)]
    [InlineData(40u, 0u)]
    public void MalformedReply_IsRejected(uint offset, uint length) =>
        Assert.Null(NvmeHealthLog.FromReply(BuildReply(offset, length)));

    [Fact]
    public void EmptyReply_IsNotReportedAsAPerfectDrive() =>
        Assert.Null(NvmeHealthLog.FromReply(BuildReply(empty: true)));
}
