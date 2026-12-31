namespace SasahasoftTapeTestTool
{
    public partial class Form1
    {
        private bool _useVirtualTape;
        private IVirtualTape? _virtualTape;
        private string? _virtualTapePath;
        private string _physicalWindowTitle = string.Empty;

        private void InitializeVirtualTapeUi()
        {
            _physicalWindowTitle = Text;
            comboBoxTapeMode.SelectedIndex = 0;
            UpdateVirtualTapeUi();
        }

        private void TapeModeChanged(object? sender, EventArgs e)
        {
            _useVirtualTape = comboBoxTapeMode.SelectedIndex == 1;
            UpdateVirtualTapeUi();
            labelTapePosition.Text = "現在テープ位置: 未取得 (ドライブ変更)";
            labelTapeBlockSize.Text = "現在ブロックサイズ: 未取得 (ドライブ変更)";
            labelPartitionStatus.Text = "パーティション: 未取得 (ドライブ変更)";
            buttonEnableDriveCompression.Text = "ドライブ圧縮: 状態未確認";
            SetLoadedTapeInfoUnknown("ドライブ変更。指定Indexを確認してください");
            AppendLog($"[{DateTime.Now:HH:mm:ss}] 操作対象: {(_useVirtualTape ? "模擬ドライブ" : "物理ドライブ")}");
        }

        private void UpdateVirtualTapeUi()
        {
            var idle = _activeTapeOperationName is null;
            buttonSelectVirtualTape.Enabled = idle && _useVirtualTape;
            numericDriveIndex.Enabled = idle && !_useVirtualTape;
            Text = _useVirtualTape
                ? $"{_physicalWindowTitle} — 模擬: {(_virtualTapePath ?? "媒体未選択")}" : _physicalWindowTitle;
        }

        private void SetVirtualTapeUiEnabled(bool enabled)
        {
            comboBoxTapeMode.Enabled = enabled;
            buttonSelectVirtualTape.Enabled = enabled && _useVirtualTape;
            numericDriveIndex.Enabled = enabled && !_useVirtualTape;
        }

        private void CloseVirtualTapeUi()
        {
            _virtualTape?.Dispose();
            _virtualTape = null;
        }

        private void SelectVirtualTape(object? sender, EventArgs e)
        {
            SelectVirtualTapeCore(exchange: false);
        }

        private bool SelectVirtualTapeCore(bool exchange)
        {
            var choice = MessageBox.Show(this,
                "既存の模擬媒体を開くには [はい]、新しい模擬媒体を作成するには [いいえ] を選択してください。",
                "模擬媒体の選択", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (choice == DialogResult.Cancel) return false;

            var createNew = choice == DialogResult.No;
            string path;
            long capacity = 0;
            if (createNew)
            {
                using var dialog = new SaveFileDialog
                {
                    Title = "新しい模擬媒体ファイルを作成",
                    Filter = "模擬媒体ファイル (*.sttape)|*.sttape|すべてのファイル (*.*)|*.*",
                    DefaultExt = "sttape",
                    AddExtension = true,
                    OverwritePrompt = false
                };
                if (dialog.ShowDialog(this) != DialogResult.OK) return false;
                path = dialog.FileName;
                using var capacityDialog = new VirtualTapeCapacityForm();
                if (capacityDialog.ShowDialog(this) != DialogResult.OK) return false;
                capacity = capacityDialog.CapacityBytes;
            }
            else
            {
                using var dialog = new OpenFileDialog
                {
                    Title = "既存の模擬媒体ファイルを開く",
                    Filter = "模擬媒体ファイル (*.sttape)|*.sttape|すべてのファイル (*.*)|*.*",
                    CheckFileExists = true
                };
                if (dialog.ShowDialog(this) != DialogResult.OK) return false;
                path = dialog.FileName;
            }

            try
            {
                if (exchange)
                {
                    if (_virtualTape is null) throw new InvalidOperationException("交換する模擬媒体がありません。");
                    if (string.Equals(Path.GetFullPath(path), Path.GetFullPath(_virtualTapePath!), StringComparison.OrdinalIgnoreCase))
                        throw new IOException("現在の媒体とは別の模擬媒体を選択してください。");
                    _virtualTape.Mount(path, capacity, createNew);
                }
                else
                {
                    var replacement = new VirtualTapeBackend(path, capacity, createNew);
                    _virtualTape?.Dispose();
                    _virtualTape = replacement;
                }

                _virtualTapePath = path;
                UpdateVirtualTapeUi();
                SetLoadedTapeInfoUnknown("媒体変更。巻ヘッダー未確認");
                if (!exchange)
                {
                    labelTapePosition.Text = "現在テープ位置: 未取得 (媒体変更)";
                    labelTapeBlockSize.Text = "現在ブロックサイズ: 未取得 (媒体変更)";
                    labelPartitionStatus.Text = "パーティション: 未取得 (媒体変更)";
                }
                AppendLog($"[{DateTime.Now:HH:mm:ss}] 模擬媒体を選択: {path}, 容量={_virtualTape.Capacity:N0} バイト");
                return true;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException or InvalidOperationException)
            {
                AppendLog($"[{DateTime.Now:HH:mm:ss}] 模擬媒体の選択に失敗: {ex.Message}");
                MessageBox.Show(this, ex.Message, "模擬媒体", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }
    }
}
