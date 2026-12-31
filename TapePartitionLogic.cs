namespace SasahasoftTapeTestTool
{
    internal static class TapePartitionLogic
    {
        private const uint TapeDriveSelectPartitions = 0x00000002;
        private const uint TapeDriveInitiatorPartitions = 0x00000004;
        private const uint TapeDriveCapacity = 0x00000100;
        private const uint TapeDriveRemaining = 0x00000200;

        internal readonly record struct Snapshot(
            uint Count, uint Maximum, uint? Current, long Capacity, long Remaining, uint FeaturesLow, bool WriteProtected);

        internal static Snapshot CreateSnapshot(
            uint count, uint maximum, long capacity, long remaining, uint featuresLow, bool writeProtected,
            string? positionType, uint partition)
        {
            var current = positionType == "Logical" && partition > 0 ? partition : (uint?)null;
            return new(count, maximum, current, capacity, remaining, featuresLow, writeProtected);
        }

        internal static string FormatStatus(Snapshot snapshot)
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

        internal static void ValidateReconfiguration(
            uint featuresLow, uint maximumPartitionCount, bool writeProtected, bool create)
        {
            if (writeProtected)
            {
                throw new IOException("媒体が書き込み禁止のため、パーティションを変更できません。");
            }

            var requiredFeature = create ? TapeDriveInitiatorPartitions : TapeDriveSelectPartitions;
            if ((featuresLow & requiredFeature) == 0)
            {
                throw new NotSupportedException(create
                    ? "ドライブがサイズ指定パーティション作成への対応を報告していません。"
                    : "ドライブがパーティション数指定への対応を報告していません。");
            }

            if (create && maximumPartitionCount < 2)
            {
                throw new NotSupportedException("ドライブの最大パーティション数が2以上と確認できません。");
            }
        }

        internal static void VerifyPartitionCount(uint actual, uint expected)
        {
            if (actual != expected)
            {
                throw new IOException($"パーティション変更命令は成功しましたが、期待した数を確認できません。期待={expected}, 報告値={actual}。媒体の状態を再確認してください。");
            }
        }
    }
}
