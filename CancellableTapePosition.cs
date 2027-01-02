using Microsoft.Win32.SafeHandles;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace SasahasoftTapeTestTool
{
    /// <summary>物理テープの同期操作に Windows の I/O キャンセルを要求する。</summary>
    internal static class CancellableTapePosition
    {
        /// <summary>同期 I/O をキャンセルするスレッドを開く際に必要な終了権限フラグ。</summary>
        private const uint ThreadTerminate = 0x0001;
        /// <summary>キャンセル対象スレッドが見つからない場合の Win32 エラーコード。</summary>
        private const int ErrorNotFound = 1168;
        /// <summary>操作がキャンセルされた場合の Win32 エラーコード。</summary>
        private const uint ErrorOperationAborted = 995;

        /// <summary>同期操作の完了を待ち、キャンセル要求中は Windows に中断を要求する。</summary>
        internal static uint Run(Func<uint> operation, CancellationToken cancellationToken,
            string operationName = "テープ位置移動", bool keepSuccessfulResult = false,
            Action<int>? reportCancellationError = null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var thread = OpenThread(ThreadTerminate, false, GetCurrentThreadId());
            if (thread.IsInvalid)
                throw new Win32Exception(Marshal.GetLastWin32Error(), $"{operationName}のスレッドを開けませんでした。");

            var gate = new object();
            var active = true;
            var cancelError = 0;
            using var timer = new System.Threading.Timer(_ =>
            {
                lock (gate)
                {
                    if (!active) return;
                    if (!CancelSynchronousIo(thread))
                    {
                        var error = Marshal.GetLastWin32Error();
                        if (error != ErrorNotFound) cancelError = error;
                    }
                }
            });
            // 操作開始直前のキャンセルと同期 I/O 発行の競合に備え、完了まで再要求する。
            using var registration = cancellationToken.Register(() => timer.Change(0, 100));
            uint status;
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                status = operation();
            }
            finally
            {
                registration.Dispose();
                lock (gate) active = false;
            }

            if (cancelError != 0)
            {
                if (reportCancellationError is null)
                    throw new Win32Exception(cancelError, $"{operationName}のキャンセル要求に失敗しました。");
                reportCancellationError(cancelError);
            }
            if (status == ErrorOperationAborted && cancellationToken.IsCancellationRequested)
                throw new OperationCanceledException(cancellationToken);
            if (status == 0 && !keepSuccessfulResult) cancellationToken.ThrowIfCancellationRequested();
            return status;
        }

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern SafeWaitHandle OpenThread(uint desiredAccess, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, uint threadId);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CancelSynchronousIo(SafeWaitHandle thread);
    }
}
