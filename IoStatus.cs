using System.Threading;

namespace SasahasoftTapeTestTool
{
    internal static class IoStatus
    {
        /// <summary>進捗ログを出力するバイト間隔。</summary>
        private const long IoProgressReportIntervalBytes = 64L * 1024L * 1024L;

        internal sealed class IoStatusSnapshot(string operation, long? totalBytes)
        {
            /// <summary>実行中のテープ操作名。</summary>
            public readonly string Operation = operation;
            /// <summary>処理対象の総バイト数。不明な場合は null。</summary>
            public readonly long? TotalBytes = totalBytes;
            /// <summary>処理済みバイト数。</summary>
            public long TransferredBytes;
            /// <summary>直前の進捗計測時点の処理済みバイト数。</summary>
            public long SampleBytes;
            /// <summary>直前の進捗計測時点の経過時間。</summary>
            public TimeSpan SampleTime;
            /// <summary>最後にログへ記録した処理済みバイト数。</summary>
            public long LastLoggedBytes;
            /// <summary>次に進捗ログを出力するしきい値。</summary>
            public long NextLogBytes = IoProgressReportIntervalBytes;
            /// <summary>処理中にスキップされたファイルがあるか。</summary>
            public bool HasSkippedFiles;
        }

        /// <summary>転送量をバイト数と、その MiB・GiB 換算 (1 MiB = 1,048,576 バイト) で整形する。</summary>
        internal static string FormatTransferred(long bytes, long? totalBytes)
        {
            const double MiB = 1024d * 1024d;
            const double GiB = MiB * 1024d;
            return totalBytes is long total
                ? $"{bytes:N0} / {total:N0} バイト ({bytes / MiB:N1} / {total / MiB:N1} MiB, {bytes / GiB:N2} / {total / GiB:N2} GiB)"
                : $"{bytes:N0} バイト ({bytes / MiB:N1} MiB, {bytes / GiB:N2} GiB)";
        }

        /// <summary>転送量と経過時間から速度・進捗を計算し、画面と必要に応じてログを更新する。</summary>
        internal static void Update(IoStatusSnapshot? snapshot, TimeSpan elapsed, ToolStripStatusLabel statusLabelIo,
            ToolStripProgressBar progressBarIo, Label labelIoProgress, Action<string> appendLog, bool force = false, string? outcome = null)
        {
            if (snapshot is null) return;

            var interval = elapsed - snapshot.SampleTime;
            if (!force && interval < TimeSpan.FromSeconds(1)) return;

            var bytes = Interlocked.Read(ref snapshot.TransferredBytes);
            var speed = interval.TotalSeconds > 0
                ? Math.Max(0, bytes - snapshot.SampleBytes) / interval.TotalSeconds / (1024d * 1024d)
                : 0;
            var total = snapshot.TotalBytes;
            var count = total.HasValue ? $"{bytes:N0} / {total.Value:N0} バイト" : $"{bytes:N0} バイト";
            var activity = outcome == "完了" && snapshot.HasSkippedFiles ? "完了 (スキップあり)"
                : outcome ?? (bytes == snapshot.SampleBytes ? "進捗更新待ち" : "転送中");
            statusLabelIo.Text = $"{snapshot.Operation}: {activity} | 転送量: {FormatTransferred(bytes, total)} | 現在速度: {speed:F3} MiB/s";

            if (total.HasValue)
            {
                var ratio = total.Value == 0 ? 1d : Math.Clamp((double)bytes / total.Value, 0d, 1d);
                progressBarIo.Value = Math.Clamp((int)Math.Round(ratio * progressBarIo.Maximum), progressBarIo.Minimum, progressBarIo.Maximum);
                labelIoProgress.Text = $"{snapshot.Operation}: {count} ({ratio:P0})";
            }
            else
            {
                labelIoProgress.Text = $"{snapshot.Operation}: {bytes:N0} バイト転送中 (総量不明)";
            }

            if (bytes >= snapshot.NextLogBytes || (force && bytes != snapshot.LastLoggedBytes))
            {
                appendLog($"[{DateTime.Now:HH:mm:ss}] 入出力状況({snapshot.Operation}): {bytes:N0} バイト, 現在速度={speed:F3} MiB/s");
                snapshot.LastLoggedBytes = bytes;
                snapshot.NextLogBytes = (bytes / IoProgressReportIntervalBytes + 1) * IoProgressReportIntervalBytes;
            }

            snapshot.SampleBytes = bytes;
            snapshot.SampleTime = elapsed;
        }
    }
}
