using Microsoft.Win32.SafeHandles;
using System.ComponentModel;
using System.Formats.Tar;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Formats.Tar;

namespace SasahasoftTapeTestTool
{
    public partial class Form1
    {
        private const int MultiVolumeRecordHeaderLength = 72;
        private static readonly byte[] MultiVolumeHeaderMagic = "SSTMVOL1"u8.ToArray();
        private static readonly byte[] MultiVolumeDataMagic = "SSTMDAT1"u8.ToArray();
        private static readonly byte[] MultiVolumeEndMagic = "SSTMEND1"u8.ToArray();

        /// <summary>次のテープへの交換をUIスレッドで確認する。交換後の媒体は先頭へ巻き戻す。</summary>
        private bool RequestNextTape(int volumeNumber, string operation)
        {
            var message = $"{operation}のためテープ {volumeNumber} が必要です。テープを交換し、使用可能な状態にしてから [はい] を選択してください。\n\n[いいえ] を選ぶと処理を中止します。既存データのあるテープは上書きされる可能性があります。";
            return (bool)Invoke(new Func<bool>(() => MessageBox.Show(
                this,
                message,
                "テープ交換",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) == DialogResult.Yes));
        }

        /// <summary>無圧縮tarを一時ファイルへ作成し、検証可能なレコード単位で複数巻へ保存する。</summary>
        private TapeWriteStatistics WriteMultiVolumeTarArchive(
            SafeFileHandle handle,
            string sourceDirectoryPath,
            int bufferSize,
            Action<long>? progressCallback,
            Func<int, bool> requestNextTape,
            CancellationToken cancellationToken)
        {
            var archivePath = Path.Combine(Path.GetTempPath(), $"SasahasoftTape_Tar_{Guid.NewGuid():N}.tmp");
            try
            {
                TarFile.CreateFromDirectory(sourceDirectoryPath, archivePath, includeBaseDirectory: true);
                using var source = File.OpenRead(archivePath);
                var archiveId = Guid.NewGuid();
                var volume = 1;
                var media = GetMediaParameters(handle);
                ValidateTapeBufferSize(bufferSize, media.BlockSize);
                var blockSize = media.BlockSize > 1 ? checked((int)media.BlockSize) : 1;
                var payloadCapacity = GetMultiVolumePayloadCapacity(bufferSize, blockSize);
                long calls = 0;
                long totalWritten = 0;
                var minWrite = int.MaxValue;
                var maxWrite = 0;
                long totalPayload = 0;
                long nextProgress = IoProgressReportIntervalBytes;

                void ChangeTape()
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!requestNextTape(volume + 1))
                    {
                        throw new OperationCanceledException(cancellationToken);
                    }

                    RewindTape(handle);
                    var nextMedia = GetMediaParameters(handle);
                    ValidateTapeBufferSize(bufferSize, nextMedia.BlockSize);
                    var nextBlockSize = nextMedia.BlockSize > 1 ? checked((int)nextMedia.BlockSize) : 1;
                    if (nextBlockSize != blockSize)
                    {
                        throw new IOException($"交換後の媒体BlockSize ({nextMedia.BlockSize}) が元の媒体 ({blockSize}) と異なるため、安全のため中止しました。");
                    }

                    volume++;
                    WriteVolumeHeader();
                }

                bool WriteRecordWithExchange(byte[] record)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (WriteFile(handle, record, (uint)record.Length, out var written, nint.Zero))
                    {
                        if (written != record.Length)
                        {
                            throw new IOException("テープへのレコード書き込みサイズが一致しませんでした。");
                        }

                        calls++;
                        totalWritten += written;
                        minWrite = Math.Min(minWrite, checked((int)written));
                        maxWrite = Math.Max(maxWrite, checked((int)written));
                        return true;
                    }

                    var error = Marshal.GetLastWin32Error();
                    if (error != ErrorEndOfMedia)
                    {
                        throw CreateDetailedWin32Exception(error, "複数巻tarレコードの書き込みに失敗しました。");
                    }

                    return false;
                }

