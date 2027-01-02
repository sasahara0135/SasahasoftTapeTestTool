namespace SasahasoftTapeTestTool
{
    internal static class TapeSpeedTest
    {
        /// <summary>往復速度テストでテープへ書き込むデータ量。</summary>
        internal const long TapeRoundTripTestLength = 4L * 1024 * 1024 * 1024;
        /// <summary>テープ末尾の FileMark を検出した場合の Win32 エラーコード。</summary>
        private const int ErrorFilemarkDetected = 1101;

        /// <summary>4 GiB のデータをテープに書き込み、巻き戻して読み戻し内容を照合する。</summary>
        internal static string RunTapeRoundTripTest(
            ITapeDevice handle,
            int bufferSize,
            Action<long> progress,
            Action<string> status,
            Func<ITapeDevice, uint> getMediaBlockSize,
            Action<int, uint> validateTapeBufferSize,
            Action<ITapeDevice> rewindTape,
            Action<ITapeDevice> writeSingleFileMark,
            Action<uint, string> ensureTapeStatusSuccess,
            Func<int, string, Exception> createDetailedWin32Exception,
            CancellationToken cancellationToken)
        {
            var mediaBlockSize = getMediaBlockSize(handle);
            validateTapeBufferSize(bufferSize, mediaBlockSize);
            var blockSize = mediaBlockSize > 1 ? checked((int)mediaBlockSize) : 1;
            if (TapeRoundTripTestLength % blockSize != 0)
            {
                throw new ArgumentException($"4 GiB のテストデータ長が媒体BlockSize ({blockSize:N0} バイト) の整数倍ではありません。");
            }

            var writeBuffer = new byte[bufferSize];
            var readBuffer = new byte[bufferSize];
            var writePattern = new Random(0x5EED);
            var readPattern = new Random(0x5EED);

            status("テープ先頭へ巻き戻し中");
            rewindTape(handle);

            status("4 GiB 書き込み中");
            long totalWritten = 0;
            while (totalWritten < TapeRoundTripTestLength)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var count = (int)Math.Min(writeBuffer.Length, TapeRoundTripTestLength - totalWritten);
                writePattern.NextBytes(writeBuffer.AsSpan(0, count));
                ensureTapeStatusSuccess((uint)handle.Write(writeBuffer, count, out var bytesWritten), "テープ検証データの書き込みに失敗しました。");

                if (bytesWritten != count)
                {
                    throw new IOException($"テープ検証データの書き込みサイズが一致しません。要求={count:N0} バイト, 書込={bytesWritten:N0} バイト");
                }

                totalWritten += bytesWritten;
                progress(totalWritten);
            }

            cancellationToken.ThrowIfCancellationRequested();
            writeSingleFileMark(handle);
            status("書き込み完了。読み戻しのため巻き戻し中");
            rewindTape(handle);

            status("読み戻し・データ照合中");
            long totalRead = 0;
            long expectedGenerated = 0;
            var expectedOffset = 0;
            var expectedLength = 0;
            while (totalRead < TapeRoundTripTestLength)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var count = (int)Math.Min(readBuffer.Length, TapeRoundTripTestLength - totalRead);
                var error = handle.Read(readBuffer, count, out var bytesRead);
                var readSucceeded = error == 0;

                if (bytesRead > count)
                {
                    throw new IOException("テープ検証データの読み込みサイズが要求値を超えました。");
                }

                if (bytesRead > 0)
                {
                    var received = readBuffer.AsSpan(0, bytesRead);
                    var receivedOffset = 0;
                    while (receivedOffset < received.Length)
                    {
                        if (expectedOffset == expectedLength)
                        {
                            expectedLength = (int)Math.Min(writeBuffer.Length, TapeRoundTripTestLength - expectedGenerated);
                            readPattern.NextBytes(writeBuffer.AsSpan(0, expectedLength));
                            expectedGenerated += expectedLength;
                            expectedOffset = 0;
                        }

                        var compareLength = Math.Min(received.Length - receivedOffset, expectedLength - expectedOffset);
                        var actual = received.Slice(receivedOffset, compareLength);
                        var expected = writeBuffer.AsSpan(expectedOffset, compareLength);
                        if (!actual.SequenceEqual(expected))
                        {
                            var mismatch = 0;
                            while (actual[mismatch] == expected[mismatch]) mismatch++;
                            throw new InvalidDataException($"テープ読み戻しデータが一致しません。オフセット={totalRead + receivedOffset + mismatch:N0} バイト");
                        }

                        receivedOffset += compareLength;
                        expectedOffset += compareLength;
                    }

                    totalRead += bytesRead;
                    progress(TapeRoundTripTestLength + totalRead);
                }

                if (!readSucceeded)
                {
                    if (error == ErrorFilemarkDetected && totalRead < TapeRoundTripTestLength)
                    {
                        throw new InvalidDataException($"4 GiB を読み戻す前に FileMark に到達しました。読み込み済み={totalRead:N0} バイト");
                    }

                    if (error != ErrorFilemarkDetected || totalRead < TapeRoundTripTestLength)
                    {
                        throw createDetailedWin32Exception(error, "テープ検証データの読み込みに失敗しました。");
                    }
                }
                else if (bytesRead == 0)
                {
                    throw new InvalidDataException($"読み込みが途中で終了しました。読み込み済み={totalRead:N0} バイト");
                }
            }

            return $"4 GiB ({TapeRoundTripTestLength:N0} バイト) を書き込み、巻き戻し後に全データの読み戻し照合が完了しました。";
        }
    }
}
