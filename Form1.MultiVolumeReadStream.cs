using Microsoft.Win32.SafeHandles;
using System.ComponentModel;
using System.Formats.Tar;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace SasahasoftTapeTestTool
{
    public partial class Form1
    {
        /// <summary>複数巻tarはテープからtar展開へ直接ストリーミングし、旧単巻形式だけ一時ファイルへ退避する。</summary>
        private (long BytesRead, string Format) RestoreArchiveFromTape(
            SafeFileHandle handle,
            string destinationDirectoryPath,
            int bufferSize,
            Action<long>? progressCallback,
            Func<int, bool> requestNextTape,
            Action<bool> reportMediaExchangeSupport,
            CancellationToken cancellationToken)
        {
            var media = GetMediaParameters(handle);
            ValidateTapeBufferSize(bufferSize, media.BlockSize);
            var blockSize = media.BlockSize > 1 ? checked((int)media.BlockSize) : 1;
            var firstBuffer = new byte[bufferSize];
            cancellationToken.ThrowIfCancellationRequested();
            var firstOk = ReadFile(handle, firstBuffer, (uint)firstBuffer.Length, out var firstReadBytes, nint.Zero);
            var firstError = firstOk ? 0 : Marshal.GetLastWin32Error();
            var firstRead = checked((int)firstReadBytes);

            if (firstRead >= 28 && firstBuffer.AsSpan(0, 8).SequenceEqual(MultiVolumeHeaderMagic))
            {
                var archiveId = new Guid(firstBuffer.AsSpan(8, 16));
                var volume = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(firstBuffer.AsSpan(24, 4));
                if (volume != 1)
                {
                    throw new InvalidDataException($"先頭巻の番号が不正です。期待値=1, 読取値={volume}");
                }

                reportMediaExchangeSupport(true);
                using var archiveStream = new MultiVolumeTarReadStream(
                    handle,
                    bufferSize,
                    blockSize,
                    archiveId,
                    requestNextTape,
                    progressCallback,
                    cancellationToken);
                Directory.CreateDirectory(destinationDirectoryPath);
                TarFile.ExtractToDirectory(archiveStream, destinationDirectoryPath, overwriteFiles: true);
                var drainBuffer = new byte[81920];
                while (archiveStream.Read(drainBuffer, 0, drainBuffer.Length) > 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                if (!archiveStream.HasReachedEndRecord)
                {
                    throw new InvalidDataException("複数巻tarの終了レコードに到達する前に展開が終了しました。");
                }

                return (archiveStream.TotalPayloadBytes, "tar");
            }

            // 旧形式(通常ファイル、従来tar.gz/tar)は既存互換のため一時ファイルへ退避する。
            if (firstRead == 0)
            {
                if (firstError != 0)
                {
                    throw new Win32Exception(firstError, "テープからアーカイブを読み込めませんでした。");
                }

                throw new InvalidDataException("テープ上にアーカイブデータがありません。");
            }

            reportMediaExchangeSupport(false);
            var legacyPath = Path.Combine(Path.GetTempPath(), $"SasahosoftTape_LegacyRestore_{Guid.NewGuid():N}.tmp");
            try
            {
                using (var output = new FileStream(legacyPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    output.Write(firstBuffer, 0, firstRead);
                    long total = firstRead;
                    if (firstError == 0)
                    {
                        var buffer = new byte[bufferSize];
                        while (true)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            var ok = ReadFile(handle, buffer, (uint)buffer.Length, out var readBytes, nint.Zero);
                            if (readBytes > 0)
                            {
                                output.Write(buffer, 0, checked((int)readBytes));
                                total += readBytes;
                            }

                            if (!ok)
                            {
                                var error = Marshal.GetLastWin32Error();
                                if (error is ErrorFilemarkDetected or ErrorNoDataDetected or ErrorEndOfMedia)
                                {
                                    break;
                                }

                                throw new Win32Exception(error, "旧形式アーカイブのテープ読み込みに失敗しました。");
                            }

                            if (readBytes == 0)
                            {
                                break;
                            }
                        }
                    }

                    progressCallback?.Invoke(total);
                }

                return (new FileInfo(legacyPath).Length, ExtractArchiveToDirectory(legacyPath, destinationDirectoryPath));
            }
            finally
            {
                DeleteTemporaryFileIfExists(legacyPath);
            }
        }

        /// <summary>物理レコードを検証し、複数巻tarのデータ部分だけを連続した読取ストリームとして公開する。</summary>
        private sealed class MultiVolumeTarReadStream : Stream
        {
            private readonly SafeFileHandle _handle;
            private readonly byte[] _recordBuffer;
            private readonly int _blockSize;
            private readonly Guid _archiveId;
            private readonly Func<int, bool> _requestNextTape;
            private readonly Action<long>? _progressCallback;
            private readonly CancellationToken _cancellationToken;
            private int _volume = 1;
            private long _expectedSequence;
            private int _payloadOffset;
            private int _payloadLength;
            private bool _endRecordRead;

            public MultiVolumeTarReadStream(
                SafeFileHandle handle,
                int bufferSize,
                int blockSize,
                Guid archiveId,
                Func<int, bool> requestNextTape,
                Action<long>? progressCallback,
                CancellationToken cancellationToken)
            {
                _handle = handle;
                _recordBuffer = new byte[bufferSize];
                _blockSize = blockSize;
                _archiveId = archiveId;
                _requestNextTape = requestNextTape;
                _progressCallback = progressCallback;
                _cancellationToken = cancellationToken;
            }

            public long TotalPayloadBytes { get; private set; }
            public bool HasReachedEndRecord => _endRecordRead;
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position
            {
                get => throw new NotSupportedException();
                set => throw new NotSupportedException();
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                ArgumentNullException.ThrowIfNull(buffer);
                ArgumentOutOfRangeException.ThrowIfNegative(offset);
                ArgumentOutOfRangeException.ThrowIfNegative(count);
                if (offset > buffer.Length - count)
                {
                    throw new ArgumentException("読み込み範囲がバッファーの範囲外です。");
                }

                return Read(buffer.AsSpan(offset, count));
            }

            public override int Read(Span<byte> destination)
            {
                _cancellationToken.ThrowIfCancellationRequested();
                var totalCopied = 0;
                while (!destination.IsEmpty)
                {
                    if (_payloadOffset == _payloadLength)
                    {
                        if (_endRecordRead || !LoadNextPayloadRecord())
                        {
                            break;
                        }
                    }

                    var copyLength = Math.Min(destination.Length, _payloadLength - _payloadOffset);
                    _recordBuffer.AsSpan(_payloadOffset, copyLength).CopyTo(destination);
                    destination = destination[copyLength..];
                    _payloadOffset += copyLength;
                    totalCopied += copyLength;
                    TotalPayloadBytes += copyLength;
                    _progressCallback?.Invoke(TotalPayloadBytes);
                }

                return totalCopied;
            }

            public override void Flush() => throw new NotSupportedException();
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

            private bool LoadNextPayloadRecord()
            {
                while (true)
                {
                    _cancellationToken.ThrowIfCancellationRequested();
                    var ok = ReadFile(_handle, _recordBuffer, (uint)_recordBuffer.Length, out var readBytes, nint.Zero);
                    var read = checked((int)readBytes);
                    var error = ok ? 0 : Marshal.GetLastWin32Error();
                    if (error == ErrorEndOfMedia)
                    {
                        AdvanceToNextTape();
                        continue;
                    }

                    if (error is ErrorFilemarkDetected or ErrorNoDataDetected)
                    {
                        throw new InvalidDataException("複数巻tarの終了レコードより前に媒体終端へ到達しました。");
                    }

                    if (error != 0)
                    {
                        throw new Win32Exception(error, "複数巻tarレコードの読み込みに失敗しました。");
                    }

                    if (!ok || read == 0)
                    {
                        throw new InvalidDataException("複数巻tarのレコードを読み込めませんでした。");
                    }

                    if (read >= 28 && _recordBuffer.AsSpan(0, 8).SequenceEqual(MultiVolumeHeaderMagic))
                    {
                        ValidateVolumeHeader(read);
                        continue;
                    }

                    if (read >= 28 && _recordBuffer.AsSpan(0, 8).SequenceEqual(MultiVolumeEndMagic))
                    {
                        if (new Guid(_recordBuffer.AsSpan(8, 16)) != _archiveId || System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(_recordBuffer.AsSpan(24, 4)) != _volume)
                        {
                            throw new InvalidDataException("複数巻tarの終了レコードが一致しません。");
                        }

                        _endRecordRead = true;
                        _progressCallback?.Invoke(TotalPayloadBytes);
                        return false;
                    }

                    if (read < MultiVolumeRecordHeaderLength || !_recordBuffer.AsSpan(0, 8).SequenceEqual(MultiVolumeDataMagic))
                    {
                        throw new InvalidDataException("複数巻tarのデータレコード形式が不正です。");
                    }

                    var id = new Guid(_recordBuffer.AsSpan(8, 16));
                    var volume = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(_recordBuffer.AsSpan(24, 4));
                    var sequence = System.Buffers.Binary.BinaryPrimitives.ReadInt64LittleEndian(_recordBuffer.AsSpan(28, 8));
                    var payloadLength = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(_recordBuffer.AsSpan(36, 4));
                    if (id != _archiveId || volume != _volume || sequence != _expectedSequence || payloadLength <= 0 || payloadLength > read - MultiVolumeRecordHeaderLength)
                    {
                        throw new InvalidDataException("複数巻tarのデータレコード順序または長さが不正です。");
                    }

                    Span<byte> digest = stackalloc byte[32];
                    SHA256.HashData(_recordBuffer.AsSpan(MultiVolumeRecordHeaderLength, payloadLength), digest);
                    if (!CryptographicOperations.FixedTimeEquals(digest, _recordBuffer.AsSpan(40, 32)))
                    {
                        throw new InvalidDataException("複数巻tarのデータレコード検証に失敗しました。");
                    }

                    _expectedSequence++;
                    _payloadOffset = MultiVolumeRecordHeaderLength;
                    _payloadLength = MultiVolumeRecordHeaderLength + payloadLength;
                    return true;
                }
            }

            private void AdvanceToNextTape()
            {
                var nextVolume = checked(_volume + 1);
                if (!_requestNextTape(nextVolume))
                {
                    throw new OperationCanceledException(_cancellationToken);
                }

                RewindTape(_handle);
                var media = GetMediaParameters(_handle);
                ValidateTapeBufferSize(_recordBuffer.Length, media.BlockSize);
                var replacementBlockSize = media.BlockSize > 1 ? checked((int)media.BlockSize) : 1;
                if (replacementBlockSize != _blockSize)
                {
                    throw new IOException($"交換後の媒体BlockSize ({media.BlockSize}) が元の媒体 ({_blockSize}) と異なるため、安全のため中止しました。");
                }

                _volume = nextVolume;
                var ok = ReadFile(_handle, _recordBuffer, (uint)_recordBuffer.Length, out var readBytes, nint.Zero);
                var read = checked((int)readBytes);
                var error = ok ? 0 : Marshal.GetLastWin32Error();
                if (error != 0 || read < 28)
                {
                    throw new InvalidDataException("交換後のテープから巻ヘッダーを読み込めませんでした。");
                }

                ValidateVolumeHeader(read);
            }

            private void ValidateVolumeHeader(int read)
            {
                if (read < 28 || !_recordBuffer.AsSpan(0, 8).SequenceEqual(MultiVolumeHeaderMagic))
                {
                    throw new InvalidDataException("交換後のテープに有効な巻ヘッダーがありません。");
                }

                var archiveId = new Guid(_recordBuffer.AsSpan(8, 16));
                var volume = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(_recordBuffer.AsSpan(24, 4));
                if (archiveId != _archiveId || volume != _volume)
                {
                    throw new InvalidDataException($"巻ヘッダーが連続していません。期待巻={_volume}, 読取巻={volume}");
                }
            }
        }
    }
}