                void WriteVolumeHeader()
                {
                    while (true)
                    {
                        var raw = new byte[28];
                        MultiVolumeHeaderMagic.CopyTo(raw, 0);
                        archiveId.TryWriteBytes(raw.AsSpan(8, 16));
                        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(24, 4), volume);
                        if (WriteRecordWithExchange(PadMultiVolumeRecord(raw, blockSize)))
                        {
                            return;
                        }

                        if (!requestNextTape(volume + 1))
                        {
                            throw new OperationCanceledException(cancellationToken);
                        }

                        RewindTape(handle);
                        var nextMedia = GetMediaParameters(handle);
                        ValidateTapeBufferSize(bufferSize, nextMedia.BlockSize);
                        if ((nextMedia.BlockSize > 1 ? checked((int)nextMedia.BlockSize) : 1) != blockSize)
                        {
                            throw new IOException("交換後の媒体BlockSizeが異なるため、安全のため中止しました。");
                        }

                        volume++;
                    }
                }

                WriteVolumeHeader();
                var payloadBuffer = new byte[payloadCapacity];
                long sequence = 0;
                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var count = source.Read(payloadBuffer, 0, payloadBuffer.Length);
                    if (count == 0)
                    {
                        break;
                    }

                    var raw = new byte[MultiVolumeRecordHeaderLength + count];
                    MultiVolumeDataMagic.CopyTo(raw, 0);
                    archiveId.TryWriteBytes(raw.AsSpan(8, 16));
                    System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(24, 4), volume);
                    System.Buffers.Binary.BinaryPrimitives.WriteInt64LittleEndian(raw.AsSpan(28, 8), sequence++);
                    System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(36, 4), count);
                    SHA256.HashData(payloadBuffer.AsSpan(0, count), raw.AsSpan(40, 32));
                    payloadBuffer.AsSpan(0, count).CopyTo(raw.AsSpan(MultiVolumeRecordHeaderLength));
                    var record = PadMultiVolumeRecord(raw, blockSize);
                    if (!WriteRecordWithExchange(record))
                    {
                        ChangeTape();
                        // ChangeTape writes the next volume header; retry this exact sequence on that tape.
                        sequence--;
                        continue;
                    }

                    totalPayload += count;
                    if (progressCallback is not null && totalPayload >= nextProgress)
                    {
                        progressCallback(totalPayload);
                        nextProgress = ((totalPayload / IoProgressReportIntervalBytes) + 1) * IoProgressReportIntervalBytes;
                    }
                }

                while (true)
                {
                    var raw = new byte[28];
                    MultiVolumeEndMagic.CopyTo(raw, 0);
                    archiveId.TryWriteBytes(raw.AsSpan(8, 16));
                    System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(24, 4), volume);
                    if (WriteRecordWithExchange(PadMultiVolumeRecord(raw, blockSize)))
                    {
                        break;
                    }

                    ChangeTape();
                }

                progressCallback?.Invoke(totalPayload);
                return new TapeWriteStatistics(calls, calls == 0 ? 0 : minWrite, maxWrite, totalWritten);
            }
            finally
            {
                DeleteTemporaryFileIfExists(archivePath);
            }
        }

        private static int GetMultiVolumePayloadCapacity(int bufferSize, int blockSize)
        {
            var capacity = bufferSize - MultiVolumeRecordHeaderLength - blockSize;
            if (blockSize > 1)
            {
                capacity = capacity / blockSize * blockSize;
            }

            if (capacity <= 0)
            {
                throw new ArgumentException("バッファサイズが複数巻tarのレコードヘッダーに対して小さすぎます。");
            }

            return capacity;
        }

        private static byte[] PadMultiVolumeRecord(byte[] raw, int blockSize)
        {
            var length = blockSize > 1 ? checked((raw.Length + blockSize - 1) / blockSize * blockSize) : raw.Length;
            var record = new byte[length];
            raw.CopyTo(record, 0);
            return record;
        }

        /// <summary>tar復元用の複数巻レコードを読んで一時tarへ再構成し、従来形式なら従来の読み取りを適用する。</summary>
        private long ReadArchiveFromTape(
            SafeFileHandle handle,
            string destinationPath,
            int bufferSize,
            Action<long>? progressCallback,
            Func<int, bool> requestNextTape,
            CancellationToken cancellationToken)
        {
            using var destination = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None);
            var buffer = new byte[bufferSize];
            long total = 0;
            long expectedSequence = 0;
            int expectedVolume = 1;
            Guid? archiveId = null;
            var firstRecord = true;
            var sawEnd = false;

            void AppendLegacy(byte[] initial, int initialLength)
            {
                destination.Write(initial, 0, initialLength);
                total += initialLength;
                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var ok = ReadFile(handle, buffer, (uint)buffer.Length, out var read, nint.Zero);
                    if (read > 0)
                    {
                        destination.Write(buffer, 0, (int)read);
                        total += read;
                    }

                    if (!ok)
                    {
                        var error = Marshal.GetLastWin32Error();
                        if (error is ErrorFilemarkDetected or ErrorNoDataDetected or ErrorEndOfMedia)
                        {
                            break;
                        }

                        throw new Win32Exception(error, "テープからの読み込みに失敗しました。");
                    }

                    if (read == 0)
                    {
                        break;
                    }
                }
            }

            bool ReadOne(out int read, out int error)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var ok = ReadFile(handle, buffer, (uint)buffer.Length, out var readBytes, nint.Zero);
                read = checked((int)readBytes);
                error = ok ? 0 : Marshal.GetLastWin32Error();
                return ok;
            }

            void PromptAndAdvance()
            {
                expectedVolume++;
                if (!requestNextTape(expectedVolume))
                {
                    throw new OperationCanceledException(cancellationToken);
                }

                RewindTape(handle);
            }

            while (!sawEnd)
            {
                // Each WriteFile call creates one tape record. A short/unreadable final record is discarded at EOM.
                var ok = ReadOne(out var read, out var error);

                if (firstRecord)
                {
                    firstRecord = false;
                    if (read < 28 || !buffer.AsSpan(0, 8).SequenceEqual(MultiVolumeHeaderMagic))
                    {
                        if (read == 0)
                        {
                            throw new InvalidDataException("テープ上にアーカイブレコードがありません。");
                        }

                        AppendLegacy(buffer, read);
                        progressCallback?.Invoke(total);
                        return total;
                    }

                    archiveId = new Guid(buffer.AsSpan(8, 16));
                    var foundVolume = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(buffer.AsSpan(24, 4));
                    if (foundVolume != expectedVolume)
                    {
                        throw new InvalidDataException($"巻番号が不正です。期待値={expectedVolume}, 読取値={foundVolume}");
                    }
                }
                else if (read >= 28 && buffer.AsSpan(0, 8).SequenceEqual(MultiVolumeHeaderMagic))
                {
                    var foundId = new Guid(buffer.AsSpan(8, 16));
                    var foundVolume = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(buffer.AsSpan(24, 4));
                    if (foundId != archiveId || foundVolume != expectedVolume)
                    {
                        throw new InvalidDataException($"交換されたテープが連続巻ではありません。期待巻={expectedVolume}, 読取巻={foundVolume}");
                    }
                }
                else if (read >= 28 && buffer.AsSpan(0, 8).SequenceEqual(MultiVolumeEndMagic))
                {
                    if (new Guid(buffer.AsSpan(8, 16)) != archiveId || System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(buffer.AsSpan(24, 4)) != expectedVolume)
                    {
                        throw new InvalidDataException("複数巻tarの終了レコードが一致しません。");
                    }

                    sawEnd = true;
                }
                else if (read >= MultiVolumeRecordHeaderLength && buffer.AsSpan(0, 8).SequenceEqual(MultiVolumeDataMagic))
                {
                    var foundId = new Guid(buffer.AsSpan(8, 16));
                    var foundVolume = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(buffer.AsSpan(24, 4));
                    var sequence = System.Buffers.Binary.BinaryPrimitives.ReadInt64LittleEndian(buffer.AsSpan(28, 8));
                    var payloadLength = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(buffer.AsSpan(36, 4));
                    if (foundId != archiveId || foundVolume != expectedVolume || sequence != expectedSequence || payloadLength < 0 || payloadLength > read - MultiVolumeRecordHeaderLength)
                    {
                        throw new InvalidDataException("複数巻tarのデータレコード順序または長さが不正です。");
                    }

                    Span<byte> digest = stackalloc byte[32];
                    SHA256.HashData(buffer.AsSpan(MultiVolumeRecordHeaderLength, payloadLength), digest);
                    if (!CryptographicOperations.FixedTimeEquals(digest, buffer.AsSpan(40, 32)))
                    {
                        throw new InvalidDataException("複数巻tarのデータレコード検証に失敗しました。");
                    }

                    destination.Write(buffer, MultiVolumeRecordHeaderLength, payloadLength);
                    total += payloadLength;
                    expectedSequence++;
                    progressCallback?.Invoke(total);
                }
                else if (read > 0 && error == 0)
                {
                    throw new InvalidDataException("複数巻tarのレコード識別子が不正です。");
                }

                if (error == ErrorEndOfMedia || (error == 0 && read > 0 && read < 28))
                {
                    PromptAndAdvance();
                    var headerOk = ReadOne(out var headerRead, out var headerError);
                    if (headerError != 0 || headerRead < 28 || !buffer.AsSpan(0, 8).SequenceEqual(MultiVolumeHeaderMagic))
                    {
                        throw new InvalidDataException("交換後のテープに有効な巻ヘッダーがありません。");
                    }

                    var foundId = new Guid(buffer.AsSpan(8, 16));
                    var foundVolume = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(buffer.AsSpan(24, 4));
                    if (foundId != archiveId || foundVolume != expectedVolume)
                    {
                        throw new InvalidDataException($"交換されたテープが連続巻ではありません。期待巻={expectedVolume}, 読取巻={foundVolume}");
                    }
                }
                else if (error is ErrorFilemarkDetected or ErrorNoDataDetected)
                {
                    throw new InvalidDataException("複数巻tarの終了レコードより前にテープ終端へ到達しました。");
                }
                else if (error != 0)
                {
                    throw new Win32Exception(error, "テープからの複数巻tar読み込みに失敗しました。");
                }
                else if (!ok && read == 0)
                {
                    throw new InvalidDataException("テープからレコードを読み込めませんでした。");
                }
            }

            progressCallback?.Invoke(total);
            return total;
        }
    }
}
