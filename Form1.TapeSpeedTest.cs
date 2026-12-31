
namespace SasahasoftTapeTestTool
{
    public partial class Form1
    {
        private const long TapeRoundTripTestLength = 4L * 1024 * 1024 * 1024;

        private async void buttonTapeSpeedTest_Click(object sender, EventArgs e)
        {
            var driveIndex = (uint)numericDriveIndex.Value;
            var confirm = MessageBox.Show(
                this,
                $"{(_useVirtualTape ? "模擬テープ" : $"ドライブ {driveIndex} のテープ")}を巻き戻し、先頭から 4 GiB ({TapeRoundTripTestLength:N0} バイト) を書き込みます。\n\n既存データは上書きされ、途中でキャンセルまたは失敗しても元に戻せません。書き込み後に巻き戻して読み戻し検証します。\n\n空、または上書きしてよいテープであることを確認して続行しますか？",
                "4 GiB テープ読み書きテストの確認",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);

            if (confirm != DialogResult.Yes)
            {
                AppendLog($"[{DateTime.Now:HH:mm:ss}] 4 GiB テープ読み書きテストは開始されませんでした。");
                return;
            }

            var bufferSize = (int)numericBufferSizeKiB.Value * 1024;
            StartIoElapsedTimer();
            var progress = CreateIoProgressReporter("4 GiB テープ検証", TapeRoundTripTestLength * 2);
            var status = CreateIoStatusReporter("4 GiB テープ検証");
            AppendLog($"[{DateTime.Now:HH:mm:ss}] テープ検証開始: ドライブ {driveIndex}, 書き込み量 {TapeRoundTripTestLength:N0} バイト");

            await ExecuteTapeOperationAsync(
                "4 GiB テープ書き込み・読み込み検証",
                true,
                (handle, cancellationToken) => RunTapeRoundTripTest(handle, bufferSize, progress, status, cancellationToken),
                allowCancellation: true);
        }

        private static string RunTapeRoundTripTest(
            ITapeDevice handle,
            int bufferSize,
            Action<long> progress,
            Action<string> status,
            CancellationToken cancellationToken)
        {
            var media = GetMediaParameters(handle);
            ValidateTapeBufferSize(bufferSize, media.BlockSize);
            var blockSize = media.BlockSize > 1 ? checked((int)media.BlockSize) : 1;
            if (TapeRoundTripTestLength % blockSize != 0)
            {
                throw new ArgumentException($"4 GiB のテストデータ長が媒体BlockSize ({blockSize:N0} バイト) の整数倍ではありません。");
            }

            var writeBuffer = new byte[bufferSize];
            var readBuffer = new byte[bufferSize];
            var writePattern = new Random(0x5EED);
            var readPattern = new Random(0x5EED);

            status("テープ先頭へ巻き戻し中");
            RewindTape(handle);

            status("4 GiB 書き込み中");
            long totalWritten = 0;
            while (totalWritten < TapeRoundTripTestLength)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var count = (int)Math.Min(writeBuffer.Length, TapeRoundTripTestLength - totalWritten);
                writePattern.NextBytes(writeBuffer.AsSpan(0, count));
                EnsureTapeStatusSuccess((uint)handle.Write(writeBuffer, count, out var bytesWritten), "テープ検証データの書き込みに失敗しました。");

                if (bytesWritten != count)
                {
                    throw new IOException($"テープ検証データの書き込みサイズが一致しません。要求={count:N0} バイト, 書込={bytesWritten:N0} バイト");
                }

                totalWritten += bytesWritten;
                progress(totalWritten);
            }

            cancellationToken.ThrowIfCancellationRequested();
            WriteSingleFileMark(handle);
            status("書き込み完了。読み戻しのため巻き戻し中");
            RewindTape(handle);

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
                        throw CreateDetailedWin32Exception(error, "テープ検証データの読み込みに失敗しました。");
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
