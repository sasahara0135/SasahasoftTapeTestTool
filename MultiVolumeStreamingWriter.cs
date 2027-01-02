using System.Security.Cryptography;
using System.Formats.Tar;
using static SasahasoftTapeTestTool.MultiVolumeFormat;
using static SasahasoftTapeTestTool.ArchiveMetadata;
using static SasahasoftTapeTestTool.DiskFailures;

namespace SasahasoftTapeTestTool
{
    internal sealed class MultiVolumeStreamingWriter
    {
        /// <summary>テープ媒体の終端に到達した場合の Win32 エラーコード。</summary>
        private const int ErrorEndOfMedia = 1100;
        /// <summary>テープ媒体のブロックサイズを取得する処理。</summary>
        private readonly Func<ITapeDevice, uint> _getMediaBlockSize;
        /// <summary>テープバッファーサイズを検証する処理。</summary>
        private readonly Action<int, uint> _validateTapeBufferSize;
        /// <summary>交換後にテープを巻き戻す処理。</summary>
        private readonly Action<ITapeDevice> _rewindTape;
        /// <summary>テープへ単一の FileMark を書く処理。</summary>
        private readonly Action<ITapeDevice> _writeSingleFileMark;
        /// <summary>Win32 エラー詳細を含む例外を生成する処理。</summary>
        private readonly Func<int, string, IOException> _createDetailedWin32Exception;

        /// <summary>複数巻の書き込みに必要なテープ操作を設定する。</summary>
        internal MultiVolumeStreamingWriter(
            Func<ITapeDevice, uint> getMediaBlockSize,
            Action<int, uint> validateTapeBufferSize,
            Action<ITapeDevice> rewindTape,
            Action<ITapeDevice> writeSingleFileMark,
            Func<int, string, IOException> createDetailedWin32Exception)
        {
            _getMediaBlockSize = getMediaBlockSize;
            _validateTapeBufferSize = validateTapeBufferSize;
            _rewindTape = rewindTape;
            _writeSingleFileMark = writeSingleFileMark;
            _createDetailedWin32Exception = createDetailedWin32Exception;
        }

        /// <summary>tar生成結果を一時ファイルにせず複数巻へ書き込み、終端レコードとFileMarkで完了を示す。</summary>
        internal (long WriteCallCount, int MinimumWriteSize, int MaximumWriteSize, long TotalBytesWritten) WriteMultiVolumeTarArchiveStreaming(
            ITapeDevice handle,
            string sourceDirectoryPath,
            int bufferSize,
            Action<long>? progressCallback,
            Func<int, bool> requestNextTape,
            CancellationToken cancellationToken,
            Action<string, Exception, bool> reportDiskFailure,
            Action<TapeVolumeInfo, string> reportLoadedTapeInfo,
            bool includeAcl = false)
        {
            var mediaBlockSize = _getMediaBlockSize(handle);
            _validateTapeBufferSize(bufferSize, mediaBlockSize);
            var blockSize = mediaBlockSize > 1 ? checked((int)mediaBlockSize) : 1;
            using var tapeStream = new MultiVolumeTarWriteStream(
                this,
                handle,
                bufferSize,
                blockSize,
                Guid.NewGuid(),
                sourceDirectoryPath,
                requestNextTape,
                progressCallback,
                cancellationToken);
            tapeStream.VolumeWritten = info => reportLoadedTapeInfo(info, "書き込み済み");
            reportLoadedTapeInfo(tapeStream.CurrentVolumeInfo, "書き込み済み");

            CreateArchiveWithAccessSkipping(sourceDirectoryPath, tapeStream, reportDiskFailure, cancellationToken, includeAcl);
            tapeStream.Complete();
            _writeSingleFileMark(handle);
            return tapeStream.GetWriteStatistics();
        }

