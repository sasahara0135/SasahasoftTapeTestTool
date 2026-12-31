using System.Buffers.Binary;

namespace SasahasoftTapeTestTool
{
    internal sealed record TapeVolumeInfo(Guid ArchiveId, int Volume, string? SourcePath);

    internal static class TapeVolumeInformation
    {
        /// <summary>巻ヘッダーを検証し、アーカイブ ID、巻番号、保存元を読み取る。</summary>
        internal static TapeVolumeInfo Parse(ReadOnlySpan<byte> header)
        {
            if (header.Length < 28 || !ArchiveMetadata.IsMultiVolumeHeader(header))
                throw new InvalidDataException("有効な巻ヘッダーがありません。");
            var info = new TapeVolumeInfo(new Guid(header.Slice(8, 16)), BinaryPrimitives.ReadInt32LittleEndian(header.Slice(24, 4)), ArchiveMetadata.ReadVolumeSourcePath(header));
            if (info.Volume < 1)
                throw new InvalidDataException("巻番号が不正です。");
            return info;
        }
    }
}
