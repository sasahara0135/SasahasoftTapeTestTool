namespace SasahasoftTapeTestTool
{
    internal sealed class VirtualTapeController : IDisposable
    {
        /// <summary>フォーム全体を表示する親ウィンドウ。</summary>
        private readonly Form _owner;
        /// <summary>物理テープと模擬テープを切り替える選択欄。</summary>
        private readonly ComboBox _tapeModeSelector;
        /// <summary>模擬媒体を選択するボタン。</summary>
        private readonly Button _selectTapeButton;
        /// <summary>物理ドライブ番号を選択する数値欄。</summary>
        private readonly NumericUpDown _driveIndexSelector;
        /// <summary>現在テープ位置を表示するラベル。</summary>
        private readonly Label _tapePositionLabel;
        /// <summary>現在ブロックサイズを表示するラベル。</summary>
        private readonly Label _blockSizeLabel;
        /// <summary>パーティション状態を表示するラベル。</summary>
        private readonly Label _partitionStatusLabel;
        /// <summary>テープ操作がアイドルかを判定する処理。</summary>
        private readonly Func<bool> _isOperationIdle;
        /// <summary>操作ログにメッセージを追加する処理。</summary>
        private readonly Action<string> _appendLog;
        /// <summary>装填媒体の巻ヘッダー状態を未確認にする処理。</summary>
        private readonly Action<string> _setLoadedTapeInfoUnknown;
        /// <summary>例外を画面へ通知する処理。</summary>
        private readonly Action<Exception> _notifyException;
        /// <summary>物理テープモードの元のウィンドウタイトル。</summary>
        private readonly string _physicalWindowTitle;
        /// <summary>現在選択または交換中の模擬媒体。</summary>
        private IVirtualTape? _tape;
        /// <summary>現在選択中の模擬媒体ファイルのパス。</summary>
        private string? _tapePath;

        /// <summary>媒体選択に必要なフォーム部品と通知先を設定する。</summary>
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

        /// <summary>模擬ドライブが選択されているかを返す。</summary>
        internal bool UseVirtualTape { get; private set; }
        /// <summary>選択中の模擬媒体を返す。未選択時は null。</summary>
        internal IVirtualTape? Tape => _tape;
        /// <summary>模擬媒体の選択または作成に最後に使ったフォルダ。</summary>
        internal string? LastDirectory { get; set; }

        /// <summary>ドライブ選択を内部状態と画面に反映する。</summary>
        internal void ModeChanged()
        {
            UseVirtualTape = _tapeModeSelector.SelectedIndex == 1;
            UpdateUi();
        }

        /// <summary>操作状態とドライブ種別に応じて選択欄とタイトルを更新する。</summary>
        internal void UpdateUi()
        {
            var idle = _isOperationIdle();
            _selectTapeButton.Enabled = idle && UseVirtualTape;
            _driveIndexSelector.Enabled = idle && !UseVirtualTape;
            _owner.Text = UseVirtualTape
                ? $"{_physicalWindowTitle} — 模擬: {(_tapePath ?? "媒体未選択")}" : _physicalWindowTitle;
        }

        /// <summary>処理中のドライブ・媒体切り替えを制限する。</summary>
        internal void SetUiEnabled(bool enabled)
        {
            _tapeModeSelector.Enabled = enabled;
            _selectTapeButton.Enabled = enabled && UseVirtualTape;
            _driveIndexSelector.Enabled = enabled && !UseVirtualTape;
        }

        /// <summary>模擬媒体を作成または選択し、交換時は現在と異なる媒体を装填する。</summary>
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
                    OverwritePrompt = false,
                    InitialDirectory = LastDirectory ?? string.Empty
                };
                if (dialog.ShowDialog(_owner) != DialogResult.OK) return false;
                path = dialog.FileName;
                LastDirectory = Path.GetDirectoryName(Path.GetFullPath(path));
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
                    CheckFileExists = true,
                    InitialDirectory = LastDirectory ?? string.Empty
                };
                if (dialog.ShowDialog(_owner) != DialogResult.OK) return false;
                path = dialog.FileName;
                LastDirectory = Path.GetDirectoryName(Path.GetFullPath(path));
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

        /// <summary>保持している模擬媒体を閉じる。</summary>
        public void Dispose()
        {
            _tape?.Dispose();
            _tape = null;
        }
    }
}
