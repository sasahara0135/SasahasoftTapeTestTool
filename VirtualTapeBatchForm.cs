namespace SasahasoftTapeTestTool
{
    /// <summary>模擬媒体の一括作成を設定し、進行状況を表示する。</summary>
    public partial class VirtualTapeBatchForm : Form
    {
        /// <summary>一括作成処理のキャンセル要求元。</summary>
        private CancellationTokenSource? _cancellation;
        /// <summary>正常に作成済みの模擬媒体ファイル数。</summary>
        private int _created;

        /// <summary>デザイナー用に一括作成画面を初期化する。</summary>
        public VirtualTapeBatchForm() : this(null) { }

        internal VirtualTapeBatchForm(string? initialDirectory)
        {
            InitializeComponent();
            textDirectory.Text = initialDirectory ?? string.Empty;
        }

        /// <summary>選択された保存フォルダ。</summary>
        internal string? SelectedDirectory => string.IsNullOrWhiteSpace(textDirectory.Text) ? null : textDirectory.Text;

        private void buttonBrowse_Click(object sender, EventArgs e)
        {
            using var dialog = new FolderBrowserDialog
            {
                Description = "模擬媒体の保存フォルダを選択してください。",
                SelectedPath = textDirectory.Text,
                UseDescriptionForTitle = true
            };
            if (dialog.ShowDialog(this) == DialogResult.OK) textDirectory.Text = dialog.SelectedPath;
        }

        private async void buttonCreate_Click(object sender, EventArgs e)
        {
            string[] paths;
            long capacity;
            try
            {
                paths = VirtualTapeBatchCreator.GetPaths(textDirectory.Text, textPrefix.Text, (int)numericCount.Value);
                capacity = checked((long)numericCapacity.Value * 1024 * 1024 * 1024);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or OverflowException)
            {
                MessageBox.Show(this, ex.Message, "入力エラー", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _created = 0;
            using var cancellation = new CancellationTokenSource();
            _cancellation = cancellation;
            SetInputEnabled(false);
            labelStatus.Text = $"作成中: 0 / {paths.Length} 本";
            IProgress<int> progress = new Progress<int>(count =>
            {
                if (ReferenceEquals(_cancellation, cancellation) && !cancellation.IsCancellationRequested)
                    labelStatus.Text = $"作成中: {count} / {paths.Length} 本";
            });
            try
            {
                var count = await Task.Run(() => VirtualTapeBatchCreator.Create(paths, capacity, cancellation.Token, count =>
                {
                    Interlocked.Exchange(ref _created, count);
                    progress.Report(count);
                }));
                labelStatus.Text = $"作成完了: {count} / {paths.Length} 本";
                MessageBox.Show(this, $"模擬媒体を {count} 本作成しました。", "作成完了", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (OperationCanceledException)
            {
                labelStatus.Text = $"キャンセル: {_created} / {paths.Length} 本作成済み";
                MessageBox.Show(this, $"キャンセルしました。作成済みの {_created} 本は保存されています。", "キャンセル", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                labelStatus.Text = $"作成失敗: {_created} / {paths.Length} 本作成済み";
                MessageBox.Show(this, $"{ex.Message}\n{ex.InnerException?.Message}", "作成失敗", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                _cancellation = null;
                SetInputEnabled(true);
            }
        }

        private void buttonClose_Click(object sender, EventArgs e)
        {
            if (_cancellation is null) Close();
            else { _cancellation.Cancel(); buttonClose.Enabled = false; labelStatus.Text = "キャンセル中..."; }
        }

        private void SetInputEnabled(bool enabled)
        {
            textDirectory.Enabled = textPrefix.Enabled = numericCapacity.Enabled = numericCount.Enabled = buttonBrowse.Enabled = buttonCreate.Enabled = enabled;
            buttonClose.Enabled = true;
            buttonClose.Text = enabled ? "閉じる" : "キャンセル";
        }

        /// <inheritdoc />
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (_cancellation is not null)
            {
                e.Cancel = true;
                _cancellation.Cancel();
                buttonClose.Enabled = false;
                labelStatus.Text = "キャンセル中...";
            }
        }
    }
}
