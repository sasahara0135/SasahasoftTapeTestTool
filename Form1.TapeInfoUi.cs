using System.Buffers.Binary;

namespace SasahasoftTapeTestTool
{
    public partial class Form1
    {
        private sealed record TapeVolumeInfo(Guid ArchiveId, int Volume, string? SourcePath);

        private void SetLoadedTapeInfoUnknown(string reason)
            => labelLoadedTapeInfo.Text = $"セット中のテープ情報: {reason}";

        private void ShowLoadedTapeInfo(TapeVolumeInfo info, string status)
        {
            labelLoadedTapeInfo.Text = $"セット中のテープ情報 ({status}): 巻 {info.Volume} / アーカイブID: {info.ArchiveId}\n保存元: {info.SourcePath ?? "情報なし (旧形式)"}";
        }

        private void ReportLoadedTapeInfo(TapeVolumeInfo info, string status)
        {
            if (IsHandleCreated && !IsDisposed)
                Invoke(new Action(() => ShowLoadedTapeInfo(info, status)));
        }

        private static TapeVolumeInfo ParseVolumeInfo(ReadOnlySpan<byte> header)
        {
            if (header.Length < 28 || !IsMultiVolumeHeader(header))
                throw new InvalidDataException("有効な巻ヘッダーがありません。");
            var info = new TapeVolumeInfo(new Guid(header.Slice(8, 16)), BinaryPrimitives.ReadInt32LittleEndian(header.Slice(24, 4)), ReadVolumeSourcePath(header));
            if (info.Volume < 1)
                throw new InvalidDataException("巻番号が不正です。");
            return info;
        }

        private static TapeVolumeInfo? ReadTapeVolumeInfoAtIndex(ITapeDevice handle, uint fileIndex, int bufferSize)
        {
            var position = GetCurrentTapePosition(handle)
                ?? throw new IOException("現在位置を保存できないため、テープ情報を確認できません。");
            var method = position.PositionType == "Logical" ? TapeLogicalBlock : TapeAbsoluteBlock;
            try
            {
                MoveToFileIndexStart(handle, fileIndex);
                var media = GetMediaParameters(handle);
                ValidateTapeBufferSize(bufferSize, media.BlockSize);
                var buffer = new byte[bufferSize];
                var error = handle.Read(buffer, buffer.Length, out var length);
                if (error != 0 && error != ErrorFilemarkDetected && error != ErrorNoDataDetected && error != ErrorEndOfMedia)
                    throw CreateDetailedWin32Exception(error, "テープ情報の読み込みに失敗しました。バッファサイズも確認してください。");
                if (length == 0 || !IsMultiVolumeHeader(buffer.AsSpan(0, length)))
                    return null;
                return ParseVolumeInfo(buffer.AsSpan(0, length));
            }
            finally
            {
                var status = SetTapePositionStatus(handle, method, position.Partition, (uint)position.Block, (uint)(position.Block >> 32));
                EnsureTapeStatusSuccess(status, "テープ情報の確認後に位置を復元できませんでした。テープ位置を確認してください。");
            }
        }

        private async void RefreshLoadedTapeInfo(object? sender, EventArgs e)
        {
            var index = (uint)numericFileIndex.Value;
            var bufferSize = (int)numericBufferSizeKiB.Value * 1024;
            SetLoadedTapeInfoUnknown($"Index {index} を確認中...");
            TapeVolumeInfo? info = null;
            var succeeded = false;
            await ExecuteTapeOperationAsync("テープ情報の確認", false, handle =>
            {
                info = ReadTapeVolumeInfoAtIndex(handle, index, bufferSize);
                succeeded = true;
                return $"Index {index} のテープ情報を確認しました。";
            });
            if (succeeded)
            {
                if (info is null) SetLoadedTapeInfoUnknown($"Index {index}: 複数巻tarのヘッダーなし");
                else ShowLoadedTapeInfo(info, $"Index {index}、ヘッダー確認済み");
            }
            else SetLoadedTapeInfoUnknown("取得失敗。ログとテープ位置を確認してください");
        }
    }
}