        /// <summary>tarデータを一定サイズのチェックサム付き物理レコードとしてテープへ送る。</summary>
        private sealed class MultiVolumeTarWriteStream : Stream
        {
            /// <summary>テープ操作を委譲するストリーミングライターの所有インスタンス。</summary>
            private readonly MultiVolumeStreamingWriter _owner;
            /// <summary>レコードを書き込むテープ操作窓口。</summary>
            private readonly ITapeDevice _handle;
            /// <summary>テープ媒体のブロックサイズ。</summary>
            private readonly int _blockSize;
            /// <summary>テープから読み書きするバッファーサイズ。</summary>
            private readonly int _bufferSize;
            /// <summary>1レコード分の tar ペイロードを保持するバッファー。</summary>
            private readonly byte[] _payloadBuffer;
            /// <summary>全巻で共有するアーカイブ識別子。</summary>
            private readonly Guid _archiveId;
            /// <summary>保存元パスを UTF-8 化したヘッダー情報。</summary>
            private readonly byte[] _sourcePathBytes;
            /// <summary>次巻への交換を要求する処理。</summary>
            private readonly Func<int, bool> _requestNextTape;
            /// <summary>書き込んだバイト数を通知する処理。</summary>
            private readonly Action<long>? _progressCallback;
            /// <summary>書き込み処理をキャンセルするトークン。</summary>
            private readonly CancellationToken _cancellationToken;
            /// <summary>現在のペイロードバッファー内の使用バイト数。</summary>
            private int _payloadCount;
            /// <summary>現在書き込んでいる巻番号。</summary>
            private int _volume = 1;
            /// <summary>現在巻のデータレコード連番。</summary>
            private long _sequence;
            /// <summary>現在までにバッファーへ追加したペイロードバイト数。</summary>
            private long _payloadBytes;
            /// <summary>テープへの物理書き込み回数。</summary>
            private long _writeCalls;
            /// <summary>テープへ実際に書き込んだ累計バイト数。</summary>
            private long _totalTapeBytes;
            /// <summary>観測した最小の物理書き込みサイズ。</summary>
            private int _minimumWriteSize = int.MaxValue;
            /// <summary>観測した最大の物理書き込みサイズ。</summary>
            private int _maximumWriteSize;
            /// <summary>終了レコードを書いてストリームを完了したか。</summary>
            private bool _completed;

            /// <summary>巻情報とバッファーを初期化し、最初の巻ヘッダーを書き込む。</summary>
            public MultiVolumeTarWriteStream(
                MultiVolumeStreamingWriter owner,
                ITapeDevice handle,
                int bufferSize,
                int blockSize,
                Guid archiveId,
                string sourceDirectoryPath,
                Func<int, bool> requestNextTape,
                Action<long>? progressCallback,
                CancellationToken cancellationToken)
            {
                _owner = owner;
                _handle = handle;
                _blockSize = blockSize;
                _bufferSize = bufferSize;
                _archiveId = archiveId;
                _sourcePathBytes = EncodeSourcePath(sourceDirectoryPath);
                _ = BuildVolumeMetadataHeader(archiveId, 1, _sourcePathBytes, blockSize, bufferSize);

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

            /// <summary>巻ヘッダーを書き込んだときに巻情報を通知する。</summary>
            public Action<TapeVolumeInfo>? VolumeWritten { get; set; }
            /// <summary>現在のアーカイブ ID、巻番号、保存元。</summary>
            public TapeVolumeInfo CurrentVolumeInfo => new(_archiveId, _volume, DecodeSourcePath(_sourcePathBytes));
            /// <inheritdoc />
            public override bool CanRead => false;
            /// <inheritdoc />
            public override bool CanSeek => false;
            /// <inheritdoc />
            public override bool CanWrite => !_completed;
            /// <inheritdoc />
            public override long Length => throw new NotSupportedException();
            /// <inheritdoc />
            public override long Position
            {
                get => throw new NotSupportedException();
                set => throw new NotSupportedException();
            }

            /// <inheritdoc />
            public override void Flush()
            {
                ThrowIfCompleted();
                FlushPayloadRecord();
            }

            /// <inheritdoc />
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

            /// <inheritdoc />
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

            /// <inheritdoc />
            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            /// <inheritdoc />
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            /// <inheritdoc />
            public override void SetLength(long value) => throw new NotSupportedException();

            /// <summary>残りのペイロードと終了レコードを書き込み、ストリームを完了状態にする。</summary>
            public void Complete()
            {
                ThrowIfCompleted();
                FlushPayloadRecord();
                WriteEndRecord();
                _completed = true;
                _progressCallback?.Invoke(_payloadBytes);
            }

            /// <summary>物理レコードの書き込み回数、サイズ範囲、累計バイト数を返す。</summary>
            public (long WriteCallCount, int MinimumWriteSize, int MaximumWriteSize, long TotalBytesWritten) GetWriteStatistics()
                => (_writeCalls, _writeCalls == 0 ? 0 : _minimumWriteSize, _maximumWriteSize, _totalTapeBytes);

            /// <summary>バッファー内の tar データをレコードとして書き出し、進捗を通知する。</summary>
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
                _progressCallback?.Invoke(_payloadBytes);
            }

