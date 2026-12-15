using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Formats.Tar;

namespace SasahasoftTapeTestTool
{
    public partial class Form1
    {
        /// <summary>tar生成結果を一時ファイルにせず、検証可能なレコードに分けて複数巻へ直接書き込む。</summary>
        private TapeWriteStatistics WriteMultiVolumeTarArchiveStreaming(
            SafeFileHandle handle,
            string sourceDirectoryPath,
            int bufferSize,
            Action<long>? progressCallback,
            Func<int, bool> requestNextTape,
            CancellationToken cancellationToken)
        {
            var media = GetMediaParameters(handle);
            ValidateTapeBufferSize(bufferSize, media.BlockSize);
            var blockSize = media.BlockSize > 1 ? checked((int)media.BlockSize) : 1;
            using var tapeStream = new MultiVolumeTarWriteStream(
                handle,
                bufferSize,
                blockSize,
                Guid.NewGuid(),
                requestNextTape,
                progressCallback,
                cancellationToken);

            TarFile.CreateFromDirectory(sourceDirectoryPath, tapeStream, includeBaseDirectory: true);
            tapeStream.Complete();
            return tapeStream.GetWriteStatistics();
        }

        /// <summary>tarデータを一定サイズのチェックサム付き物理レコードとしてテープへ送る。</summary>
        private sealed class MultiVolumeTarWriteStream : Stream
        {
            private readonly SafeFileHandle _handle;
            private readonly int _blockSize;
            private readonly byte[] _payloadBuffer;
            private readonly Guid _archiveId;
            private readonly Func<int, bool> _requestNextTape;
            private readonly Action<long>? _progressCallback;
            private readonly CancellationToken _cancellationToken;
            private int _payloadCount;
            private int _volume = 1;
            private long _sequence;
            private long _payloadBytes;
            private long _writeCalls;
            private long _totalTapeBytes;
            private int _minimumWriteSize = int.MaxValue;
            private int _maximumWriteSize;
            private long _nextProgress = IoProgressReportIntervalBytes;
            private bool _completed;

            public MultiVolumeTarWriteStream(
                SafeFileHandle handle,
                int bufferSize,
                int blockSize,
                Guid archiveId,
                Func<int, bool> requestNextTape,
                Action<long>? progressCallback,
                CancellationToken cancellationToken)
            {
                _handle = handle;
                _blockSize = blockSize;
                _archiveId = archiveId;
                _requestNextTape = requestNextTape;
                _progressCallback = progressCallback;
                _cancellationToken = cancellationToken;

                var payloadCapacity = bufferSize - MultiVolumeRecordHeaderLength;
                if (blockSize > 1)
                {
                    var maximumRecordLength = bufferSize / blockSize * blockSize;
                    var alignedHeaderLength = (MultiVolumeRecordHeaderLength + blockSize - 1) / blockSize * blockSize;
                    payloadCapacity = maximumRecordLength - alignedHeaderLength;
                }

                if (payloadCapacity <= 0)
                {
                    throw new ArgumentException("バッファサイズが複数巻tarのレコードヘッダーに対して小さすぎます。");
                }

                _payloadBuffer = new byte[payloadCapacity];
                WriteVolumeHeader();
            }

            public override bool CanRead => false;
            public override bool CanSeek => false;
            public override bool CanWrite => !_completed;
            public override long Length => throw new NotSupportedException();
            public override long Position
            {
                get => throw new NotSupportedException();
                set => throw new NotSupportedException();
            }

            public override void Flush()
            {
                ThrowIfCompleted();
                FlushPayloadRecord();
            }

            public override void Write(byte[] buffer, int offset, int count)
            {
                ArgumentNullException.ThrowIfNull(buffer);
                ArgumentOutOfRangeException.ThrowIfNegative(offset);
                ArgumentOutOfRangeException.ThrowIfNegative(count);
                if (offset > buffer.Length - count)
                {
                    throw new ArgumentException("書き込み範囲がバッファーの範囲外です。");
                }

                Write(buffer.AsSpan(offset, count));
            }

            public override void Write(ReadOnlySpan<byte> buffer)
            {
                ThrowIfCompleted();
                while (!buffer.IsEmpty)
                {
                    _cancellationToken.ThrowIfCancellationRequested();
                    var copyLength = Math.Min(buffer.Length, _payloadBuffer.Length - _payloadCount);
                    buffer[..copyLength].CopyTo(_payloadBuffer.AsSpan(_payloadCount));
                    _payloadCount += copyLength;
                    buffer = buffer[copyLength..];
                    if (_payloadCount == _payloadBuffer.Length)
                    {
                        FlushPayloadRecord();
                    }
                }
            }

            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();

            public void Complete()
            {
                ThrowIfCompleted();
                FlushPayloadRecord();
                WriteEndRecord();
                _completed = true;
                _progressCallback?.Invoke(_payloadBytes);
            }

            public TapeWriteStatistics GetWriteStatistics()
                => new(_writeCalls, _writeCalls == 0 ? 0 : _minimumWriteSize, _maximumWriteSize, _totalTapeBytes);

