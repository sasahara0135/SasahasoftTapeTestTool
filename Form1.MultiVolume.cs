using Microsoft.Win32.SafeHandles;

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
            Invoke(new Action(() => SetLoadedTapeInfoUnknown($"媒体交換中。次の巻 {volumeNumber} は未確認")));
            if (_useVirtualTape)
            {
                return (bool)Invoke(new Func<bool>(() =>
                {
                    var result = MessageBox.Show(this,
                        $"{operation}のため模擬媒体 {volumeNumber} が必要です。別の媒体ファイルを選択しますか？\n\n既存媒体を選択すると内容が上書きされる可能性があります。",
                        "模擬媒体の交換", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                    return result == DialogResult.Yes && SelectVirtualTapeCore(exchange: true);
                }));
            }

            var message = $"{operation}のためテープ {volumeNumber} が必要です。テープを交換し、使用可能な状態にしてから [はい] を選択してください。\n\n[いいえ] を選ぶと処理を中止します。既存データのあるテープは上書きされる可能性があります。";
            return (bool)Invoke(new Func<bool>(() => MessageBox.Show(
                this,
                message,
                "テープ交換",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) == DialogResult.Yes));
        }

    }
}
