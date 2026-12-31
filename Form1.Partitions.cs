using System.ComponentModel;

namespace SasahasoftTapeTestTool
{
    public partial class Form1
    {
        private const uint TapeDriveSelectPartitions = 0x00000002;
        private const uint TapeDriveInitiatorPartitions = 0x00000004;
        private const uint TapeDriveCapacity = 0x00000100;
        private const uint TapeDriveRemaining = 0x00000200;
        private uint _partitionSizeMb = 1024;

        private readonly record struct PartitionSnapshot(
            uint Count, uint Maximum, uint? Current, long Capacity, long Remaining, uint FeaturesLow, bool WriteProtected);

        private static PartitionSnapshot GetPartitionSnapshot(ITapeDevice handle)
        {
            var drive = GetDriveParameters(handle);
            var media = GetMediaParameters(handle);
            var position = GetCurrentTapePosition(handle);
            var current = position.HasValue && position.Value.PositionType == "Logical" && position.Value.Partition > 0
                ? position.Value.Partition : (uint?)null;
            return new(media.PartitionCount, drive.MaximumPartitionCount, current,
                media.Capacity, media.Remaining, drive.FeaturesLow, media.WriteProtected);
        }

        private static string FormatPartitionStatus(PartitionSnapshot snapshot)
        {
            var current = snapshot.Current?.ToString() ?? "不明";
            var count = snapshot.Count > 0 ? snapshot.Count.ToString() : "不明";
            var maximum = snapshot.Maximum > 0 ? snapshot.Maximum.ToString() : "不明";
            var capacity = (snapshot.FeaturesLow & TapeDriveCapacity) != 0 && snapshot.Capacity > 0
                ? $"{snapshot.Capacity:N0} B" : "未報告";
            var remaining = (snapshot.FeaturesLow & TapeDriveRemaining) != 0 && snapshot.Remaining >= 0
                ? $"{snapshot.Remaining:N0} B" : "未報告";
            var initiator = (snapshot.FeaturesLow & TapeDriveInitiatorPartitions) != 0 ? "対応" : "未報告";
            var select = (snapshot.FeaturesLow & TapeDriveSelectPartitions) != 0 ? "対応" : "未報告";
            return $"パーティション: 現在={current}, 数={count}, 最大={maximum}, 現在領域の容量={capacity}, 残り={remaining}, サイズ指定={initiator}, 数指定={select}, 書込禁止={(snapshot.WriteProtected ? "はい" : "いいえ")}";
        }

        private static void ValidatePartitionReconfiguration(TapeGetDriveParameters drive, TapeGetMediaParameters media, bool create)
        {
            if (media.WriteProtected)
            {
                throw new IOException("媒体が書き込み禁止のため、パーティションを変更できません。");
            }

            var requiredFeature = create ? TapeDriveInitiatorPartitions : TapeDriveSelectPartitions;
            if ((drive.FeaturesLow & requiredFeature) == 0)
            {
                throw new NotSupportedException(create
                    ? "ドライブがサイズ指定パーティション作成への対応を報告していません。"
                    : "ドライブがパーティション数指定への対応を報告していません。");
            }

            if (create && drive.MaximumPartitionCount < 2)
            {
                throw new NotSupportedException("ドライブの最大パーティション数が2以上と確認できません。");
            }
        }

        private static void VerifyPartitionCount(ITapeDevice handle, uint expected)
        {
            TapeGetMediaParameters media;
            try
            {
                media = GetMediaParameters(handle);
            }
            catch (Exception ex) when (ex is IOException or Win32Exception)
            {
                throw new IOException("パーティション変更命令は成功しましたが、結果を確認できません。媒体の状態を再確認してください。", ex);
            }

            if (media.PartitionCount != expected)
            {
                throw new IOException($"パーティション変更命令は成功しましたが、期待した数を確認できません。期待={expected}, 報告値={media.PartitionCount}。媒体の状態を再確認してください。");
            }
        }

        private async void buttonPartitionTools_Click(object? sender, EventArgs e)
        {
            using var dialog = new PartitionToolsForm { PartitionSizeMb = _partitionSizeMb };
            var result = dialog.ShowDialog(this);
            _partitionSizeMb = dialog.PartitionSizeMb;
            var driveIndex = (uint)numericDriveIndex.Value;
            if (result == DialogResult.Retry)
            {
                AppendInstructionLog($"ドライブ {driveIndex} のパーティション情報を取得");
                await ExecuteTapeOperationAsync("パーティション情報取得", false, handle => FormatPartitionStatus(GetPartitionSnapshot(handle)));
            }
            else if (result == DialogResult.OK)
            {
                var target = dialog.PartitionNumber;
                AppendInstructionLog($"ドライブ {driveIndex} のパーティション {target} 先頭へ移動");
                await ExecuteTapeOperationAsync("パーティション先頭へ移動", false, handle =>
                {
                    EnsurePhysicalTape(handle, "パーティション操作");
                    var media = GetMediaParameters(handle);
                    if (media.PartitionCount == 0 || target > media.PartitionCount)
                    {
                        throw new IOException($"指定番号が媒体のパーティション数で確認できません。指定={target}, 報告数={media.PartitionCount}");
                    }

                    EnsureTapeStatusSuccess(SetTapePositionStatus(handle, TapeLogicalBlock, target, 0, 0), "パーティション先頭への移動に失敗しました。");
                    var status = handle.GetPosition(TapeLogicalPosition, out var actual, out var low, out var high);
                    EnsureTapeStatusSuccess(status, "移動後のパーティション位置を確認できませんでした。");
                    if (actual != target || low != 0 || high != 0)
                    {
                        throw new IOException($"移動後の位置が要求と一致しません。要求={target}:0, 取得={actual}:{((ulong)high << 32 | low)}");
                    }

                    return $"パーティション {target} の先頭へ移動しました。FileMark Indexは0から数えます。";
                });
            }
            else if (result == DialogResult.Yes)
            {
                await CreatePartitionAsync(dialog.PartitionSizeMb);
            }
            else if (result == DialogResult.No)
            {
                await RemovePartitionAsync();
            }
            else if (result == DialogResult.Abort)
            {
                await ClearPartitionInfoByScsiAsync();
            }
        }
    }
}