            /// <summary>チェックサム付きデータレコードを書き、媒体終端では次巻で再試行する。</summary>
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

            /// <summary>現在の巻ヘッダーを書き、容量不足なら媒体交換後に再試行する。</summary>
            private void WriteVolumeHeader()
            {
                while (true)
                {
                    var header = BuildVolumeMetadataHeader(_archiveId, _volume, _sourcePathBytes, _blockSize, _bufferSize);
                    if (TryWritePhysicalRecord(header))
                    {
                        VolumeWritten?.Invoke(CurrentVolumeInfo);
                        return;
                    }

                    AdvanceToNextTape();
                }
            }

            /// <summary>アーカイブの終了レコードを書き、必要なら媒体交換して再試行する。</summary>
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

            /// <summary>固定ブロック媒体に合わせてレコード末尾をゼロで埋める。</summary>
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

            /// <summary>物理レコードを書き、媒体終端なら false、その他の失敗なら例外を返す。</summary>
            private bool TryWritePhysicalRecord(byte[] record)
            {
                var error = _handle.Write(record, record.Length, out var written);
                if (error == 0)
                {
                    if (written != record.Length)
                    {
                        throw new IOException("テープへのレコード書き込みサイズが一致しませんでした。");
                    }

                    _writeCalls++;
                    _totalTapeBytes += written;
                    _minimumWriteSize = Math.Min(_minimumWriteSize, written);
                    _maximumWriteSize = Math.Max(_maximumWriteSize, written);
                    return true;
                }

                if (error == ErrorEndOfMedia)
                {
                    return false;
                }

                throw _owner._createDetailedWin32Exception(error, "複数巻tarレコードの書き込みに失敗しました。");
            }

            /// <summary>次巻を要求して巻き戻し、交換後のブロックサイズを確認する。</summary>
            private void AdvanceToNextTape()
            {
                _cancellationToken.ThrowIfCancellationRequested();
                var nextVolume = checked(_volume + 1);
                if (!_requestNextTape(nextVolume))
                {
                    throw new OperationCanceledException(_cancellationToken);
                }

                _cancellationToken.ThrowIfCancellationRequested();
                _owner._rewindTape(_handle);
                var mediaBlockSize = _owner._getMediaBlockSize(_handle);
                _owner._validateTapeBufferSize(_payloadBuffer.Length + MultiVolumeRecordHeaderLength, mediaBlockSize);
                var replacementBlockSize = mediaBlockSize > 1 ? checked((int)mediaBlockSize) : 1;
                if (replacementBlockSize != _blockSize)
                {
                    throw new IOException($"交換後の媒体BlockSize ({mediaBlockSize}) が元の媒体 ({_blockSize}) と異なるため、安全のため中止しました。");
                }

                _volume = nextVolume;
            }

            /// <summary>書き込み完了後またはキャンセル要求後の操作を拒否する。</summary>
            private void ThrowIfCompleted()
            {
                ObjectDisposedException.ThrowIf(_completed, this);
                _cancellationToken.ThrowIfCancellationRequested();
            }

            /// <summary>未完了データは書き出さず、基底ストリームを破棄する。</summary>
            protected override void Dispose(bool disposing)
            {
                // Complete is explicit: disposal must never emit a partial archive or hide an earlier exception.
                base.Dispose(disposing);
            }
        }
    }
}