            private void FlushPayloadRecord()
            {
                if (_payloadCount == 0)
                {
                    return;
                }

                var payload = _payloadBuffer.AsSpan(0, _payloadCount).ToArray();
                WriteDataRecordWithRetry(payload);
                _payloadBytes += payload.Length;
                _sequence++;
                _payloadCount = 0;
                if (_progressCallback is not null && _payloadBytes >= _nextProgress)
                {
                    _progressCallback(_payloadBytes);
                    _nextProgress = ((_payloadBytes / IoProgressReportIntervalBytes) + 1) * IoProgressReportIntervalBytes;
                }
            }

            private void WriteDataRecordWithRetry(byte[] payload)
            {
                while (true)
                {
                    _cancellationToken.ThrowIfCancellationRequested();
                    var raw = new byte[MultiVolumeRecordHeaderLength + payload.Length];
                    MultiVolumeDataMagic.CopyTo(raw, 0);
                    _archiveId.TryWriteBytes(raw.AsSpan(8, 16));
                    System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(24, 4), _volume);
                    System.Buffers.Binary.BinaryPrimitives.WriteInt64LittleEndian(raw.AsSpan(28, 8), _sequence);
                    System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(36, 4), payload.Length);
                    SHA256.HashData(payload, raw.AsSpan(40, 32));
                    payload.CopyTo(raw, MultiVolumeRecordHeaderLength);

                    if (TryWritePhysicalRecord(PadMultiVolumeRecord(raw, _blockSize)))
                    {
                        return;
                    }

                    AdvanceToNextTape();
                    WriteVolumeHeader();
                }
            }

            private void WriteVolumeHeader()
            {
                while (true)
                {
                    var raw = new byte[28];
                    MultiVolumeHeaderMagic.CopyTo(raw, 0);
                    _archiveId.TryWriteBytes(raw.AsSpan(8, 16));
                    System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(24, 4), _volume);
                    if (TryWritePhysicalRecord(PadMultiVolumeRecord(raw, _blockSize)))
                    {
                        return;
                    }

                    AdvanceToNextTape();
                }
            }

            private void WriteEndRecord()
            {
                while (true)
                {
                    var raw = new byte[28];
                    MultiVolumeEndMagic.CopyTo(raw, 0);
                    _archiveId.TryWriteBytes(raw.AsSpan(8, 16));
                    System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(24, 4), _volume);
                    if (TryWritePhysicalRecord(PadMultiVolumeRecord(raw, _blockSize)))
                    {
                        return;
                    }

                    AdvanceToNextTape();
                    WriteVolumeHeader();
                }
            }

            private static byte[] PadMultiVolumeRecord(byte[] raw, int blockSize)
            {
                if (blockSize <= 1)
                {
                    return raw;
                }

                var remainder = raw.Length % blockSize;
                if (remainder == 0)
                {
                    return raw;
                }

                var paddedLength = checked(raw.Length + (blockSize - remainder));
                var padded = new byte[paddedLength];
                Buffer.BlockCopy(raw, 0, padded, 0, raw.Length);
                return padded;
            }

            private bool TryWritePhysicalRecord(byte[] record)
            {
                if (WriteFile(_handle, record, (uint)record.Length, out var written, nint.Zero))
                {
                    if (written != record.Length)
                    {
                        throw new IOException("テープへのレコード書き込みサイズが一致しませんでした。");
                    }

                    _writeCalls++;
                    _totalTapeBytes += written;
                    _minimumWriteSize = Math.Min(_minimumWriteSize, checked((int)written));
                    _maximumWriteSize = Math.Max(_maximumWriteSize, checked((int)written));
                    return true;
                }

                var error = Marshal.GetLastWin32Error();
                if (error == ErrorEndOfMedia)
                {
                    return false;
                }

                throw CreateDetailedWin32Exception(error, "複数巻tarレコードの書き込みに失敗しました。");
            }

            private void AdvanceToNextTape()
            {
                _cancellationToken.ThrowIfCancellationRequested();
                var nextVolume = checked(_volume + 1);
                if (!_requestNextTape(nextVolume))
                {
                    throw new OperationCanceledException(_cancellationToken);
                }

                RewindTape(_handle);
                var media = GetMediaParameters(_handle);
                ValidateTapeBufferSize(_payloadBuffer.Length + MultiVolumeRecordHeaderLength, media.BlockSize);
                var replacementBlockSize = media.BlockSize > 1 ? checked((int)media.BlockSize) : 1;
                if (replacementBlockSize != _blockSize)
                {
                    throw new IOException($"交換後の媒体BlockSize ({media.BlockSize}) が元の媒体 ({_blockSize}) と異なるため、安全のため中止しました。");
                }

                _volume = nextVolume;
            }

            private void ThrowIfCompleted()
            {
                ObjectDisposedException.ThrowIf(_completed, this);
                _cancellationToken.ThrowIfCancellationRequested();
            }

            protected override void Dispose(bool disposing)
            {
                // Complete is explicit: disposal must never emit a partial archive or hide an earlier exception.
                base.Dispose(disposing);
            }
        }
    }
}
