using System.Buffers.Binary;
using System.Text;

namespace SasahasoftTapeTestTool
{
    public partial class Form1
    {
        private static readonly byte[] ArchiveMetadataMagic = "SSTGZM02"u8.ToArray();
        private static readonly byte[] MultiVolumeMetadataMagic = "SSTMVOL2"u8.ToArray();
        private static readonly UTF8Encoding MetadataEncoding = new(false, true);
        private const int MaximumSourcePathBytes = 32768;

        private static byte[] EncodeSourcePath(string sourcePath)
        {
            var bytes = MetadataEncoding.GetBytes(Path.GetFullPath(sourcePath));
            if (bytes.Length == 0 || bytes.Length > MaximumSourcePathBytes)
            {
                throw new InvalidDataException("保存元パスが長すぎるため、アーカイブヘッダーに記録できません。");
            }

            return bytes;
        }

        private static byte[] BuildSourceMetadataHeader(string sourcePath, int blockSize, int bufferSize)
        {
            var pathBytes = EncodeSourcePath(sourcePath);
            var length = checked(16 + pathBytes.Length);
            if (blockSize > 1)
            {
                length = checked((length + blockSize - 1) / blockSize * blockSize);
            }

            if (length > bufferSize)
            {
                throw new InvalidDataException("保存元パスを記録するため、テープのバッファサイズを大きくしてください。");
            }

            var header = new byte[length];
            ArchiveMetadataMagic.CopyTo(header, 0);
            BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(8, 4), length);
            BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(12, 4), pathBytes.Length);
            pathBytes.CopyTo(header, 16);
            return header;
        }

        private static byte[] BuildVolumeMetadataHeader(Guid archiveId, int volume, byte[] sourcePath, int blockSize, int bufferSize)
        {
            var length = checked(32 + sourcePath.Length);
            if (blockSize > 1)
            {
                length = checked((length + blockSize - 1) / blockSize * blockSize);
            }

            if (length > bufferSize)
            {
                throw new InvalidDataException("保存元パスを記録するため、テープのバッファサイズを大きくしてください。");
            }

            var header = new byte[length];
            MultiVolumeMetadataMagic.CopyTo(header, 0);
            archiveId.TryWriteBytes(header.AsSpan(8, 16));
            BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(24, 4), volume);
            BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(28, 4), sourcePath.Length);
            sourcePath.CopyTo(header, 32);
            return header;
        }

        private static string ReadSourcePath(ReadOnlySpan<byte> buffer, int offset, int length)
        {
            if (length <= 0 || length > MaximumSourcePathBytes || offset < 0 || offset > buffer.Length - length)
            {
                throw new InvalidDataException("保存元情報のヘッダー長が不正です。");
            }

            try
            {
                return MetadataEncoding.GetString(buffer.Slice(offset, length));
            }
            catch (DecoderFallbackException ex)
            {
                throw new InvalidDataException("保存元情報の文字列が不正です。", ex);
            }
        }

        private static bool TryReadSourceMetadataHeader(Stream stream, out string? sourcePath)
        {
            var start = stream.Position;
            sourcePath = null;
            Span<byte> prefix = stackalloc byte[16];
            var read = stream.ReadAtLeast(prefix, prefix.Length, throwOnEndOfStream: false);
            if (read < 8 || !prefix[..8].SequenceEqual(ArchiveMetadataMagic))
            {
                stream.Position = start;
                return false;
            }

            if (read != prefix.Length)
            {
                throw new InvalidDataException("保存元情報のヘッダーが途中で終了しています。");
            }

            var headerLength = BinaryPrimitives.ReadInt32LittleEndian(prefix[8..12]);
            var pathLength = BinaryPrimitives.ReadInt32LittleEndian(prefix[12..16]);
            if (headerLength < 16 || headerLength > 16 * 1024 * 1024 || pathLength <= 0 || pathLength > MaximumSourcePathBytes || pathLength > headerLength - 16)
            {
                throw new InvalidDataException("保存元情報のヘッダー長が不正です。");
            }

            var pathBytes = new byte[pathLength];
            stream.ReadExactly(pathBytes);
            sourcePath = ReadSourcePath(pathBytes, 0, pathLength);
            var remaining = headerLength - 16 - pathLength;
            if (remaining > stream.Length - stream.Position)
            {
                throw new InvalidDataException("保存元情報のヘッダーが途中で終了しています。");
            }

            stream.Position += remaining;
            return true;
        }

        private static string? ReadVolumeSourcePath(ReadOnlySpan<byte> header)
        {
            if (header.Length < 8 || !header[..8].SequenceEqual(MultiVolumeMetadataMagic))
            {
                return null;
            }

            if (header.Length < 32)
            {
                throw new InvalidDataException("巻ヘッダーの保存元情報が途中で終了しています。");
            }

            var length = BinaryPrimitives.ReadInt32LittleEndian(header.Slice(28, 4));
            return ReadSourcePath(header, 32, length);
        }

        private static bool IsMultiVolumeHeader(ReadOnlySpan<byte> header)
            => header.Length >= 8 && (header[..8].SequenceEqual(MultiVolumeHeaderMagic) || header[..8].SequenceEqual(MultiVolumeMetadataMagic));

        private static string ReadSourceInfoAtIndex(ITapeDevice handle, uint fileIndex, int bufferSize)
        {
            var position = GetCurrentTapePosition(handle)
                ?? throw new IOException("現在位置を保存できないため、保存元情報を読み取れません。");
            var positionMethod = position.PositionType == "Logical" ? TapeLogicalBlock : TapeAbsoluteBlock;
            try
            {
                MoveToFileIndexStart(handle, fileIndex);
                var media = GetMediaParameters(handle);
                ValidateTapeBufferSize(bufferSize, media.BlockSize);
                var buffer = new byte[bufferSize];
                var error = handle.Read(buffer, buffer.Length, out var length);
                if (error != 0 && error != ErrorFilemarkDetected && error != ErrorNoDataDetected && error != ErrorEndOfMedia)
                {
                    throw CreateDetailedWin32Exception(error, "保存元情報の読み込みに失敗しました。バッファサイズも確認してください。");
                }

                if (length == 0)
                {
                    return "情報なし";
                }

                if (IsMultiVolumeHeader(buffer.AsSpan(0, length)))
                {
                    return ReadVolumeSourcePath(buffer.AsSpan(0, length)) ?? "情報なし (旧形式)";
                }

                using var stream = new MemoryStream(buffer, 0, length, writable: false);
                return TryReadSourceMetadataHeader(stream, out var sourcePath)
                    ? sourcePath!
                    : "情報なし (旧形式または単一ファイル)";
            }
            finally
            {
                var status = SetTapePositionStatus(handle, positionMethod, position.Partition, (uint)position.Block, (uint)(position.Block >> 32));
                EnsureTapeStatusSuccess(status, "保存元情報の確認後にテープ位置を復元できませんでした。テープ位置を確認してください。");
            }
        }
    }
}
