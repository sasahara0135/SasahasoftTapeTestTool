namespace SasahasoftTapeTestTool
{
    internal static class MultiVolumeFormat
    {
        internal const int MultiVolumeRecordHeaderLength = 72;
        internal static readonly byte[] MultiVolumeHeaderMagic = "SSTMVOL1"u8.ToArray();
        internal static readonly byte[] MultiVolumeDataMagic = "SSTMDAT1"u8.ToArray();
        internal static readonly byte[] MultiVolumeEndMagic = "SSTMEND1"u8.ToArray();
    }

    internal static class TapeMediaExchange
    {
        private const uint TapeRewind = 0;
        private const uint TapeLogicalBlock = 2;
        private const uint ErrorInvalidFunction = 1;
        private const uint ErrorMediaChanged = 1110;

        /// <summary>交換後の媒体変更通知を一度だけ受け付け、先頭へ巻き戻す。</summary>
        internal static void RewindAfterExchange(ITapeDevice device, CancellationToken cancellationToken, Action notifyMediaChanged)
        {
            var method = TapeRewind;
            var retriedMediaChange = false;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var status = device.SetPosition(method, 0, 0, 0);
                if (status == ErrorMediaChanged && !retriedMediaChange)
                {
                    retriedMediaChange = true;
                    notifyMediaChanged();
                    continue;
                }
                if (status == ErrorInvalidFunction && method == TapeRewind)
                {
                    method = TapeLogicalBlock;
                    continue;
                }
                if (status != 0)
                    throw Form1.CreateDetailedWin32Exception((int)status, "交換後のテープ巻き戻しに失敗しました。媒体とドライブの状態を確認してください。");
                cancellationToken.ThrowIfCancellationRequested();
                return;
            }
        }

        /// <summary>UI スレッドで次巻への交換を依頼し、続行が選択されたかを返す。</summary>
        internal static bool RequestNextTape(Form owner, bool useVirtualTape, Action<string> clearInfo,
            Func<bool> selectVirtualTape, int volumeNumber, string operation)
        {
            return (bool)owner.Invoke(new Func<bool>(() =>
            {
                clearInfo($"媒体交換中。次の巻 {volumeNumber} は未確認");
                if (useVirtualTape)
                {
                    var result = MessageBox.Show(owner,
                        $"{operation}のため模擬媒体 {volumeNumber} が必要です。別の媒体ファイルを選択しますか？\n\n既存媒体を選択すると内容が上書きされる可能性があります。",
                        "模擬媒体の交換", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                    return result == DialogResult.Yes && selectVirtualTape();
                }

                var message = $"{operation}のためテープ {volumeNumber} が必要です。テープを交換し、使用可能な状態にしてから [はい] を選択してください。\n\n[いいえ] を選ぶと処理を中止します。既存データのあるテープは上書きされる可能性があります。";
                return MessageBox.Show(owner, message, "テープ交換", MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
            }));
        }
    }
}
