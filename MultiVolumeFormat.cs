namespace SasahasoftTapeTestTool
{
    internal static class MultiVolumeFormat
    {
        /// <summary>複数巻物理レコードヘッダーの固定バイト長。</summary>
        internal const int MultiVolumeRecordHeaderLength = 72;
        /// <summary>巻ヘッダーを示す識別マジック。</summary>
        internal static readonly byte[] MultiVolumeHeaderMagic = "SSTMVOL1"u8.ToArray();
        /// <summary>データレコードを示す識別マジック。</summary>
        internal static readonly byte[] MultiVolumeDataMagic = "SSTMDAT1"u8.ToArray();
        /// <summary>終了レコードを示す識別マジック。</summary>
        internal static readonly byte[] MultiVolumeEndMagic = "SSTMEND1"u8.ToArray();
    }

    internal static class TapeMediaExchange
    {
        /// <summary>テープ先頭へ巻き戻す移動方式。</summary>
        private const uint TapeRewind = 0;
        /// <summary>論理ブロック位置へ移動する移動方式。</summary>
        private const uint TapeLogicalBlock = 2;
        /// <summary>指定操作がドライブで未対応の場合の Win32 エラーコード。</summary>
        private const uint ErrorInvalidFunction = 1;
        /// <summary>交換後の媒体変更を示す Win32 エラーコード。</summary>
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
