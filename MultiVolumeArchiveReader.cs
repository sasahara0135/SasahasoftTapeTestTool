using System.ComponentModel;
using System.Security.Cryptography;
using static SasahasoftTapeTestTool.MultiVolumeFormat;
using static SasahasoftTapeTestTool.ArchiveMetadata;

namespace SasahasoftTapeTestTool
{
    internal static class MultiVolumeArchiveReader
    {
        /// <summary>テープ末尾の FileMark を検出した場合の Win32 エラーコード。</summary>
        private const int ErrorFilemarkDetected = 1101;
        /// <summary>テープに読み取り対象データがない場合の Win32 エラーコード。</summary>
        private const int ErrorNoDataDetected = 1104;
        /// <summary>テープ媒体の終端に到達した場合の Win32 エラーコード。</summary>
        private const int ErrorEndOfMedia = 1100;

        /// <summary>複数巻tarはテープからtar展開へ直接ストリーミングし、旧単巻形式だけ一時ファイルへ退避する。</summary>
        internal static (long BytesRead, string Format) RestoreArchiveFromTape(
            ITapeDevice handle,
            string destinationDirectoryPath,
            int bufferSize,
            Action<long>? progressCallback,
            Func<int, bool> requestNextTape,
            Action<bool> reportMediaExchangeSupport,
            Action<string, Exception, bool> reportExtractionFailure,
            Action<string, Exception, bool> reportTemporaryWriteFailure,
            Action<string, Exception, bool> reportTemporaryReadFailure,
            Action<TapeVolumeInfo, string> reportLoadedTapeInfo,
            Func<ITapeDevice, uint> getMediaBlockSize,
            Action<int, uint> validateTapeBufferSize,
            Action<ITapeDevice> rewindTape,
            Func<string, string, Action<string, Exception, bool>, Action<string, Exception, bool>, CancellationToken, string> extractArchiveToDirectory,
            Action<string> deleteTemporaryFileIfExists,
            CancellationToken cancellationToken,
            bool restoreAcl = false)
        {
            var mediaBlockSize = getMediaBlockSize(handle);
            validateTapeBufferSize(bufferSize, mediaBlockSize);
            var blockSize = mediaBlockSize > 1 ? checked((int)mediaBlockSize) : 1;
            var firstBuffer = new byte[bufferSize];
            cancellationToken.ThrowIfCancellationRequested();
            var firstError = handle.Read(firstBuffer, firstBuffer.Length, out var firstRead);

            if (firstRead >= 28 && IsMultiVolumeHeader(firstBuffer.AsSpan(0, firstRead)))
            {
                var firstInfo = TapeVolumeInformation.Parse(firstBuffer.AsSpan(0, firstRead));
                var archiveId = firstInfo.ArchiveId;
                var volume = firstInfo.Volume;
                reportLoadedTapeInfo(firstInfo, volume == 1 ? "先頭巻を確認" : "不一致: 先頭巻ではありません");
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
                    getMediaBlockSize,
                    validateTapeBufferSize,
                    rewindTape,
                    cancellationToken);
                archiveStream.VolumeChecked = (info, matches) => reportLoadedTapeInfo(info, matches ? "復元時に照合済み" : "不一致: 復元中止");
                ArchiveExtraction.ExtractArchiveEntries(archiveStream, destinationDirectoryPath, reportExtractionFailure, cancellationToken, restoreAcl);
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
            // テープ読み込みの失敗を混同しないよう、一時ファイルの操作だけを対象にする。
            void WriteTemporary(Action operation)
            {
                try
                {
                    operation();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                {
                    reportTemporaryWriteFailure(legacyPath, ex, false);
                    throw;
                }
            }

            try
            {
                long total = firstRead;
                FileStream output = null!;
                // バッファーなしにして、書き込み失敗後のDisposeが再度フラッシュして例外を上書きしないようにする。
                WriteTemporary(() => output = new FileStream(legacyPath, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize: 0));
                using (output)
                {
                    WriteTemporary(() => output.Write(firstBuffer, 0, firstRead));
                    progressCallback?.Invoke(total);
                    if (firstError == 0)
                    {
                        var buffer = new byte[bufferSize];
                        while (true)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            var error = handle.Read(buffer, buffer.Length, out var readBytes);
                            if (readBytes > 0)
                            {
                                WriteTemporary(() => output.Write(buffer, 0, readBytes));
                                total += readBytes;
                                progressCallback?.Invoke(total);
                            }

                            if (error != 0)
                            {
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

                    WriteTemporary(output.Flush);
                    progressCallback?.Invoke(total);
                }

                return (total, extractArchiveToDirectory(legacyPath, destinationDirectoryPath, reportExtractionFailure, reportTemporaryReadFailure, cancellationToken));
            }
            finally
            {
                deleteTemporaryFileIfExists(legacyPath);
            }
        }

        /// <summary>物理レコードを検証し、複数巻tarのデータ部分だけを連続した読取ストリームとして公開する。</summary>
        private sealed class MultiVolumeTarReadStream : Stream
        {
            /// <summary>レコードの読み取りに使用するテープ操作窓口。</summary>
            private readonly ITapeDevice _handle;
            /// <summary>テープから読み取る物理レコードの一時バッファー。</summary>
            private readonly byte[] _recordBuffer;
            /// <summary>テープ媒体のブロックサイズ。</summary>
            private readonly int _blockSize;
            /// <summary>読み取り中のアーカイブ識別子。</summary>
            private readonly Guid _archiveId;
            /// <summary>次巻への交換を要求する処理。</summary>
            private readonly Func<int, bool> _requestNextTape;
            /// <summary>読み取ったバイト数を通知する処理。</summary>
            private readonly Action<long>? _progressCallback;
            /// <summary>媒体ブロックサイズを取得する処理。</summary>
            private readonly Func<ITapeDevice, uint> _getMediaBlockSize;
            /// <summary>テープバッファーサイズを検証する処理。</summary>
            private readonly Action<int, uint> _validateTapeBufferSize;
            /// <summary>交換後にテープを巻き戻す処理。</summary>
            private readonly Action<ITapeDevice> _rewindTape;
            /// <summary>読み取り処理をキャンセルするトークン。</summary>
            private readonly CancellationToken _cancellationToken;
            /// <summary>現在読み取り中の巻番号。</summary>
            private int _volume = 1;
            /// <summary>次に期待する物理レコードの連番。</summary>
            private long _expectedSequence;
            /// <summary>現在レコード内のペイロード開始位置。</summary>
            private int _payloadOffset;
            /// <summary>現在レコード内のペイロード長。</summary>
            private int _payloadLength;
            /// <summary>正常な終了レコードを読み取ったか。</summary>
            private bool _endRecordRead;

            /// <summary>媒体操作、交換、進捗通知を受け取り、複数巻の読み出し状態を初期化する。</summary>
            public MultiVolumeTarReadStream(
                ITapeDevice handle,
                int bufferSize,
                int blockSize,
                Guid archiveId,
                Func<int, bool> requestNextTape,
                Action<long>? progressCallback,
                Func<ITapeDevice, uint> getMediaBlockSize,
                Action<int, uint> validateTapeBufferSize,
                Action<ITapeDevice> rewindTape,
                CancellationToken cancellationToken)
            {
                _handle = handle;
                _recordBuffer = new byte[bufferSize];
                _blockSize = blockSize;
                _archiveId = archiveId;
                _requestNextTape = requestNextTape;
                _progressCallback = progressCallback;
                _getMediaBlockSize = getMediaBlockSize;
                _validateTapeBufferSize = validateTapeBufferSize;
                _rewindTape = rewindTape;
                _cancellationToken = cancellationToken;
            }

            /// <summary>巻ヘッダーの照合結果を通知する。</summary>
            public Action<TapeVolumeInfo, bool>? VolumeChecked { get; set; }
            /// <summary>呼び出し元に渡した tar データの累計バイト数。</summary>
            public long TotalPayloadBytes { get; private set; }
            /// <summary>正常な終了レコードを読み取ったかを返す。</summary>
            public bool HasReachedEndRecord => _endRecordRead;
            /// <inheritdoc />
            public override bool CanRead => true;
            /// <inheritdoc />
            public override bool CanSeek => false;
            /// <inheritdoc />
            public override bool CanWrite => false;
            /// <inheritdoc />
            public override long Length => throw new NotSupportedException();
            /// <inheritdoc />
            public override long Position
            {
                get => throw new NotSupportedException();
                set => throw new NotSupportedException();
            }

            /// <inheritdoc />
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

            /// <inheritdoc />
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

            /// <inheritdoc />
            public override void Flush() => throw new NotSupportedException();
            /// <inheritdoc />
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            /// <inheritdoc />
            public override void SetLength(long value) => throw new NotSupportedException();
            /// <inheritdoc />
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

            /// <summary>次のレコードを読み、巻・連番・チェックサムを検証してペイロードを準備する。</summary>
            private bool LoadNextPayloadRecord()
            {
                while (true)
                {
                    _cancellationToken.ThrowIfCancellationRequested();
                    var error = _handle.Read(_recordBuffer, _recordBuffer.Length, out var read);
                    // 模擬テープは書き込み済みデータの末尾を常に「データ終端」と返すため、終了レコード前なら次巻へ進む。
                    if (error == ErrorEndOfMedia || (_handle.IsVirtual && error == ErrorNoDataDetected))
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

                    if (read == 0)
                    {
                        throw new InvalidDataException("複数巻tarのレコードを読み込めませんでした。");
                    }

                    if (read >= 28 && IsMultiVolumeHeader(_recordBuffer.AsSpan(0, read)))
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

            /// <summary>次巻への交換を依頼し、ブロックサイズと巻ヘッダーを検証する。</summary>
            private void AdvanceToNextTape()
            {
                var nextVolume = checked(_volume + 1);
                if (!_requestNextTape(nextVolume))
                {
                    throw new OperationCanceledException(_cancellationToken);
                }

                _cancellationToken.ThrowIfCancellationRequested();
                _rewindTape(_handle);
                var mediaBlockSize = _getMediaBlockSize(_handle);
                _validateTapeBufferSize(_recordBuffer.Length, mediaBlockSize);
                var replacementBlockSize = mediaBlockSize > 1 ? checked((int)mediaBlockSize) : 1;
                if (replacementBlockSize != _blockSize)
                {
                    throw new IOException($"交換後の媒体BlockSize ({mediaBlockSize}) が元の媒体 ({_blockSize}) と異なるため、安全のため中止しました。");
                }

                _volume = nextVolume;
                var error = _handle.Read(_recordBuffer, _recordBuffer.Length, out var read);
                if (error != 0 || read < 28)
                {
                    throw new InvalidDataException("交換後のテープから巻ヘッダーを読み込めませんでした。");
                }

                ValidateVolumeHeader(read);
            }

            /// <summary>読み取った巻ヘッダーのアーカイブ ID と巻番号を照合する。</summary>
            private void ValidateVolumeHeader(int read)
            {
                if (read < 28 || !IsMultiVolumeHeader(_recordBuffer.AsSpan(0, read)))
                {
                    throw new InvalidDataException("交換後のテープに有効な巻ヘッダーがありません。");
                }

                var info = TapeVolumeInformation.Parse(_recordBuffer.AsSpan(0, read));
                var matches = info.ArchiveId == _archiveId && info.Volume == _volume;
                VolumeChecked?.Invoke(info, matches);
                if (!matches)
                {
                    throw new InvalidDataException($"巻ヘッダーが連続していません。期待巻={_volume}, 読取巻={info.Volume}");
                }
            }
        }
    }
}
