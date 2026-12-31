namespace SasahasoftTapeTestTool
{
    internal sealed class VirtualTapeController : IDisposable
    {
        private readonly Form _owner;
        private readonly ComboBox _tapeModeSelector;
        private readonly Button _selectTapeButton;
        private readonly NumericUpDown _driveIndexSelector;
        private readonly Label _tapePositionLabel;
        private readonly Label _blockSizeLabel;
        private readonly Label _partitionStatusLabel;
        private readonly Func<bool> _isOperationIdle;
        private readonly Action<string> _appendLog;
        private readonly Action<string> _setLoadedTapeInfoUnknown;
        private readonly Action<Exception> _notifyException;
        private readonly string _physicalWindowTitle;
        private IVirtualTape? _tape;
        private string? _tapePath;

        internal VirtualTapeController(
            Form owner,
            ComboBox tapeModeSelector,
            Button selectTapeButton,
            NumericUpDown driveIndexSelector,
            Label tapePositionLabel,
            Label blockSizeLabel,
            Label partitionStatusLabel,
            Func<bool> isOperationIdle,
            Action<string> appendLog,
            Action<string> setLoadedTapeInfoUnknown,
            Action<Exception> notifyException)
        {
            _owner = owner;
            _tapeModeSelector = tapeModeSelector;
            _selectTapeButton = selectTapeButton;
            _driveIndexSelector = driveIndexSelector;
            _tapePositionLabel = tapePositionLabel;
            _blockSizeLabel = blockSizeLabel;
            _partitionStatusLabel = partitionStatusLabel;
            _isOperationIdle = isOperationIdle;
            _appendLog = appendLog;
            _setLoadedTapeInfoUnknown = setLoadedTapeInfoUnknown;
            _notifyException = notifyException;
            _physicalWindowTitle = owner.Text;
        }

        internal bool UseVirtualTape { get; private set; }
        internal IVirtualTape? Tape => _tape;

        internal void ModeChanged()
        {
            UseVirtualTape = _tapeModeSelector.SelectedIndex == 1;
            UpdateUi();
        }

        internal void UpdateUi()
        {
            var idle = _isOperationIdle();
            _selectTapeButton.Enabled = idle && UseVirtualTape;
            _driveIndexSelector.Enabled = idle && !UseVirtualTape;
            _owner.Text = UseVirtualTape
                ? $"{_physicalWindowTitle} — 模擬: {(_tapePath ?? "媒体未選択")}" : _physicalWindowTitle;
        }

        internal void SetUiEnabled(bool enabled)
        {
            _tapeModeSelector.Enabled = enabled;
            _selectTapeButton.Enabled = enabled && UseVirtualTape;
            _driveIndexSelector.Enabled = enabled && !UseVirtualTape;
        }

        internal bool SelectTape(bool exchange)
        {
            var choice = MessageBox.Show(_owner,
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
                if (dialog.ShowDialog(_owner) != DialogResult.OK) return false;
                path = dialog.FileName;
                using var capacityDialog = new VirtualTapeCapacityForm();
                if (capacityDialog.ShowDialog(_owner) != DialogResult.OK) return false;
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
                if (dialog.ShowDialog(_owner) != DialogResult.OK) return false;
                path = dialog.FileName;
            }

            try
            {
                if (exchange)
                {
                    if (_tape is null) throw new InvalidOperationException("交換する模擬媒体がありません。");
                    if (string.Equals(Path.GetFullPath(path), Path.GetFullPath(_tapePath!), StringComparison.OrdinalIgnoreCase))
                        throw new IOException("現在の媒体とは別の模擬媒体を選択してください。");
                    _tape.Mount(path, capacity, createNew);
                }
                else
                {
                    var replacement = new VirtualTapeBackend(path, capacity, createNew);
                    _tape?.Dispose();
                    _tape = replacement;
                }

                _tapePath = path;
                UpdateUi();
                _setLoadedTapeInfoUnknown("媒体変更。巻ヘッダー未確認");
                if (!exchange)
                {
                    _tapePositionLabel.Text = "現在テープ位置: 未取得 (媒体変更)";
                    _blockSizeLabel.Text = "現在ブロックサイズ: 未取得 (媒体変更)";
                    _partitionStatusLabel.Text = "パーティション: 未取得 (媒体変更)";
                }
                _appendLog($"[{DateTime.Now:HH:mm:ss}] 模擬媒体を選択: {path}, 容量={_tape.Capacity:N0} バイト");
                return true;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException or InvalidOperationException)
            {
                _appendLog($"[{DateTime.Now:HH:mm:ss}] 模擬媒体の選択に失敗: {ex.Message}");
                _notifyException(ex);
                return false;
            }
        }

        public void Dispose()
        {
            _tape?.Dispose();
            _tape = null;
        }
    }
}
