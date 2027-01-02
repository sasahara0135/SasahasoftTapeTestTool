using Microsoft.Win32.SafeHandles;
using System.Diagnostics;
using System.ComponentModel;
using System.Formats.Tar;
using System.IO.Compression;
using System.Text;
using System.Runtime.InteropServices;
using System.Reflection;
using static SasahasoftTapeTestTool.ArchiveMetadata;
using static SasahasoftTapeTestTool.DiskFailures;

namespace SasahasoftTapeTestTool
{
    /// <summary>
    /// テープドライブ(\\.\TAPEn)を Win32 テープ API および SCSI パススルーで直接操作する検証用メイン画面。
    /// 位置移動・ファイル読み書き・フォルダのアーカイブ保存/復元・消去・パーティーション操作・ドライブ設定を提供する。
    /// </summary>
    public partial class Form1 : Form
    {
        /// <summary>CreateFile 用アクセス権: 読み取り (GENERIC_READ)。</summary>
        private const uint GenericRead = 0x80000000;
        /// <summary>CreateFile 用アクセス権: 書き込み (GENERIC_WRITE)。</summary>
        private const uint GenericWrite = 0x40000000;
        /// <summary>CreateFile 用共有モード: 他プロセスからの読み取りを許可 (FILE_SHARE_READ)。</summary>
        private const uint FileShareRead = 0x00000001;
        /// <summary>CreateFile 用共有モード: 他プロセスからの書き込みを許可 (FILE_SHARE_WRITE)。</summary>
        private const uint FileShareWrite = 0x00000002;
        /// <summary>CreateFile 用作成方法: 既存デバイスを開く (OPEN_EXISTING)。</summary>
        private const uint OpenExisting = 3;

        /// <summary>SetTapePosition 用移動方法: 指定数の FileMark 分だけ前後に移動 (TAPE_SPACE_FILEMARKS)。</summary>
        private const uint TapeSpaceFilemarks = 6;
        /// <summary>SetTapePosition 用移動方法: テープ先頭へ巻き戻し (TAPE_REWIND)。</summary>
        private const uint TapeRewind = 0;
        /// <summary>WriteTapemark 用マーク種別: FileMark (TAPE_FILEMARKS)。</summary>
        private const uint TapeFilemarks = 1;
        /// <summary>PrepareTape 用操作: テープをアンロードする (TAPE_UNLOAD)。</summary>
        private const uint TapeUnload = 1;
        /// <summary>PrepareTape 用操作: テープの張力を調整する (TAPE_TENSION)。</summary>
        private const uint TapeTension = 2;
        /// <summary>GetTapePosition 用: 絶対位置 (TAPE_ABSOLUTE_POSITION)。</summary>
        private const uint TapeAbsolutePosition = 0;
        /// <summary>GetTapePosition 用: 論理位置 (TAPE_LOGICAL_POSITION)。</summary>
        private const uint TapeLogicalPosition = 1;
        /// <summary>SetTapePosition 用: 絶対ブロック (TAPE_ABSOLUTE_BLOCK)。</summary>
        private const uint TapeAbsoluteBlock = 1;
        /// <summary>SetTapePosition 用: 論理ブロック (TAPE_LOGICAL_BLOCK)。</summary>
        private const uint TapeLogicalBlock = 2;
        /// <summary>EraseTape 用消去方式: ショート消去 (TAPE_ERASE_SHORT)。</summary>
        private const uint TapeEraseShort = 0;
        /// <summary>EraseTape 用消去方式: ロング消去 (TAPE_ERASE_LONG)。</summary>
        private const uint TapeEraseLong = 1;
        /// <summary>CreateTapePartition 用方式: サイズ指定パーティーション (TAPE_INITIATOR_PARTITIONS)。</summary>
        private const uint TapeInitiatorPartitions = 2;
        /// <summary>CreateTapePartition 用方式: パーティーション数指定 (TAPE_SELECT_PARTITIONS)。パーティーション解除(1分割化)に使用。</summary>
        private const uint TapeSelectPartitions = 1;
        /// <summary>SCSI コマンド: MODE SELECT(6) のオペレーションコード。</summary>
        private const byte ScsiOpModeSelect6 = 0x15;
        /// <summary>SCSI モードページ: Medium Partition ページ (0x11)。</summary>
        private const byte ScsiPageMediumPartition = 0x11;
        /// <summary>SCSI パススルーのデータ転送方向: ホスト→デバイス (SCSI_IOCTL_DATA_OUT)。</summary>
        private const byte SptDataOut = 0;
        /// <summary>SCSI パススルーで受け取るセンスデータバッファのバイト数。</summary>
        private const int SenseBufferLength = 32;
        /// <summary>MODE SELECT で送信するパラメータデータ(モードパラメータヘッダ4バイト + ページ8バイト)のバイト数。</summary>
        private const int ModeSelectParameterLength = 12;
        /// <summary>NULL パディング用バイト数。現在は未使用。</summary>
        private const int NullPaddingBytes = 1024;
        /// <summary>アーカイブ先頭に付与する独自マジックヘッダのバイト数。</summary>
        private const int ArchiveMagicHeaderLength = 16;


        /// <summary>Win32 エラー: FileMark を検出した (ERROR_FILEMARK_DETECTED)。読み込み終了判定に使用。</summary>
        internal const int ErrorFilemarkDetected = 1101;
        /// <summary>Win32 エラー: テープ先頭(BOM)に到達した (ERROR_BEGINNING_OF_MEDIA)。現在 Index 算出の終了判定に使用。</summary>
        private const int ErrorBeginningOfMedia = 1102;
        /// <summary>Win32 エラー: データ終端を検出した (ERROR_NO_DATA_DETECTED)。読み込み終了判定に使用。</summary>
        private const int ErrorNoDataDetected = 1104;
        /// <summary>Win32 エラー: 媒体終端に到達した (ERROR_END_OF_MEDIA)。読み込み終了判定に使用。</summary>
        private const int ErrorEndOfMedia = 1100;
        /// <summary>Win32 エラー: ドライブが要求機能に未対応 (ERROR_INVALID_FUNCTION)。代替手段へのフォールバック判定に使用。</summary>
        private const int ErrorInvalidFunction = 1;


        /// <summary>フォルダ保存時に使用するアーカイブ形式。画面のトグルボタンで切り替える。</summary>
        private ArchiveFormat _selectedArchiveFormat = ArchiveFormat.Tar;
        /// <summary>実行中のテープ操作名。操作していない場合は null。</summary>
        private string? _activeTapeOperationName;
        /// <summary>
        /// キャンセル可能な処理を実行中の場合、そのキャンセル要求元。実行中でなければ null。
        /// キャンセルボタンから参照される。
        /// </summary>
        private CancellationTokenSource? _activeOperationCancellation;
        /// <summary>現在の位置確認をキャンセルした際に先頭へ巻き戻すかを示す。</summary>
        private bool _rewindOnPositionCancellation;
        /// <summary>遅延した進捗通知が終了済み操作の表示を変更しないようにする世代番号。</summary>
        private long _ioProgressGeneration;
        /// <summary>I/O操作の経過時間を表示するUIタイマー。</summary>
        private readonly System.Windows.Forms.Timer _ioElapsedTimer = new() { Interval = 250 };
        /// <summary>実行中I/O操作の経過時間計測用ストップウォッチ。</summary>
        private readonly Stopwatch _ioElapsedStopwatch = new();
        /// <summary>進捗表示と速度計算に使用する I/O 状態スナップショット。</summary>
        private IoStatus.IoStatusSnapshot? _ioStatusSnapshot;
        /// <summary>処理中に記録するディスク入出力失敗の一覧。</summary>
        private readonly List<DiskFailures.DiskFailure> _diskFailures = new();
        /// <summary>ドライブ選択設定の読み書きを行う設定ストア。</summary>
        private readonly UserPreferencesStore _preferencesStore;
        /// <summary>模擬テープの選択、交換、画面状態を管理するコントローラー。</summary>
        private VirtualTapeController _virtualTapeController = null!;
        /// <summary>模擬ドライブが選択されているかを返す。</summary>
        private bool _useVirtualTape => _virtualTapeController.UseVirtualTape;
        /// <summary>選択中の模擬媒体を返す。</summary>
        private IVirtualTape? _virtualTape => _virtualTapeController.Tape;
        /// <summary>パーティション作成に指定するサイズ（MiB）。</summary>
        private uint _partitionSizeMb = 1024;

        /// <summary>
        /// アーカイブ先頭マジックヘッダの識別文字列 "SSTARCHIVEFMT01"(15バイト)。
        /// <see cref="BuildArchiveMagicHeader"/> と <see cref="TryReadArchiveMagicHeader"/> で使用する。
        /// </summary>
        private static readonly byte[] ArchiveMagicPrefix = "SSTARCHIVEFMT01"u8.ToArray();

        /// <summary>テープへ保存するアーカイブの形式。</summary>
        private enum ArchiveFormat
        {
            /// <summary>gzip 圧縮した tar (tar.gz)。マジックヘッダ上の値は 1。</summary>
            TarGz,
            /// <summary>無圧縮の tar。マジックヘッダ上の値は 2。</summary>
            Tar
        }

        /// <summary>
        /// 画面を初期化し、消去方式の既定値(ショート消去)とアーカイブ形式ボタンの表示を設定する。
        /// </summary>
        public Form1() : this(UserPreferencesStore.CreateDefault())
        {
        }

        internal Form1(UserPreferencesStore preferencesStore)
        {
            _preferencesStore = preferencesStore;
            InitializeComponent();
            var fileVersion = typeof(Form1).Assembly.GetCustomAttribute<AssemblyFileVersionAttribute>()?.Version;
            Text = $"{Text} (ファイルバージョン: {(string.IsNullOrWhiteSpace(fileVersion) ? "不明" : fileVersion)})";
            InitializeVirtualTapeUi();
            comboBoxEraseType.SelectedIndex = 0;
            UpdateArchiveFormatToggleButtonText();
            buttonEnableDriveCompression.Text = "ドライブ圧縮: 状態未確認";
            numericDriveIndex.ValueChanged += (_, _) =>
            {
                buttonEnableDriveCompression.Text = "ドライブ圧縮: 状態未確認";
                labelPartitionStatus.Text = "パーティション: 未取得 (ドライブ変更)";
                labelTapePosition.Text = "現在テープ位置: 未取得 (ドライブ変更)";
                labelTapeBlockSize.Text = "現在ブロックサイズ: 未取得 (ドライブ変更)";
                SetLoadedTapeInfoUnknown("ドライブ変更。指定Indexを確認してください");
            };
            numericFileIndex.ValueChanged += (_, _) => SetLoadedTapeInfoUnknown("Index変更。指定Indexを確認してください");
            string? settingsError = null;
            try
            {
                var preferences = _preferencesStore.Load();
                if (preferences is not null)
                {
                    if (preferences.DriveIndex < numericDriveIndex.Minimum || preferences.DriveIndex > numericDriveIndex.Maximum)
                        throw new InvalidDataException("保存されたドライブ番号が指定可能な範囲外です。");
                    numericDriveIndex.Value = preferences.DriveIndex;
                    _virtualTapeController.LastDirectory = preferences.VirtualTapeDirectory;
                    comboBoxTapeMode.SelectedIndex = preferences.UseVirtualTape ? 1 : 0;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException or NotSupportedException)
            {
                settingsError = ex.Message;
            }
            Shown += (_, _) =>
            {
                if (settingsError is not null)
                {
                    var message = $"ドライブ設定を読み込めませんでした。既定値で開始し、終了時に現在の設定を保存します。\n\n{settingsError}";
                    AppendLog(message);
                    MessageBox.Show(this, message, "設定の読み込み失敗", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                else if (!_useVirtualTape)
                    buttonCheckDriveCompression_Click(this, EventArgs.Empty);
            };
            _ioElapsedTimer.Tick += (_, _) =>
            {
                UpdateIoElapsedLabel();
                UpdateIoStatus();
            };
        }

        /// <summary>テープ操作中はフォームの終了要求を取り消す。</summary>
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);

            if (_activeTapeOperationName is not null)
            {
                e.Cancel = true;
                if (e.CloseReason == CloseReason.UserClosing)
                {
                    var message = $"{_activeTapeOperationName} の処理中は終了できません。処理が完了してから、再度終了してください。";
                    AppendLog($"[{DateTime.Now:HH:mm:ss}] {message}");
                    MessageBox.Show(this, message, "終了できません", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            if (e.Cancel) return;

            try
            {
                _preferencesStore.Save(new UserPreferences
                {
                    Version = 1,
                    UseVirtualTape = _useVirtualTape,
                    DriveIndex = (int)numericDriveIndex.Value,
                    VirtualTapeDirectory = _virtualTapeController.LastDirectory
                });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or InvalidOperationException)
            {
                var message = $"ドライブ設定を保存できませんでした。設定を保存せずに終了しますか？\n\n{ex.Message}";
                AppendLog(message);
                e.Cancel = MessageBox.Show(this, message, "設定の保存失敗", MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes;
            }
        }

        /// <summary>模擬媒体コントローラーと画面上の切り替え操作を接続する。</summary>
        private void InitializeVirtualTapeUi()
        {
            _virtualTapeController = new VirtualTapeController(
                this, comboBoxTapeMode, buttonSelectVirtualTape, numericDriveIndex,
                labelTapePosition, labelTapeBlockSize, labelPartitionStatus,
                () => _activeTapeOperationName is null, AppendLog, SetLoadedTapeInfoUnknown,
                exception => MessageBox.Show(this, exception.Message, "模擬媒体", MessageBoxButtons.OK, MessageBoxIcon.Error));
            comboBoxTapeMode.SelectedIndex = 0;
            _virtualTapeController.UpdateUi();
        }

        /// <summary>ドライブ種別の変更を反映し、以前の媒体情報を未取得に戻す。</summary>
        private void TapeModeChanged(object? sender, EventArgs e)
        {
            _virtualTapeController.ModeChanged();
            labelTapePosition.Text = "現在テープ位置: 未取得 (ドライブ変更)";
            labelTapeBlockSize.Text = "現在ブロックサイズ: 未取得 (ドライブ変更)";
            labelPartitionStatus.Text = "パーティション: 未取得 (ドライブ変更)";
            buttonEnableDriveCompression.Text = "ドライブ圧縮: 状態未確認";
            SetLoadedTapeInfoUnknown("ドライブ変更。指定Indexを確認してください");
            AppendLog($"[{DateTime.Now:HH:mm:ss}] 操作対象: {(_useVirtualTape ? "模擬ドライブ" : "物理ドライブ")}");
        }

        /// <summary>模擬媒体の選択操作を有効または無効にする。</summary>
        private void SetVirtualTapeUiEnabled(bool enabled) => _virtualTapeController.SetUiEnabled(enabled);
        /// <summary>選択中の模擬媒体を閉じる。</summary>
        private void CloseVirtualTapeUi() => _virtualTapeController.Dispose();
        /// <summary>通常操作用の模擬媒体選択を開始する。</summary>
        private void SelectVirtualTape(object? sender, EventArgs e) => _virtualTapeController.SelectTape(exchange: false);
        /// <summary>模擬媒体の一括作成画面を開く。</summary>
        private void CreateVirtualTapes(object? sender, EventArgs e)
        {
            using var dialog = new VirtualTapeBatchForm(_virtualTapeController.LastDirectory);
            dialog.ShowDialog(this);
            if (dialog.SelectedDirectory is string directory && Path.IsPathFullyQualified(directory) && Directory.Exists(directory))
                _virtualTapeController.LastDirectory = directory;
        }
        /// <summary>通常選択または複数巻の媒体交換を実行する。</summary>
        private bool SelectVirtualTapeCore(bool exchange) => _virtualTapeController.SelectTape(exchange);

        /// <summary>フォーム終了時に模擬テープを閉じる。</summary>
        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            CloseVirtualTapeUi();
            base.OnFormClosed(e);
        }

        /// <summary>選択された模擬媒体または物理ドライブを共通インターフェースで開く。</summary>
        private static ITapeDevice OpenTapeDevice(bool useVirtualTape, IVirtualTape? virtualTape, uint driveIndex, bool writeAccess)
        {
            if (useVirtualTape)
            {
                return new VirtualTapeDevice(virtualTape
                    ?? throw new IOException("模擬テープが選択されていません。模擬テープを作成するか開いてから操作してください。"));
            }

            return new PhysicalTapeDevice(OpenTapeHandle(driveIndex, writeAccess));
        }

        /// <summary>物理ドライブ専用操作に模擬媒体が渡された場合は拒否する。</summary>
        private static void EnsurePhysicalTape(ITapeDevice device, string operationName)
        {
            if (device.IsVirtual)
            {
                throw new NotSupportedException($"模擬テープは{operationName}に対応していません。");
            }
        }

        /// <summary>テープデバイスのハンドルを開く (kernel32 CreateFileW)。</summary>
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern SafeFileHandle CreateFile(
            string lpFileName,
            uint dwDesiredAccess,
            uint dwShareMode,
            nint lpSecurityAttributes,
            uint dwCreationDisposition,
            uint dwFlagsAndAttributes,
            nint hTemplateFile);

        /// <summary>GetTapeParameters で取得するドライブ情報 (TAPE_GET_DRIVE_PARAMETERS)。</summary>
        [StructLayout(LayoutKind.Sequential)]
        internal struct TapeGetDriveParameters
        {
            /// <summary>ECC(誤り訂正)が有効か。</summary>
            [MarshalAs(UnmanagedType.U1)]
            public bool ECC;
            /// <summary>ハードウェア圧縮が有効か。</summary>
            [MarshalAs(UnmanagedType.U1)]
            public bool Compression;
            /// <summary>データパディングが有効か。</summary>
            [MarshalAs(UnmanagedType.U1)]
            public bool DataPadding;
            /// <summary>Setmark の通知が有効か。</summary>
            [MarshalAs(UnmanagedType.U1)]
            public bool ReportSetmarks;
            /// <summary>既定ブロックサイズ(バイト)。</summary>
            public uint DefaultBlockSize;
            /// <summary>最大ブロックサイズ(バイト)。</summary>
            public uint MaximumBlockSize;
            /// <summary>最小ブロックサイズ(バイト)。</summary>
            public uint MinimumBlockSize;
            /// <summary>作成可能な最大パーティーション数。</summary>
            public uint MaximumPartitionCount;
            /// <summary>ドライブ機能フラグ(下位32ビット)。</summary>
            public uint FeaturesLow;
            /// <summary>ドライブ機能フラグ(上位32ビット)。</summary>
            public uint FeaturesHigh;
            /// <summary>EOT 警告ゾーンのサイズ(バイト)。</summary>
            public uint EOTWarningZoneSize;
        }

        /// <summary>GetTapeParameters で取得する媒体情報 (TAPE_GET_MEDIA_PARAMETERS)。</summary>
        [StructLayout(LayoutKind.Sequential)]
        internal struct TapeGetMediaParameters
        {
            /// <summary>媒体の総容量(バイト)。</summary>
            public long Capacity;
            /// <summary>媒体の残り容量(バイト)。</summary>
            public long Remaining;
            /// <summary>媒体のブロックサイズ(バイト)。0 は可変長ブロック。</summary>
            public uint BlockSize;
            /// <summary>媒体上のパーティーション数。</summary>
            public uint PartitionCount;
            /// <summary>媒体が書き込み禁止か。</summary>
            [MarshalAs(UnmanagedType.U1)]
            public bool WriteProtected;
        }

        /// <summary>SetTapeParameters で設定するドライブ情報 (TAPE_SET_DRIVE_PARAMETERS)。</summary>
        [StructLayout(LayoutKind.Sequential)]
        internal struct TapeSetDriveParameters
        {
            /// <summary>ECC(誤り訂正)を有効にするか。</summary>
            [MarshalAs(UnmanagedType.U1)]
            public bool ECC;
            /// <summary>ハードウェア圧縮を有効にするか。</summary>
            [MarshalAs(UnmanagedType.U1)]
            public bool Compression;
            /// <summary>データパディングを有効にするか。</summary>
            [MarshalAs(UnmanagedType.U1)]
            public bool DataPadding;
            /// <summary>Setmark の通知を有効にするか。</summary>
            [MarshalAs(UnmanagedType.U1)]
            public bool ReportSetmarks;
            /// <summary>EOT 警告ゾーンのサイズ(バイト)。</summary>
            public uint EOTWarningZoneSize;
        }

        /// <summary>SCSI パススルー要求ヘッダ (SCSI_PASS_THROUGH)。</summary>
        [StructLayout(LayoutKind.Sequential)]
        internal struct ScsiPassThrough
        {
            /// <summary>この構造体のサイズ(バイト)。</summary>
            public ushort Length;
            /// <summary>コマンド完了後に返される SCSI ステータス。0 が正常(GOOD)。</summary>
            public byte ScsiStatus;
            /// <summary>SCSI パス ID。ポートドライバが設定する。</summary>
            public byte PathId;
            /// <summary>SCSI ターゲット ID。ポートドライバが設定する。</summary>
            public byte TargetId;
            /// <summary>論理ユニット番号。ポートドライバが設定する。</summary>
            public byte Lun;
            /// <summary>CDB の有効バイト数。</summary>
            public byte CdbLength;
            /// <summary>センスデータバッファのバイト数。</summary>
            public byte SenseInfoLength;
            /// <summary>データ転送方向 (<see cref="SptDataOut"/> など)。</summary>
            public byte DataIn;
            /// <summary>転送するデータのバイト数。</summary>
            public uint DataTransferLength;
            /// <summary>タイムアウト(秒)。</summary>
            public uint TimeOutValue;
            /// <summary>この構造体の先頭からデータバッファまでのオフセット。</summary>
            public nint DataBufferOffset;
            /// <summary>この構造体の先頭からセンスデータバッファまでのオフセット。</summary>
            public uint SenseInfoOffset;

            /// <summary>コマンド記述ブロック(CDB)。最大16バイト。</summary>
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
            public byte[] Cdb;
        }

        /// <summary>SCSI パススルー要求ヘッダにセンスバッファとデータバッファを連結した送受信用構造体。</summary>
        [StructLayout(LayoutKind.Sequential)]
        internal struct ScsiPassThroughWithBuffers
        {
            /// <summary>SCSI パススルー要求ヘッダ。</summary>
            public ScsiPassThrough Spt;

            /// <summary>デバイスから返されるセンスデータ。</summary>
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = SenseBufferLength)]
            public byte[] Sense;

            /// <summary>デバイスへ送信する MODE SELECT パラメータデータ。</summary>
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = ModeSelectParameterLength)]
            public byte[] Data;
        }

        /// <summary>テープへの Win32 WriteFile 呼び出し単位の集計結果。</summary>
        private readonly record struct TapeWriteStatistics(
            long WriteCallCount,
            int MinimumWriteSize,
            int MaximumWriteSize,
            long TotalBytesWritten);

        /// <summary>
        /// テープハンドルへ書き込む書き込み専用ストリーム。
        /// 書き込まれたデータをバッファリングし、媒体ブロックサイズの倍数単位で WriteFile する。
        /// 最終フラッシュ時はブロックサイズに満たない端数をゼロ埋めして書き込む。
        /// シーク・読み込みには対応しない。
        /// </summary>
        private sealed class TapeWriteStream : Stream
        {
            /// <summary>書き込み先テープのハンドル。</summary>
            private readonly ITapeDevice _handle;
            /// <summary>書き込み単位となる媒体ブロックサイズ(1 以上)。</summary>
            private readonly int _blockSize;
            /// <summary>書き込み待ちデータを保持するバッファ。</summary>
            private readonly byte[] _writeBuffer;
            /// <summary>進捗通知コールバック。null の場合は通知しない。</summary>
            private readonly Action<long>? _progressCallback;
            /// <summary>書き込み中断用のキャンセルトークン。</summary>
            private readonly CancellationToken _cancellationToken;
            /// <summary><see cref="_writeBuffer"/> に蓄積されている未書き込みバイト数。</summary>
            private int _writeBufferCount;
            /// <summary>成功した Win32 WriteFile の呼び出し回数。</summary>
            private long _writeCallCount;
            /// <summary>成功した WriteFile の最小バイト数。</summary>
            private int _minimumWriteSize = int.MaxValue;
            /// <summary>成功した WriteFile の最大バイト数。</summary>
            private int _maximumWriteSize;

            /// <summary>テープ書き込みストリームを生成する。</summary>
            /// <param name="handle">書き込み先テープのハンドル。</param>
            /// <param name="blockSize">媒体ブロックサイズ。0 以下の場合は 1 (ブロック境界なし)として扱う。</param>
            /// <param name="bufferSize">テープ書き込みバッファサイズ。</param>
            /// <param name="progressCallback">完了した累計書き込みバイト数を受け取るコールバック。不要なら null。</param>
            /// <param name="cancellationToken">書き込み中断用のキャンセルトークン。</param>
            public TapeWriteStream(ITapeDevice handle, int blockSize, int bufferSize, Action<long>? progressCallback, CancellationToken cancellationToken)
            {
                _handle = handle;
                _blockSize = blockSize <= 0 ? 1 : blockSize;
                _writeBuffer = new byte[bufferSize];
                _progressCallback = progressCallback;
                _cancellationToken = cancellationToken;
            }

            /// <summary>テープへ実際に書き込んだ累計バイト数(ゼロ埋め分を含む)。</summary>
            public long TotalBytesWritten { get; private set; }

            /// <summary>完了した WriteFile 呼び出しのサイズ統計を取得する。</summary>
            public TapeWriteStatistics GetWriteStatistics()
                => new(
                    _writeCallCount,
                    _writeCallCount == 0 ? 0 : _minimumWriteSize,
                    _maximumWriteSize,
                    TotalBytesWritten);

            /// <summary>読み込み非対応のため常に false。</summary>
            public override bool CanRead => false;
            /// <summary>シーク非対応のため常に false。</summary>
            public override bool CanSeek => false;
            /// <summary>書き込み専用のため常に true。</summary>
            public override bool CanWrite => true;
            /// <summary>非対応。参照すると <see cref="NotSupportedException"/> をスローする。</summary>
            public override long Length => throw new NotSupportedException();
            /// <summary>非対応。参照・設定すると <see cref="NotSupportedException"/> をスローする。</summary>
            public override long Position
            {
                get => throw new NotSupportedException();
                set => throw new NotSupportedException();
            }

            /// <summary>
            /// バッファ内の全データをテープへ書き込む。
            /// ブロックサイズに満たない端数はゼロ埋めして1ブロックとして書き込む。
            /// </summary>
            public override void Flush()
            {
                FlushWriteBuffer(forceFinal: true);
            }

            /// <summary>非対応。<see cref="NotSupportedException"/> をスローする。</summary>
            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

            /// <summary>非対応。<see cref="NotSupportedException"/> をスローする。</summary>
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

            /// <summary>非対応。<see cref="NotSupportedException"/> をスローする。</summary>
            public override void SetLength(long value) => throw new NotSupportedException();

            /// <summary>
            /// データをバッファへ追加し、ブロックサイズの倍数分が溜まったらテープへ書き込む。
            /// </summary>
            /// <exception cref="OperationCanceledException">キャンセルが要求された場合。</exception>
            /// <exception cref="IOException">バッファが飽和した場合、またはテープ書き込みに失敗した場合。</exception>
            public override void Write(byte[] buffer, int offset, int count)
            {
                while (count > 0)
                {
                    _cancellationToken.ThrowIfCancellationRequested();

                    var writable = Math.Min(count, _writeBuffer.Length - _writeBufferCount);
                    Buffer.BlockCopy(buffer, offset, _writeBuffer, _writeBufferCount, writable);
                    _writeBufferCount += writable;
                    offset += writable;
                    count -= writable;

                    FlushWriteBuffer(forceFinal: false);

                    if (_writeBufferCount == _writeBuffer.Length)
                    {
                        throw new IOException("テープ書き込みバッファが飽和しました。");
                    }
                }
            }

            /// <summary>
            /// データをバッファへ追加し、ブロックサイズの倍数分が溜まったらテープへ書き込む (Span 版)。
            /// </summary>
            /// <exception cref="OperationCanceledException">キャンセルが要求された場合。</exception>
            /// <exception cref="IOException">バッファが飽和した場合、またはテープ書き込みに失敗した場合。</exception>
            public override void Write(ReadOnlySpan<byte> buffer)
            {
                while (!buffer.IsEmpty)
                {
                    _cancellationToken.ThrowIfCancellationRequested();

                    var writable = Math.Min(buffer.Length, _writeBuffer.Length - _writeBufferCount);
                    buffer[..writable].CopyTo(_writeBuffer.AsSpan(_writeBufferCount, writable));
                    _writeBufferCount += writable;
                    buffer = buffer[writable..];

                    FlushWriteBuffer(forceFinal: false);

                    if (_writeBufferCount == _writeBuffer.Length)
                    {
                        throw new IOException("テープ書き込みバッファが飽和しました。");
                    }
                }
            }

            /// <summary>
            /// バッファの内容をテープへ書き出す。
            /// 通常時はブロックサイズの倍数分だけ書き出して端数をバッファ先頭へ残し、
            /// 最終時は端数をゼロ埋めしてすべて書き出す。
            /// </summary>
            /// <param name="forceFinal">true の場合、端数をゼロ埋めしてバッファを空にする。</param>
            private void FlushWriteBuffer(bool forceFinal)
            {
                _cancellationToken.ThrowIfCancellationRequested();

                if (_writeBufferCount == 0)
                {
                    return;
                }

                var flushLength = _writeBufferCount;
                if (_blockSize > 1)
                {
                    if (forceFinal)
                    {
                        var padding = _writeBufferCount % _blockSize;
                        if (padding != 0)
                        {
                            var paddedLength = _writeBufferCount + (_blockSize - padding);
                            Array.Clear(_writeBuffer, _writeBufferCount, paddedLength - _writeBufferCount);
                            flushLength = paddedLength;
                        }
                    }
                    else
                    {
                        flushLength = (_writeBufferCount / _blockSize) * _blockSize;
                        if (flushLength == 0)
                        {
                            return;
                        }
                    }
                }

                var segment = new byte[flushLength];
                Buffer.BlockCopy(_writeBuffer, 0, segment, 0, flushLength);
                WriteBufferToTape(segment, flushLength);

                var remain = Math.Max(0, _writeBufferCount - flushLength);
                if (remain > 0)
                {
                    Buffer.BlockCopy(_writeBuffer, flushLength, _writeBuffer, 0, remain);
                }

                _writeBufferCount = remain;
            }

            /// <summary>
            /// バッファをテープへ WriteFile し、累計書き込みバイト数を更新して必要に応じ進捗を通知する。
            /// </summary>
            /// <param name="buffer">書き込むデータ。</param>
            /// <param name="count">書き込むバイト数。</param>
            /// <exception cref="IOException">書き込みに失敗した場合、または書き込みサイズが一致しない場合。</exception>
            private void WriteBufferToTape(byte[] buffer, int count)
            {
                _cancellationToken.ThrowIfCancellationRequested();
                EnsureTapeStatusSuccess((uint)_handle.Write(buffer, count, out var writtenSize), "テープへの書き込みに失敗しました。");
                if (writtenSize != count)
                {
                    throw new IOException("テープへの書き込みサイズが一致しませんでした。");
                }

                _writeCallCount++;
                _minimumWriteSize = Math.Min(_minimumWriteSize, count);
                _maximumWriteSize = Math.Max(_maximumWriteSize, count);
                TotalBytesWritten += writtenSize;
                _progressCallback?.Invoke(TotalBytesWritten);
            }

            /// <summary>破棄時に残りのバッファをゼロ埋めしてテープへ書き出す。</summary>
            /// <param name="disposing">マネージリソースを破棄する場合は true。</param>
            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    FlushWriteBuffer(forceFinal: true);
                }

                base.Dispose(disposing);
            }
        }

        /// <summary>ドライブ番号からテープデバイスパス(\\.\TAPEn)を生成する。</summary>
        /// <param name="driveIndex">テープドライブ番号。</param>
        /// <returns>デバイスパス。</returns>
        private static string BuildTapePath(uint driveIndex) => $@"\\.\TAPE{driveIndex}";

        /// <summary>指定されたドライブ番号のテープデバイスを開く。</summary>
        /// <param name="driveIndex">テープドライブ番号。</param>
        /// <param name="writeAccess">書き込み権限が必要な場合は true。</param>
        /// <returns>開いたテープハンドル。</returns>
        /// <exception cref="IOException">デバイスを開けなかった場合。</exception>
        private static SafeFileHandle OpenTapeHandle(uint driveIndex, bool writeAccess)
        {
            var desiredAccess = GenericRead | (writeAccess ? GenericWrite : 0U);
            var handle = CreateFile(
                BuildTapePath(driveIndex),
                desiredAccess,
                FileShareRead | FileShareWrite,
                nint.Zero,
                OpenExisting,
                0,
                nint.Zero);

            if (handle.IsInvalid)
            {
                throw CreateDetailedWin32Exception(Marshal.GetLastWin32Error(), "テープドライブを開けませんでした。");
            }

            return handle;
        }

        /// <summary>BOOL を返す Win32 API の結果を検査し、失敗時は詳細付き例外をスローする。</summary>
        /// <param name="result">API の戻り値。</param>
        /// <param name="operationName">例外メッセージ先頭に付与する操作説明。</param>
        /// <exception cref="IOException">result が false の場合。</exception>
        private static void EnsureWin32Success(bool result, string operationName)
        {
            if (!result)
            {
                throw CreateDetailedWin32Exception(Marshal.GetLastWin32Error(), operationName);
            }
        }

        /// <summary>エラーコードを返すテープ API の結果を検査し、0 以外なら詳細付き例外をスローする。</summary>
        /// <param name="status">API の戻り値(Win32 エラーコード)。</param>
        /// <param name="operationName">例外メッセージ先頭に付与する操作説明。</param>
        /// <exception cref="IOException">status が 0 以外の場合。</exception>
        internal static void EnsureTapeStatusSuccess(uint status, string operationName)
        {
            if (status != 0)
            {
                throw CreateDetailedWin32Exception((int)status, operationName);
            }
        }

        /// <summary>Win32 エラーコードとそのメッセージを含む <see cref="IOException"/> を生成する。</summary>
        /// <param name="errorCode">Win32 エラーコード。</param>
        /// <param name="operationName">メッセージ先頭に付与する操作説明。</param>
        /// <returns>生成した例外。</returns>
        internal static IOException CreateDetailedWin32Exception(int errorCode, string operationName)
        {
            var message = new Win32Exception(errorCode).Message;
            return new IOException($"{operationName} Win32Error={errorCode} (0x{errorCode:X8}) {message}");
        }

        /// <summary>
        /// テープを先頭へ巻き戻す。
        /// ドライブが TAPE_REWIND に未対応の場合は、現在パーティションの論理位置 0 への移動で代替する。
        /// </summary>
        /// <param name="handle">テープハンドル。</param>
        internal static void RewindTape(ITapeDevice handle) => RewindTape(handle, CancellationToken.None);

        /// <summary>キャンセル可能な巻き戻しを実行する。</summary>
        private static void RewindTape(ITapeDevice handle, CancellationToken cancellationToken)
        {
            var status = handle.SetPosition(TapeRewind, 0, 0, 0, cancellationToken);
            if (status == ErrorInvalidFunction)
            {
                status = handle.SetPosition(TapeLogicalBlock, 0, 0, 0, cancellationToken);
            }

            EnsureTapeStatusSuccess(status, "テープ巻き戻しに失敗しました。");
        }

        /// <summary>現在位置から指定数の FileMark 分だけテープを前方へ移動する。</summary>
        /// <param name="handle">テープハンドル。</param>
        /// <param name="fileMarkCount">移動する FileMark 数。</param>
        private static void MoveByFileMarks(ITapeDevice handle, uint fileMarkCount, CancellationToken cancellationToken = default)
        {
            var status = handle.SetPosition(TapeSpaceFilemarks, 0, fileMarkCount, 0, cancellationToken);
            EnsureTapeStatusSuccess(status, "テープ位置移動に失敗しました。");
        }

        /// <summary>現在位置に FileMark を1つ書き込む。</summary>
        /// <param name="handle">テープハンドル。</param>
        internal static void WriteSingleFileMark(ITapeDevice handle)
        {
            var status = handle.WriteMark(TapeFilemarks, 1);
            EnsureTapeStatusSuccess(status, "FileMark書き込みに失敗しました。");
        }

        /// <summary>テープを巻き戻した後、全体を消去する。</summary>
        /// <param name="handle">テープハンドル。</param>
        /// <param name="eraseType"><see cref="TapeEraseShort"/> または <see cref="TapeEraseLong"/>。</param>
        /// <param name="cancellationToken">操作を中断するためのトークン。</param>
        /// <param name="reportCancellationError">中断要求自体のエラーを通知する。</param>
        private static void EraseWholeTape(ITapeDevice handle, uint eraseType, CancellationToken cancellationToken, Action<int> reportCancellationError)
        {
            EnsurePhysicalTape(handle, "テープ消去");
            RewindTape(handle, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            var status = handle.Erase(eraseType, cancellationToken, reportCancellationError);
            EnsureTapeStatusSuccess(status, "テープ消去に失敗しました。");
        }

        /// <summary>ドライブ、媒体、現在位置からパーティション状態を取得する。</summary>
        private static TapePartitionLogic.Snapshot GetPartitionSnapshot(ITapeDevice handle)
        {
            var drive = GetDriveParameters(handle);
            var media = GetMediaParameters(handle);
            var position = GetCurrentTapePosition(handle);
            return TapePartitionLogic.CreateSnapshot(media.PartitionCount, drive.MaximumPartitionCount, media.Capacity,
                media.Remaining, drive.FeaturesLow, media.WriteProtected, position?.PositionType, position?.Partition ?? 0);
        }

        /// <summary>取得したパーティション状態を表示用に整形する。</summary>
        private static string FormatPartitionStatus(TapePartitionLogic.Snapshot snapshot) => TapePartitionLogic.FormatStatus(snapshot);

        /// <summary>媒体保護とドライブの機能からパーティション変更の可否を検証する。</summary>
        private static void ValidatePartitionReconfiguration(TapeGetDriveParameters drive, TapeGetMediaParameters media, bool create)
            => TapePartitionLogic.ValidateReconfiguration(drive.FeaturesLow, drive.MaximumPartitionCount, media.WriteProtected, create);

        /// <summary>再構成後の媒体情報を再取得し、要求したパーティション数を確認する。</summary>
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
            TapePartitionLogic.VerifyPartitionCount(media.PartitionCount, expected);
        }

        /// <summary>テープを巻き戻した後、指定サイズと残り領域の2パーティションを作成する。</summary>
        private static void CreateFixedPartitions(ITapeDevice handle, uint firstPartitionSizeMb)
        {
            EnsurePhysicalTape(handle, "パーティション操作");
            ValidatePartitionReconfiguration(GetDriveParameters(handle), GetMediaParameters(handle), create: true);
            RewindTape(handle);
            var status = handle.CreatePartition(TapeInitiatorPartitions, 2, firstPartitionSizeMb);
            EnsureTapeStatusSuccess(status, "パーティーション作成に失敗しました。");
            VerifyPartitionCount(handle, 2);
        }

        /// <summary>テープを巻き戻した後、パーティーション数 1 で再構成してパーティーションを解除する。</summary>
        /// <param name="handle">テープハンドル。</param>
        private static void RemovePartitions(ITapeDevice handle)
        {
            EnsurePhysicalTape(handle, "パーティション操作");
            ValidatePartitionReconfiguration(GetDriveParameters(handle), GetMediaParameters(handle), create: false);
            RewindTape(handle);
            var status = handle.CreatePartition(TapeSelectPartitions, 1, 0);
            EnsureTapeStatusSuccess(status, "パーティーション解除に失敗しました。");
            VerifyPartitionCount(handle, 1);
        }

        /// <summary>
        /// アーカイブ先頭に書き込むマジックヘッダ(16バイト)を生成する。
        /// 先頭に <see cref="ArchiveMagicPrefix"/> を格納し、
        /// 14バイト目に形式(1=tar.gz, 2=tar)、15バイト目に有効フラグ(1=有効, 0=無効)を設定する。
        /// </summary>
        /// <param name="format">アーカイブ形式。</param>
        /// <param name="isValid">正常に書き込まれたアーカイブなら true、中断により無効化する場合は false。</param>
        /// <returns>マジックヘッダのバイト列。</returns>
        private static byte[] BuildArchiveMagicHeader(ArchiveFormat format, bool isValid)
        {
            var header = new byte[ArchiveMagicHeaderLength];
            Buffer.BlockCopy(ArchiveMagicPrefix, 0, header, 0, ArchiveMagicPrefix.Length);
            header[14] = format == ArchiveFormat.TarGz ? (byte)1 : (byte)2;
            header[15] = isValid ? (byte)1 : (byte)0;
            return header;
        }

        /// <summary>
        /// ストリーム先頭からマジックヘッダを読み取り、形式と有効フラグを取得する。
        /// ヘッダでなかった場合はストリーム位置を先頭へ戻す。
        /// </summary>
        /// <param name="stream">読み取り対象のストリーム(シーク可能であること)。</param>
        /// <param name="format">ヘッダに記録された形式。ヘッダでない場合は <see cref="ArchiveFormat.TarGz"/>。</param>
        /// <param name="isValid">ヘッダの有効フラグ。ヘッダでない場合は false。</param>
        /// <returns>マジックヘッダを検出した場合は true。</returns>
        private static bool TryReadArchiveMagicHeader(Stream stream, out ArchiveFormat format, out bool isValid)
        {
            format = ArchiveFormat.TarGz;
            isValid = false;

            var start = stream.Position;
            var header = new byte[ArchiveMagicHeaderLength];
            var read = stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
            if (read < header.Length || !header.AsSpan(0, 14).SequenceEqual(ArchiveMagicPrefix.AsSpan(0, 14)))
            {
                stream.Position = start;
                return false;
            }

            if (header[14] is not (1 or 2) || header[15] is not (0 or 1))
            {
                throw new InvalidDataException("アーカイブヘッダーの形式または有効フラグが不正です。");
            }

            format = header[14] == 2 ? ArchiveFormat.Tar : ArchiveFormat.TarGz;
            isValid = header[15] == 1;
            return true;
        }

        /// <summary>
        /// 指定 Index のファイル先頭へ移動する。
        /// Index 指定時は巻き戻してから Index 個の FileMark 分前進する。
        /// 未指定(null)時は FileMark 1つ分後退し、失敗した場合は巻き戻す。
        /// </summary>
        /// <param name="handle">テープハンドル。</param>
        /// <param name="fileIndex">移動先のファイル Index。null の場合は直前の FileMark へ戻る。</param>
        private static void MoveToFileIndexStart(ITapeDevice handle, uint? fileIndex, CancellationToken cancellationToken = default)
        {
            if (fileIndex.HasValue)
            {
                var status = handle.SetPosition(TapeRewind, 0, 0, 0, cancellationToken);
                if (status == ErrorInvalidFunction)
                    status = handle.SetPosition(TapeLogicalBlock, 0, 0, 0, cancellationToken);
                EnsureTapeStatusSuccess(status, "テープ巻き戻しに失敗しました。");
                if (fileIndex.Value > 0)
                {
                    MoveByFileMarks(handle, fileIndex.Value, cancellationToken);
                }

                return;
            }

            var moveStatus = handle.SetPosition(TapeSpaceFilemarks, 0, uint.MaxValue, uint.MaxValue);
            if (moveStatus != 0)
            {
                RewindTape(handle);
            }
        }

        /// <summary>
        /// アーカイブ書き込みが中断された場合の後始末を行う。
        /// 書き込み開始位置へ戻り、無効フラグ付きのマジックヘッダで先頭を上書きして、
        /// 復元時に不完全なアーカイブとして扱われるようにする。
        /// </summary>
        /// <param name="handle">テープハンドル。</param>
        /// <param name="fileIndex">書き込みを開始したファイル Index。</param>
        /// <param name="format">書き込もうとしていたアーカイブ形式。</param>
        /// <param name="bufferSize">テープ書き込みバッファサイズ。</param>
        private static void RecoverInterruptedArchiveWrite(ITapeDevice handle, uint? fileIndex, ArchiveFormat format, int bufferSize)
        {
            MoveToFileIndexStart(handle, fileIndex);

            var invalidHeader = BuildArchiveMagicHeader(format, isValid: false);
            var media = GetMediaParameters(handle);
            var blockSize = media.BlockSize > 1 ? (int)media.BlockSize : 1;

            using var tapeStream = new TapeWriteStream(handle, blockSize, bufferSize, null, CancellationToken.None);
            tapeStream.Write(invalidHeader, 0, invalidHeader.Length);
            tapeStream.Flush();
        }

        /// <summary>SetTapePosition を即時復帰なし(bImmediate=false)で呼び出し、ステータスをそのまま返す。</summary>
        /// <returns>成功時 0、失敗時は Win32 エラーコード。</returns>
        private static uint SetTapePositionStatus(ITapeDevice handle, uint method, uint partition, uint offsetLow, uint offsetHigh, CancellationToken cancellationToken = default)
            => handle.SetPosition(method, partition, offsetLow, offsetHigh, cancellationToken);

        /// <summary>
        /// 現在位置が先頭から何番目のファイル(FileMark 区切り)かを求める。
        /// 現在位置を退避した後、テープ先頭に達するまで FileMark を1つずつ後退して数え、最後に元の位置へ戻す。
        /// </summary>
        /// <param name="handle">テープハンドル。</param>
        /// <returns>現在のファイル Index。ドライブが位置取得に未対応の場合は null。</returns>
        /// <exception cref="IOException">位置の取得・移動・復元に失敗した場合。</exception>
        private static uint? GetCurrentFileMarkIndex(ITapeDevice handle, CancellationToken cancellationToken = default)
        {
            uint savedPartition = 0;
            uint savedOffsetLow = 0;
            uint savedOffsetHigh = 0;
            uint selectedPositionType = 0;
            var positionTypes = new[] { TapeLogicalPosition, TapeAbsolutePosition };

            var positionTypeResolved = false;
            foreach (var positionType in positionTypes)
            {
                var getPosStatus = handle.GetPosition(positionType, out savedPartition, out savedOffsetLow, out savedOffsetHigh);
                if (getPosStatus == 0)
                {
                    selectedPositionType = positionType;
                    positionTypeResolved = true;
                    break;
                }

                if (getPosStatus != ErrorInvalidFunction)
                {
                    throw CreateDetailedWin32Exception((int)getPosStatus, "現在位置取得に失敗しました。");
                }
            }

            if (!positionTypeResolved)
            {
                return null;
            }

            try
            {
                uint index = 0;
                while (true)
                {
                    var status = SetTapePositionStatus(handle, TapeSpaceFilemarks, 0, uint.MaxValue, uint.MaxValue, cancellationToken);
                    if (status == 0)
                    {
                        index++;
                        continue;
                    }

                    if (status == ErrorBeginningOfMedia)
                    {
                        return index;
                    }

                    throw CreateDetailedWin32Exception((int)status, "現在インデックス取得に失敗しました。");
                }
            }
            finally
            {
                if (!cancellationToken.IsCancellationRequested)
                {
                    var restoreMethod = selectedPositionType == TapeLogicalPosition ? TapeLogicalBlock : TapeAbsoluteBlock;
                    var restoreStatus = SetTapePositionStatus(handle, restoreMethod, savedPartition, savedOffsetLow, savedOffsetHigh, cancellationToken);
                    EnsureTapeStatusSuccess(restoreStatus, "現在位置復元に失敗しました。");
                }
            }
        }

        /// <summary>FileMarkを1つ往復して現在位置がFileMark直後かを判定し、該当時は番号を取得する。</summary>
        private static uint? GetCurrentFileMarkNumber(ITapeDevice handle, CancellationToken cancellationToken = default)
        {
            uint savedPartition = 0;
            uint savedOffsetLow = 0;
            uint savedOffsetHigh = 0;
            uint selectedPositionType = 0;
            var positionTypes = new[] { TapeLogicalPosition, TapeAbsolutePosition };
            var positionTypeResolved = false;

            foreach (var positionType in positionTypes)
            {
                var getPosStatus = handle.GetPosition(positionType, out savedPartition, out savedOffsetLow, out savedOffsetHigh);
                if (getPosStatus == 0)
                {
                    selectedPositionType = positionType;
                    positionTypeResolved = true;
                    break;
                }

                if (getPosStatus != ErrorInvalidFunction)
                {
                    throw CreateDetailedWin32Exception((int)getPosStatus, "FileMark位置判定用の現在位置取得に失敗しました。");
                }
            }

            if (!positionTypeResolved)
            {
                return null;
            }

            var isImmediatelyAfterFileMark = false;
            try
            {
                var backwardStatus = SetTapePositionStatus(handle, TapeSpaceFilemarks, 0, uint.MaxValue, uint.MaxValue, cancellationToken);
                if (backwardStatus == 0)
                {
                    var forwardStatus = SetTapePositionStatus(handle, TapeSpaceFilemarks, 0, 1, 0, cancellationToken);
                    if (forwardStatus != 0)
                    {
                        throw CreateDetailedWin32Exception((int)forwardStatus, "FileMark位置判定用の前方移動に失敗しました。");
                    }

                    var positionStatus = handle.GetPosition(selectedPositionType, out var currentPartition, out var currentOffsetLow, out var currentOffsetHigh);
                    if (positionStatus != 0)
                    {
                        throw CreateDetailedWin32Exception((int)positionStatus, "FileMark位置判定用の位置取得に失敗しました。");
                    }

                    isImmediatelyAfterFileMark = currentPartition == savedPartition &&
                        currentOffsetLow == savedOffsetLow &&
                        currentOffsetHigh == savedOffsetHigh;
                }
                else if (backwardStatus != ErrorBeginningOfMedia)
                {
                    throw CreateDetailedWin32Exception((int)backwardStatus, "FileMark位置判定用の後方移動に失敗しました。");
                }
            }
            finally
            {
                if (!cancellationToken.IsCancellationRequested)
                {
                    var restoreMethod = selectedPositionType == TapeLogicalPosition ? TapeLogicalBlock : TapeAbsoluteBlock;
                    var restoreStatus = SetTapePositionStatus(handle, restoreMethod, savedPartition, savedOffsetLow, savedOffsetHigh, cancellationToken);
                    EnsureTapeStatusSuccess(restoreStatus, "FileMark位置判定後の現在位置復元に失敗しました。");
                }
            }

            return isImmediatelyAfterFileMark ? GetCurrentFileMarkIndex(handle, cancellationToken) : null;
        }

        /// <summary>
        /// SCSI MODE SELECT(6) で Medium Partition ページ(0x11)を送信し、パーティーション情報を削除する。
        /// Win32 テープ API でパーティーション解除できないドライブ向けの手段。
        /// </summary>
        /// <param name="handle">テープハンドル。</param>
        /// <exception cref="IOException">DeviceIoControl の失敗、または SCSI ステータスが異常の場合。</exception>
        private static void ClearPartitionInfoByScsi(ITapeDevice handle)
        {
            var packet = new ScsiPassThroughWithBuffers
            {
                Spt = new ScsiPassThrough
                {
                    Length = (ushort)Marshal.SizeOf<ScsiPassThrough>(),
                    CdbLength = 6,
                    SenseInfoLength = SenseBufferLength,
                    DataIn = SptDataOut,
                    DataTransferLength = ModeSelectParameterLength,
                    TimeOutValue = 120,
                    DataBufferOffset = Marshal.OffsetOf<ScsiPassThroughWithBuffers>(nameof(ScsiPassThroughWithBuffers.Data)),
                    SenseInfoOffset = (uint)Marshal.OffsetOf<ScsiPassThroughWithBuffers>(nameof(ScsiPassThroughWithBuffers.Sense)),
                    Cdb = new byte[16]
                },
                Sense = new byte[SenseBufferLength],
                Data = new byte[ModeSelectParameterLength]
            };

            packet.Spt.Cdb[0] = ScsiOpModeSelect6;
            packet.Spt.Cdb[1] = 0x10;
            packet.Spt.Cdb[4] = ModeSelectParameterLength;

            packet.Data[0] = 0;
            packet.Data[1] = 0;
            packet.Data[2] = 0;
            packet.Data[3] = 0;
            packet.Data[4] = ScsiPageMediumPartition;
            packet.Data[5] = 0x06;
            packet.Data[6] = 0;
            packet.Data[7] = 0;
            packet.Data[8] = 0;
            packet.Data[9] = 0;
            packet.Data[10] = 0;
            packet.Data[11] = 0;

            handle.SendScsiCommand(ref packet);

            if (packet.Spt.ScsiStatus != 0)
            {
                throw new IOException($"SCSIコマンドが失敗しました。ScsiStatus=0x{packet.Spt.ScsiStatus:X2}, Sense={Convert.ToHexString(packet.Sense)}");
            }
        }

        /// <summary>GetTapeStatus の戻り値をログ表示用の文字列に変換する。</summary>
        /// <param name="statusCode">GetTapeStatus の戻り値。</param>
        /// <returns>状態を表す文字列。</returns>
        private static string FormatTapeStatus(uint statusCode)
        {
            if (statusCode == 0)
            {
                return "テープ状態: 正常 (NO_ERROR)";
            }

            var message = new Win32Exception((int)statusCode).Message;
            return $"テープ状態: 異常 コード={statusCode} (0x{statusCode:X8}) {message}";
        }

        /// <summary>ドライブ情報を取得する。</summary>
        /// <param name="handle">テープハンドル。</param>
        /// <returns>ドライブ情報。</returns>
        private static TapeGetDriveParameters GetDriveParameters(ITapeDevice handle)
        {
            var parameters = new TapeGetDriveParameters();
            var status = handle.GetParameters(ref parameters);
            EnsureTapeStatusSuccess(status, "ドライブ情報の取得に失敗しました。");
            return parameters;
        }

        /// <summary>装填されている媒体の情報を取得する。</summary>
        /// <param name="handle">テープハンドル。</param>
        /// <returns>媒体情報。</returns>
        internal static TapeGetMediaParameters GetMediaParameters(ITapeDevice handle)
        {
            var parameters = new TapeGetMediaParameters();
            var status = handle.GetParameters(ref parameters);
            EnsureTapeStatusSuccess(status, "媒体情報の取得に失敗しました。");
            return parameters;
        }

        /// <summary>ドライブ情報をログ表示用の文字列に変換する。</summary>
        /// <param name="parameters">ドライブ情報。</param>
        /// <returns>ドライブ情報を表す文字列。</returns>
        private static string FormatDriveParameters(TapeGetDriveParameters parameters)
        {
            return
                "ドライブ情報: " +
                $"ECC={(parameters.ECC ? "ON" : "OFF")}, " +
                $"圧縮={(parameters.Compression ? "ON" : "OFF")}, " +
                $"DataPadding={(parameters.DataPadding ? "ON" : "OFF")}, " +
                $"Setmarks通知={(parameters.ReportSetmarks ? "ON" : "OFF")}, " +
                $"BlockSize(既定/最小/最大)={parameters.DefaultBlockSize}/{parameters.MinimumBlockSize}/{parameters.MaximumBlockSize}, " +
                $"最大パーティーション数={parameters.MaximumPartitionCount}, " +
                $"FeaturesLow=0x{parameters.FeaturesLow:X8}, FeaturesHigh=0x{parameters.FeaturesHigh:X8}, " +
                $"EOT警告ゾーン={parameters.EOTWarningZoneSize}";
        }

        /// <summary>テープ書き込みの WriteFile 呼び出しサイズ統計をログ用文字列に変換する。</summary>
        /// <param name="statistics">書き込み処理中に集計した統計。</param>
        /// <returns>回数、最小・最大・合計サイズを含む文字列。</returns>
        private static string FormatWriteStatistics(TapeWriteStatistics statistics)
        {
            var sizeRange = statistics.WriteCallCount == 0
                ? "最小/最大=該当なし"
                : $"最小={statistics.MinimumWriteSize:N0} バイト, 最大={statistics.MaximumWriteSize:N0} バイト";

            return $" WriteFile統計: 回数={statistics.WriteCallCount:N0} 回, {sizeRange}, 合計={statistics.TotalBytesWritten:N0} バイト。";
        }

        /// <summary>現在のドライブ設定を維持したまま、ハードウェア圧縮の有効/無効のみを変更する。</summary>
        /// <param name="handle">テープハンドル。</param>
        /// <param name="enable">圧縮を有効にする場合は true。</param>
        private static void SetDriveCompression(ITapeDevice handle, bool enable)
        {
            var current = GetDriveParameters(handle);
            var setParameters = new TapeSetDriveParameters
            {
                ECC = current.ECC,
                Compression = enable,
                DataPadding = current.DataPadding,
                ReportSetmarks = current.ReportSetmarks,
                EOTWarningZoneSize = current.EOTWarningZoneSize
            };

            var status = handle.SetParameters(ref setParameters);
            EnsureTapeStatusSuccess(status, "ドライブ圧縮設定の更新に失敗しました。");
        }

        /// <summary>ドライブ情報の圧縮状態をログ表示用の文字列に変換する。</summary>
        /// <param name="parameters">ドライブ情報。</param>
        /// <returns>圧縮状態を表す文字列。</returns>
        private static string FormatCompressionState(TapeGetDriveParameters parameters)
            => $"ドライブ圧縮状態: {(parameters.Compression ? "有効(ON)" : "無効(OFF)")}";

        /// <summary>圧縮状態に合わせてボタンの現在状態表示を更新する。</summary>
        /// <param name="isEnabled">圧縮が有効なら true。</param>
        private void UpdateDriveCompressionButton(bool isEnabled)
        {
            buttonEnableDriveCompression.Text = $"ドライブ圧縮: {(isEnabled ? "有効(ON)" : "無効(OFF)")}";
        }

        /// <summary>
        /// フォルダを tar または tar.gz に変換しながら、一時ファイルを使わず直接テープへストリーミング書き込みする。
        /// 先頭に有効フラグ付きマジックヘッダを書き込み、完了後に FileMark を1つ書き込む。
        /// 途中で失敗・キャンセルされた場合は <see cref="RecoverInterruptedArchiveWrite"/> で先頭のマジックヘッダを無効化する。
        /// </summary>
        /// <param name="tapeHandle">テープハンドル。</param>
        /// <param name="sourceDirectoryPath">保存元フォルダ。</param>
        /// <param name="format">アーカイブ形式。</param>
        /// <param name="currentFileIndex">書き込み開始位置のファイル Index。中断時の復旧に使用する。</param>
        /// <param name="bufferSize">テープ書き込みバッファサイズ。</param>
        /// <param name="progressCallback">進捗通知コールバック。</param>
        /// <param name="cancellationToken">キャンセルトークン。</param>
        /// <returns>テープへの WriteFile 呼び出し統計。</returns>
        /// <exception cref="OperationCanceledException">キャンセルされた場合(復旧処理後に再スロー)。</exception>
        /// <exception cref="IOException">書き込みが中断された場合、または復旧に失敗した場合。</exception>
        private static TapeWriteStatistics WriteDirectoryArchiveToTapeStreaming(
            ITapeDevice tapeHandle,
            string sourceDirectoryPath,
            ArchiveFormat format,
            uint? currentFileIndex,
            int bufferSize,
            Action<long>? progressCallback,
            CancellationToken cancellationToken,
            Action<string, Exception, bool> reportDiskFailure,
            bool includeAcl = false)
        {
            var useGzip = format == ArchiveFormat.TarGz;
            var media = GetMediaParameters(tapeHandle);
            ValidateTapeBufferSize(bufferSize, media.BlockSize);
            var blockSize = media.BlockSize > 1 ? (int)media.BlockSize : 1;
            var sourceHeader = BuildSourceMetadataHeader(sourceDirectoryPath, blockSize, bufferSize);
            try
            {
                using var tapeStream = new TapeWriteStream(tapeHandle, blockSize, bufferSize, progressCallback, cancellationToken);
                tapeStream.Write(sourceHeader, 0, sourceHeader.Length);
                tapeStream.Flush();
                var header = BuildArchiveMagicHeader(format, isValid: true);
                tapeStream.Write(header, 0, header.Length);
                if (useGzip)
                {
                    using var gzipStream = new GZipStream(tapeStream, CompressionLevel.Optimal, leaveOpen: true);
                    CreateArchiveWithAccessSkipping(sourceDirectoryPath, gzipStream, reportDiskFailure, cancellationToken, includeAcl);
                }
                else
                {
                    CreateArchiveWithAccessSkipping(sourceDirectoryPath, tapeStream, reportDiskFailure, cancellationToken, includeAcl);
                }

                tapeStream.Flush();
                cancellationToken.ThrowIfCancellationRequested();
                progressCallback?.Invoke(tapeStream.TotalBytesWritten);
                WriteSingleFileMark(tapeHandle);
                return tapeStream.GetWriteStatistics();
            }
            catch (Exception ex)
            {
                try
                {
                    RecoverInterruptedArchiveWrite(tapeHandle, currentFileIndex, format, bufferSize);
                }
                catch (Exception recoveryEx)
                {
                    throw new IOException("ストリーミング書き込み中断を検知し復旧を試みましたが、復旧に失敗しました。", new AggregateException(ex, recoveryEx));
                }

                if (ex is OperationCanceledException)
                {
                    throw;
                }

                throw new IOException($"ストリーミング書き込み中断を検知したため、FileMark先頭へ戻してマジックナンバーを無効化しました。原因: {ex.Message}", ex);
            }
        }

        /// <summary>現在のテープパーティション番号とブロック位置を取得する。</summary>
        /// <param name="handle">テープデバイスハンドル。</param>
        /// <returns>取得したパーティションとブロック位置。ドライブが位置取得に未対応なら null。</returns>
        private static (uint Partition, ulong Block, string PositionType)? GetCurrentTapePosition(ITapeDevice handle)
        {
            // GetTapePosition が受け付けるのは ABSOLUTE_POSITION / LOGICAL_POSITION / PSEUDO_LOGICAL_POSITION。
            // TapeAbsoluteBlock は SetTapePosition 用の値なので、ここでは使用しない。
            foreach (var (positionType, positionTypeName) in new[]
            {
                (TapeLogicalPosition, "Logical"),
                (TapeAbsolutePosition, "Absolute")
            })
            {
                var status = handle.GetPosition(positionType, out var partition, out var offsetLow, out var offsetHigh);
                if (status == 0)
                {
                    var block = ((ulong)offsetHigh << 32) | offsetLow;
                    return (partition, block, positionTypeName);
                }

                if (status != ErrorInvalidFunction)
                {
                    throw CreateDetailedWin32Exception((int)status, "現在テープ位置の取得に失敗しました。");
                }
            }

            return null;
        }

        /// <summary>現在位置の取得結果をフォーム表示用の文字列に変換する。</summary>
        /// <param name="handle">テープデバイスハンドル。</param>
        /// <returns>現在位置の表示文字列。</returns>
        private static string FormatCurrentTapePosition(ITapeDevice handle, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var position = GetCurrentTapePosition(handle);
            if (!position.HasValue)
            {
                return "現在テープ位置: 取得不可 (ドライブが位置取得に未対応)";
            }

            var fileMarkNumber = GetCurrentFileMarkNumber(handle, cancellationToken);
            var fileMarkText = fileMarkNumber.HasValue ? $", FileMark={fileMarkNumber.Value:N0}" : string.Empty;
            return $"現在テープ位置: Partition={position.Value.Partition}, Block={position.Value.Block:N0} ({position.Value.PositionType}){fileMarkText}";
        }

        /// <summary>現在のテープブロックサイズを表示用の文字列に変換する。</summary>
        /// <param name="handle">テープデバイスハンドル。</param>
        /// <returns>固定長ブロックのサイズ、または可変長であることを示す文字列。</returns>
        private static string FormatCurrentTapeBlockSize(ITapeDevice handle)
        {
            var media = GetMediaParameters(handle);
            return media.BlockSize == 0
                ? "現在ブロックサイズ: 可変長 (媒体情報のBlockSize=0)"
                : $"現在ブロックサイズ: 固定長 {media.BlockSize:N0} バイト";
        }

        /// <summary>UIスレッド上で現在テープ位置を表示する。</summary>
        /// <param name="positionText">位置表示文字列。</param>
        private void UpdateTapePositionDisplay(string positionText)
        {
            labelTapePosition.Text = positionText;
        }

        /// <summary>セット中の媒体情報を指定した理由とともに未確認表示にする。</summary>
        private void SetLoadedTapeInfoUnknown(string reason)
            => labelLoadedTapeInfo.Text = $"セット中のテープ情報: {reason}";

        /// <summary>読み取った巻番号、アーカイブ ID、保存元を画面に表示する。</summary>
        private void ShowLoadedTapeInfo(TapeVolumeInfo info, string status)
        {
            labelLoadedTapeInfo.Text = $"セット中のテープ情報 ({status}): 巻 {info.Volume} / アーカイブID: {info.ArchiveId}\n保存元: {info.SourcePath ?? "情報なし (旧形式)"}";
        }

        /// <summary>バックグラウンド処理から UI スレッドに巻情報を通知する。</summary>
        private void ReportLoadedTapeInfo(TapeVolumeInfo info, string status)
        {
            if (IsHandleCreated && !IsDisposed)
                Invoke(new Action(() => ShowLoadedTapeInfo(info, status)));
        }

        /// <summary>指定 Index の保存元情報を読み、キャンセルされなければ確認前のテープ位置に戻す。</summary>
        private static string ReadSourceInfoAtIndex(ITapeDevice handle, uint fileIndex, int bufferSize, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var position = GetCurrentTapePosition(handle)
                ?? throw new IOException("現在位置を保存できないため、保存元情報を読み取れません。");
            var positionMethod = position.PositionType == "Logical" ? TapeLogicalBlock : TapeAbsoluteBlock;
            try
            {
                MoveToFileIndexStart(handle, fileIndex, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                var media = GetMediaParameters(handle);
                ValidateTapeBufferSize(bufferSize, media.BlockSize);
                var buffer = new byte[bufferSize];
                var error = handle.Read(buffer, buffer.Length, out var length);
                if (error != 0 && error != ErrorFilemarkDetected && error != ErrorNoDataDetected && error != ErrorEndOfMedia)
                {
                    throw CreateDetailedWin32Exception(error, "保存元情報の読み込みに失敗しました。バッファサイズも確認してください。");
                }

                cancellationToken.ThrowIfCancellationRequested();
                if (length == 0)
                {
                    return "情報なし";
                }

                if (ArchiveMetadata.IsMultiVolumeHeader(buffer.AsSpan(0, length)))
                {
                    return ArchiveMetadata.ReadVolumeSourcePath(buffer.AsSpan(0, length)) ?? "情報なし (旧形式)";
                }

                using var stream = new MemoryStream(buffer, 0, length, writable: false);
                return ArchiveMetadata.TryReadSourceMetadataHeader(stream, out var sourcePath)
                    ? sourcePath!
                    : "情報なし (旧形式または単一ファイル)";
            }
            finally
            {
                if (!cancellationToken.IsCancellationRequested)
                {
                    var status = SetTapePositionStatus(handle, positionMethod, position.Partition, (uint)position.Block, (uint)(position.Block >> 32), cancellationToken);
                    EnsureTapeStatusSuccess(status, "保存元情報の確認後にテープ位置を復元できませんでした。テープ位置を確認してください。");
                }
            }
        }

        /// <summary>指定 Index の巻ヘッダーを読み取り、確認前のテープ位置に戻す。</summary>
        private static TapeVolumeInfo? ReadTapeVolumeInfoAtIndex(ITapeDevice handle, uint fileIndex, int bufferSize, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var position = GetCurrentTapePosition(handle)
                ?? throw new IOException("現在位置を保存できないため、テープ情報を確認できません。");
            var method = position.PositionType == "Logical" ? TapeLogicalBlock : TapeAbsoluteBlock;
            try
            {
                MoveToFileIndexStart(handle, fileIndex, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                var media = GetMediaParameters(handle);
                ValidateTapeBufferSize(bufferSize, media.BlockSize);
                var buffer = new byte[bufferSize];
                var error = handle.Read(buffer, buffer.Length, out var length);
                if (error != 0 && error != ErrorFilemarkDetected && error != ErrorNoDataDetected && error != ErrorEndOfMedia)
                    throw CreateDetailedWin32Exception(error, "テープ情報の読み込みに失敗しました。バッファサイズも確認してください。");
                cancellationToken.ThrowIfCancellationRequested();
                if (length == 0 || !ArchiveMetadata.IsMultiVolumeHeader(buffer.AsSpan(0, length)))
                    return null;
                return TapeVolumeInformation.Parse(buffer.AsSpan(0, length));
            }
            finally
            {
                if (!cancellationToken.IsCancellationRequested)
                {
                    var status = SetTapePositionStatus(handle, method, position.Partition, (uint)position.Block, (uint)(position.Block >> 32), cancellationToken);
                    EnsureTapeStatusSuccess(status, "テープ情報の確認後に位置を復元できませんでした。テープ位置を確認してください。");
                }
            }
        }

        /// <summary>指定 Index の巻情報を確認して結果を画面に反映する。</summary>
        private async void RefreshLoadedTapeInfo(object? sender, EventArgs e)
        {
            var index = (uint)numericFileIndex.Value;
            var bufferSize = (int)numericBufferSizeKiB.Value * 1024;
            SetLoadedTapeInfoUnknown($"Index {index} を確認中...");
            TapeVolumeInfo? info = null;
            var succeeded = false;
            CancellationToken operationToken = default;
            var completed = await ExecuteTapeOperationAsync("テープ情報の確認", false, (handle, cancellationToken) =>
            {
                operationToken = cancellationToken;
                info = ReadTapeVolumeInfoAtIndex(handle, index, bufferSize, cancellationToken);
                succeeded = true;
                return $"Index {index} のテープ情報を確認しました。";
            }, allowCancellation: true, cancelPositioningToStart: true);
            if (operationToken.IsCancellationRequested && labelTapePosition.Text == "現在テープ位置: 先頭へ巻き戻し済み (操作キャンセル)")
                SetLoadedTapeInfoUnknown("キャンセル。先頭へ巻き戻しました");
            else if (completed && succeeded)
            {
                if (info is null) SetLoadedTapeInfoUnknown($"Index {index}: 複数巻tarのヘッダーなし");
                else ShowLoadedTapeInfo(info, $"Index {index}、ヘッダー確認済み");
            }
            else SetLoadedTapeInfoUnknown("取得失敗。ログとテープ位置を確認してください");
        }

        /// <summary>キャンセル不可のテープ操作を実行する。</summary>
        /// <param name="operationName">ログ・エラー表示用の操作名。</param>
        /// <param name="writeAccess">書き込み権限でテープを開く場合は true。</param>
        /// <param name="operation">テープハンドルを受け取り、完了時のログメッセージ(不要なら null)を返す処理。</param>
        private async Task ExecuteTapeOperationAsync(
            string operationName,
            bool writeAccess,
            Func<ITapeDevice, string?> operation,
            uint? sourceInfoIndex = null)
        {
            await ExecuteTapeOperationAsync(
                operationName,
                writeAccess,
                (handle, _) => operation(handle),
                allowCancellation: false,
                sourceInfoIndex: sourceInfoIndex);
        }

        /// <summary>
        /// テープ操作をバックグラウンドで実行する共通処理。
        /// 実行中はボタンを無効化し、テープを開いて処理を行い、開始・完了・失敗・キャンセルをログへ出力する。
        /// 失敗時はエラーダイアログを表示する。
        /// </summary>
        /// <param name="operationName">ログ・エラー表示用の操作名。</param>
        /// <param name="writeAccess">書き込み権限でテープを開く場合は true。</param>
        /// <param name="operation">テープハンドルとキャンセルトークンを受け取り、完了時のログメッセージ(不要なら null)を返す処理。</param>
        /// <param name="allowCancellation">true の場合、キャンセルボタンを有効にして中断できるようにする。</param>
        /// <param name="mediaExchangeStatus">操作開始時のメディア交換対応状態。</param>
        /// <param name="sourceInfoIndex">保存元を確認するインデックス。確認しない場合は null。</param>
        /// <param name="cancelPositioningToStart">位置操作のキャンセル時、現在のパーティションの先頭へ巻き戻す。</param>
        /// <param name="cancellationWarning">キャンセル時に表示する追加の注意事項。</param>
        /// <param name="failureWarning">失敗時に表示する追加の注意事項。</param>
        private async Task<bool> ExecuteTapeOperationAsync(
            string operationName,
            bool writeAccess,
            Func<ITapeDevice, CancellationToken, string?> operation,
            bool allowCancellation,
            string mediaExchangeStatus = "対象外",
            uint? sourceInfoIndex = null,
            bool cancelPositioningToStart = false,
            string? cancellationWarning = null,
            string? failureWarning = null)
        {
            CancellationTokenSource? cancellation = null;
            var ioOutcome = "完了";
            _activeTapeOperationName = operationName;
            _rewindOnPositionCancellation = cancelPositioningToStart;
            try
            {
                labelMediaExchange.Text = $"メディア交換: {mediaExchangeStatus}";
                SetButtonsEnabled(false);
                SetLoadedTapeInfoUnknown("操作中。巻情報の確認待ち");

                if (allowCancellation)
                {
                    cancellation = new CancellationTokenSource();
                    _activeOperationCancellation = cancellation;
                    buttonCancelOperation.Enabled = true;
                }

                AppendLog($"[{DateTime.Now:HH:mm:ss}] {operationName} 開始");

                labelTapePosition.Text = cancelPositioningToStart ? "現在テープ位置: 位置出し中..." : "現在テープ位置: 更新中...";
                labelTapeBlockSize.Text = "現在ブロックサイズ: 取得中...";
                labelPartitionStatus.Text = "パーティション: 更新中...";
                var driveIndex = (uint)numericDriveIndex.Value;
                var bufferSize = (int)numericBufferSizeKiB.Value * 1024;
                var token = cancellation?.Token ?? CancellationToken.None;
                var useVirtualTape = _useVirtualTape;
                var virtualTape = _virtualTape;
                if (useVirtualTape)
                {
                    AppendLog("対象: 模擬テープ");
                }

                var operationResult = await Task.Run(() =>
                {
                    using var handle = OpenTapeDevice(useVirtualTape, virtualTape, driveIndex, writeAccess);
                    try
                    {
                        var resultMessage = operation(handle, token);
                        string? sourceInfo = null;
                        if (sourceInfoIndex.HasValue)
                        {
                            sourceInfo = $"Index {sourceInfoIndex.Value} の保存元: {ReadSourceInfoAtIndex(handle, sourceInfoIndex.Value, bufferSize, cancelPositioningToStart ? token : CancellationToken.None)}";
                        }

                        string positionText;
                        try
                        {
                            if (!cancelPositioningToStart)
                                Invoke(() => labelTapePosition.Text = "現在テープ位置: 位置出し中...");
                            positionText = FormatCurrentTapePosition(handle, cancelPositioningToStart ? token : CancellationToken.None);
                        }
                        catch (Exception positionException) when (positionException is not OperationCanceledException && !(cancelPositioningToStart && token.IsCancellationRequested))
                        {
                            // 位置取得の失敗で、正常に完了したテープ操作まで失敗扱いにしない。
                            positionText = $"現在テープ位置: 取得失敗 ({positionException.Message})";
                        }

                        string blockSizeText;
                        try
                        {
                            blockSizeText = FormatCurrentTapeBlockSize(handle);
                        }
                        catch (Exception blockSizeException)
                        {
                            // ブロックサイズ取得の失敗で、正常に完了したテープ操作まで失敗扱いにしない。
                            blockSizeText = $"現在ブロックサイズ: 取得失敗 ({blockSizeException.Message})";
                        }

                        string partitionText;
                        try
                        {
                            partitionText = FormatPartitionStatus(GetPartitionSnapshot(handle));
                        }
                        catch (Exception partitionException)
                        {
                            partitionText = $"パーティション: 取得失敗 ({partitionException.Message})";
                        }

                        if (cancelPositioningToStart)
                        {
                            Invoke(() => buttonCancelOperation.Enabled = false);
                            token.ThrowIfCancellationRequested();
                        }
                        return (ResultMessage: resultMessage, PositionText: positionText, BlockSizeText: blockSizeText, SourceInfo: sourceInfo, PartitionText: partitionText);
                    }
                    finally
                    {
                        if (cancelPositioningToStart && token.IsCancellationRequested)
                        {
                            Invoke(() => labelTapePosition.Text = "現在テープ位置: キャンセル後、先頭へ巻き戻し中...");
                            RewindTape(handle);
                        }
                    }
                }, cancelPositioningToStart ? CancellationToken.None : token);

                labelPartitionStatus.Text = operationResult.PartitionText;
                UpdateTapePositionDisplay(operationResult.SourceInfo is null
                    ? operationResult.PositionText
                    : $"{operationResult.PositionText} | {operationResult.SourceInfo}");
                labelTapeBlockSize.Text = operationResult.BlockSizeText;
                if (operationResult.SourceInfo is not null)
                {
                    AppendLog(operationResult.SourceInfo);
                }

                AppendLog($"[{DateTime.Now:HH:mm:ss}] {operationName} 完了");
                if (!string.IsNullOrWhiteSpace(operationResult.ResultMessage))
                {
                    AppendLog(operationResult.ResultMessage);
                }
            }
            catch (OperationCanceledException)
            {
                ioOutcome = "キャンセル";
                labelTapePosition.Text = cancelPositioningToStart ? "現在テープ位置: 先頭へ巻き戻し済み (操作キャンセル)" : "現在テープ位置: 未更新 (操作キャンセル)";
                labelTapeBlockSize.Text = "現在ブロックサイズ: 未更新 (操作キャンセル)";
                labelPartitionStatus.Text = "パーティション: 未更新 (操作キャンセル)";
                AppendLog($"[{DateTime.Now:HH:mm:ss}] {operationName} はキャンセルされました。");
                if (cancellationWarning is not null)
                {
                    AppendLog($"[{DateTime.Now:HH:mm:ss}] {cancellationWarning}");
                    MessageBox.Show(this, cancellationWarning, operationName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            catch (Exception ex)
            {
                ioOutcome = "失敗";
                labelTapePosition.Text = "現在テープ位置: 未更新 (操作失敗)";
                labelTapeBlockSize.Text = "現在ブロックサイズ: 未更新 (操作失敗)";
                labelPartitionStatus.Text = "パーティション: 未更新 (操作失敗・要再確認)";
                AppendLog($"[{DateTime.Now:HH:mm:ss}] {operationName} 失敗: {ex.Message}");
                if (failureWarning is not null)
                    AppendLog($"[{DateTime.Now:HH:mm:ss}] {failureWarning}");
                var message = failureWarning is null ? ex.Message : $"{ex.Message}\n\n{failureWarning}";
                MessageBox.Show(this, message, operationName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                if (ReferenceEquals(_activeOperationCancellation, cancellation))
                {
                    _activeOperationCancellation = null;
                }

                cancellation?.Dispose();
                ResetIoProgress(ioOutcome);
                labelMediaExchange.Text = "メディア交換: 待機中";
                if (labelLoadedTapeInfo.Text == "セット中のテープ情報: 操作中。巻情報の確認待ち" ||
                    labelLoadedTapeInfo.Text.StartsWith("セット中のテープ情報: 媒体交換中。", StringComparison.Ordinal))
                {
                    SetLoadedTapeInfoUnknown("未確認。指定Indexを確認してください");
                }
                SetButtonsEnabled(true);
                _activeTapeOperationName = null;
                _rewindOnPositionCancellation = false;
            }
            return ioOutcome == "完了";
        }

        /// <summary>操作ボタン群の有効/無効を一括で切り替える。キャンセルボタンは常に無効にする。</summary>
        /// <param name="enabled">有効にする場合は true。</param>
        private void SetButtonsEnabled(bool enabled)
        {
            buttonMoveToStart.Enabled = enabled;
            buttonMoveToEnd.Enabled = enabled;
            buttonCreateVirtualTapes.Enabled = enabled;
            buttonWriteFile.Enabled = enabled;
            buttonReadFile.Enabled = enabled;
            buttonTapeSpeedTest.Enabled = enabled;
            buttonWriteFolderTarGz.Enabled = enabled;
            buttonRestoreFolderTarGz.Enabled = enabled;
            buttonEraseTape.Enabled = enabled;
            buttonGetTapeStatus.Enabled = enabled;
            buttonEjectTape.Enabled = enabled;
            buttonRetensionTape.Enabled = enabled;
            buttonPartitionTools.Enabled = enabled;
            buttonGetDriveInfo.Enabled = enabled;
            buttonArchiveFormatToggle.Enabled = enabled;
            checkBoxArchiveAcl.Enabled = enabled;
            buttonEnableDriveCompression.Enabled = enabled;
            buttonCheckDriveCompression.Enabled = enabled;
            numericDriveIndex.Enabled = enabled;
            numericBufferSizeKiB.Enabled = enabled;
            buttonCancelOperation.Enabled = false;
            buttonRefreshLoadedTapeInfo.Enabled = enabled;
            numericFileIndex.Enabled = enabled;
            SetVirtualTapeUiEnabled(enabled);
        }

        /// <summary>キャンセルボタン押下時、実行中の操作にキャンセルを要求する。</summary>
        private void buttonCancelOperation_Click(object sender, EventArgs e)
        {
            if (_activeOperationCancellation is null)
            {
                return;
            }

            _activeOperationCancellation.Cancel();
            buttonCancelOperation.Enabled = false;
            if (_rewindOnPositionCancellation)
                labelTapePosition.Text = "現在テープ位置: キャンセル要求中...";
            AppendLog($"[{DateTime.Now:HH:mm:ss}] キャンセル要求を送信しました。");
        }

        /// <summary>ログ欄へ1行追記する。</summary>
        /// <param name="message">追記するメッセージ。</param>
        private void AppendLog(string message)
        {
            if (textBoxLog.TextLength > 0)
            {
                textBoxLog.AppendText(Environment.NewLine);
            }

            textBoxLog.AppendText(message);
        }

        /// <summary>ディスク操作の失敗を UI スレッドで記録し、スキップ状態を進捗へ反映する。</summary>
        private void RecordDiskFailure(string operation, string path, Exception exception, bool skipped)
        {
            if (InvokeRequired)
            {
                Invoke(new Action(() => RecordDiskFailure(operation, path, exception, skipped)));
                return;
            }

            var failure = new DiskFailures.DiskFailure(DateTime.Now, operation, path, exception.GetType().FullName ?? exception.GetType().Name, exception.Message, skipped);
            _diskFailures.Add(failure);
            if (skipped && _ioStatusSnapshot is not null) _ioStatusSnapshot.HasSkippedFiles = true;
            textBoxDiskFailures.AppendText($"[{failure.Time:yyyy-MM-dd HH:mm:ss}] {failure.Operation} {(failure.Skipped ? "スキップ" : "失敗")}: {failure.Path}{Environment.NewLine}{failure.ExceptionType}: {failure.Reason}{Environment.NewLine}");
        }

        /// <summary>ユーザー操作の指示内容を時刻付きでログへ追記する。</summary>
        /// <param name="instruction">指示内容。</param>
        private void AppendInstructionLog(string instruction)
        {
            AppendLog($"[{DateTime.Now:HH:mm:ss}] 指示: {instruction}");
        }

        /// <summary>現在の I/O 状態から進捗表示と必要なログを更新する。</summary>
        private void UpdateIoStatus(bool force = false, string? outcome = null)
            => IoStatus.Update(_ioStatusSnapshot, _ioElapsedStopwatch.Elapsed, statusLabelIo, progressBarIo, labelIoProgress, AppendLog, force, outcome);

        /// <summary>I/O経過時間をストップウォッチ形式で表示する。</summary>
        private void UpdateIoElapsedLabel()
        {
            var elapsed = _ioElapsedStopwatch.Elapsed;
            statusLabelElapsed.Text = $"経過時間: {(int)elapsed.TotalHours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}";
        }

        /// <summary>
        /// I/O操作の経過時間表示を開始する。
        /// </summary>
        private void StartIoElapsedTimer()
        {
            _ioElapsedStopwatch.Restart();
            UpdateIoElapsedLabel();
            _ioElapsedTimer.Start();
        }

        /// <summary>累計転送量を受け取り、UIタイマーによる進捗表示を開始する。</summary>
        private Action<long> CreateIoProgressReporter(string label, long? totalBytes = null)
        {
            ++_ioProgressGeneration;
            var hasKnownTotal = totalBytes.HasValue && totalBytes.Value >= 0;
            var snapshot = new IoStatus.IoStatusSnapshot(label, hasKnownTotal ? totalBytes : null);
            _ioStatusSnapshot = snapshot;
            statusLabelIo.Text = $"{label}: 開始 | 転送量: {IoStatus.FormatTransferred(0, null)} | 現在速度: 0.000 MiB/s";
            progressBarIo.Visible = true;
            if (hasKnownTotal)
            {
                progressBarIo.Style = ProgressBarStyle.Blocks;
                progressBarIo.Minimum = 0;
                progressBarIo.Maximum = 1000;
                progressBarIo.Value = 0;
                labelIoProgress.Text = $"{label}: 0 / {totalBytes!.Value:N0} バイト (0%)";
            }
            else
            {
                progressBarIo.Style = ProgressBarStyle.Marquee;
                labelIoProgress.Text = $"{label}: 転送中 (総量不明)";
            }

            return transferredBytes => Interlocked.Exchange(ref snapshot.TransferredBytes, transferredBytes);
        }

        /// <summary>
        /// 任意の状況メッセージをログへ出力する通知デリゲートを生成する。
        /// UI スレッドで生成すること(<see cref="Progress{T}"/> により UI スレッドへ通知される)。
        /// </summary>
        /// <param name="label">ログに表示する処理名。</param>
        /// <returns>状況メッセージを受け取る通知デリゲート。</returns>
        private Action<string> CreateIoStatusReporter(string label)
        {
            var generation = _ioProgressGeneration;
            IProgress<string> progress = new Progress<string>(message =>
            {
                if (generation == _ioProgressGeneration)
                {
                    labelIoProgress.Text = $"{label}: {message}";
                }

                AppendLog($"[{DateTime.Now:HH:mm:ss}] 入出力状況({label}): {message}");
            });

            return message => progress.Report(message);
        }

        /// <summary>テープ操作終了後、経過時間計測を停止し、進捗バーを待機状態へ戻す。</summary>
        private void ResetIoProgress(string outcome)
        {
            _ioElapsedTimer.Stop();
            UpdateIoStatus(force: true, outcome: outcome);
            _ioStatusSnapshot = null;
            UpdateIoElapsedLabel();
            _ioProgressGeneration++;
            progressBarIo.Style = ProgressBarStyle.Blocks;
            progressBarIo.Minimum = 0;
            progressBarIo.Maximum = 1000;
            progressBarIo.Value = 0;
            progressBarIo.Visible = false;
            labelIoProgress.Text = "入出力進捗: 待機中";
        }

        /// <summary>選択中のアーカイブ形式の表示名("tar.gz" または "tar")を取得する。</summary>
        private string GetArchiveFormatName() => _selectedArchiveFormat == ArchiveFormat.TarGz ? "tar.gz" : "tar";

        /// <summary>選択中のアーカイブ形式が gzip 圧縮を使うかどうかを取得する。現在は未使用。</summary>
        private bool UseGzipForArchive() => _selectedArchiveFormat == ArchiveFormat.TarGz;

        /// <summary>アーカイブ形式トグルボタンの表示を選択中の形式に合わせて更新する。</summary>
        private void UpdateArchiveFormatToggleButtonText()
        {
            buttonArchiveFormatToggle.Text = $"アーカイブ形式: {GetArchiveFormatName()}";
        }

        /// <summary>アーカイブ形式トグルボタン押下時、tar.gz と tar を切り替える。</summary>
        private void buttonArchiveFormatToggle_Click(object sender, EventArgs e)
        {
            _selectedArchiveFormat = _selectedArchiveFormat == ArchiveFormat.TarGz ? ArchiveFormat.Tar : ArchiveFormat.TarGz;
            UpdateArchiveFormatToggleButtonText();
            AppendLog($"[{DateTime.Now:HH:mm:ss}] アーカイブ形式を {GetArchiveFormatName()} に切り替えました。");
        }

        /// <summary>「指定Index先頭へ移動」押下時、巻き戻してから指定 Index のファイル先頭へ移動する。</summary>
        private async void buttonMoveToStart_Click(object sender, EventArgs e)
        {
            var fileIndex = (uint)numericFileIndex.Value;
            var driveIndex = (uint)numericDriveIndex.Value;
            AppendInstructionLog($"ドライブ {driveIndex} の Index {fileIndex} 先頭へ移動");
            await ExecuteTapeOperationAsync(
                "指定Index先頭へ移動",
                false,
                (handle, cancellationToken) =>
                {
                    MoveToFileIndexStart(handle, fileIndex, cancellationToken);
                    return $"Index {fileIndex} の先頭へ移動しました。";
                }, allowCancellation: true, sourceInfoIndex: fileIndex, cancelPositioningToStart: true);
        }

        /// <summary>「指定Index終端へ移動」押下時、巻き戻してから指定 Index の直後の FileMark の後ろ(次ファイルの先頭)へ移動する。</summary>
        private async void buttonMoveToEnd_Click(object sender, EventArgs e)
        {
            var fileIndex = (uint)numericFileIndex.Value;
            var driveIndex = (uint)numericDriveIndex.Value;
            AppendInstructionLog($"ドライブ {driveIndex} の Index {fileIndex} 終端へ移動");
            await ExecuteTapeOperationAsync(
                "指定Index終端へ移動",
                false,
                (handle, cancellationToken) =>
                {
                    MoveToFileIndexStart(handle, checked(fileIndex + 1), cancellationToken);
                    return $"Index {fileIndex} の終端へ移動しました。";
                }, allowCancellation: true, sourceInfoIndex: fileIndex, cancelPositioningToStart: true);
        }

        /// <summary>
        /// 「現在位置へファイル書き込み」押下時、選択したファイルを現在位置へ書き込み、FileMark を付与する。
        /// キャンセル可能。
        /// </summary>
        private async void buttonWriteFile_Click(object sender, EventArgs e)
        {
            var driveIndex = (uint)numericDriveIndex.Value;
            AppendInstructionLog($"ドライブ {driveIndex} の現在位置へファイル書き込み");

            using var dialog = new OpenFileDialog
            {
                Title = "テープへ書き込むファイルを選択",
                Filter = "すべてのファイル (*.*)|*.*"
            };

            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                AppendLog($"[{DateTime.Now:HH:mm:ss}] ファイル選択がキャンセルされました。");
                return;
            }

            var filePath = dialog.FileName;
            var bufferSize = (int)numericBufferSizeKiB.Value * 1024;
            long fileLength;
            try
            {
                fileLength = new FileInfo(filePath).Length;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                var skipped = IsAccessDenied(ex);
                RecordDiskFailure("ディスク読み出し", filePath, ex, skipped);
                AppendLog($"[{DateTime.Now:HH:mm:ss}] ファイル書き込み{(skipped ? "スキップ" : "失敗")}: {ex.Message}");
                if (!skipped) MessageBox.Show(this, ex.Message, "ファイル書き込み", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            StartIoElapsedTimer();
            var ioProgress = CreateIoProgressReporter("ファイル書き込み", fileLength);
            AppendLog($"[{DateTime.Now:HH:mm:ss}] 書き込み元: {filePath}, バッファサイズ: {bufferSize:N0} バイト");
            await ExecuteTapeOperationAsync(
                "現在位置へファイル書き込み",
                true,
                (handle, cancellationToken) =>
                {
                    var media = GetMediaParameters(handle);
                    var writeStatistics = WriteHostFileToTape(handle, filePath, bufferSize, ioProgress, cancellationToken,
                        (path, ex, skipped) => RecordDiskFailure("ディスク読み出し", path, ex, skipped));
                    return writeStatistics.HasValue
                        ? $"媒体BlockSize={media.BlockSize:N0} バイト, {Path.GetFileName(filePath)} を {writeStatistics.Value.TotalBytesWritten:N0} バイト書き込みました。{FormatWriteStatistics(writeStatistics.Value)}"
                        : "アクセス拒否のため対象ファイルをスキップしました。対象データの書き込みは行っていません。";
                },
                allowCancellation: true,
                mediaExchangeStatus: "非対応");
        }

        /// <summary>「現在位置からファイル読み込み」
        private async void buttonReadFile_Click(object sender, EventArgs e)
        {
            var driveIndex = (uint)numericDriveIndex.Value;
            AppendInstructionLog($"ドライブ {driveIndex} の現在位置からファイル読み込み");

            using var dialog = new SaveFileDialog
            {
                Title = "テープから読み込んだデータの保存先",
                Filter = "すべてのファイル (*.*)|*.*",
                FileName = $"tape_{DateTime.Now:yyyyMMdd_HHmmss}.bin"
            };

            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                AppendLog($"[{DateTime.Now:HH:mm:ss}] 保存先選択がキャンセルされました。");
                return;
            }

            var filePath = dialog.FileName;
            var bufferSize = (int)numericBufferSizeKiB.Value * 1024;
            StartIoElapsedTimer();
            var ioProgress = CreateIoProgressReporter("ファイル読み込み");
            AppendLog($"[{DateTime.Now:HH:mm:ss}] 読み込み保存先: {filePath}, バッファサイズ: {bufferSize:N0} バイト");
            await ExecuteTapeOperationAsync(
                "現在位置からファイル読み込み",
                false,
                (handle, cancellationToken) =>
                {
                    var media = GetMediaParameters(handle);
                    var readBytes = ReadTapeToHostFile(handle, filePath, bufferSize, ioProgress, cancellationToken,
                        (path, ex, skipped) => RecordDiskFailure("ディスク書き込み", path, ex, skipped));
                    return readBytes.HasValue
                        ? $"媒体BlockSize={media.BlockSize:N0} バイト, {Path.GetFileName(filePath)} へ {readBytes.Value:N0} バイト保存しました。"
                        : "アクセス拒否のため保存先ファイルをスキップしました。対象データの読み出しは行っていません。";
                },
                allowCancellation: true,
                mediaExchangeStatus: "非対応");
        }

        /// <summary>「テープをイジェクト」
        private async void buttonEjectTape_Click(object sender, EventArgs e)
        {
            var driveIndex = (uint)numericDriveIndex.Value;
            AppendInstructionLog($"ドライブ {driveIndex} のテープをイジェクト");
            await ExecuteTapeOperationAsync(
                "テープイジェクト",
                true,
                handle =>
                {
                    var status = handle.Prepare(TapeUnload);
                    EnsureTapeStatusSuccess(status, "テープのイジェクトに失敗しました。");
                    return "テープをイジェクトしました。";
                });
        }

        /// <summary>「テープをリテンション」押下時、テープの張力を調整する。</summary>
        private async void buttonRetensionTape_Click(object sender, EventArgs e)
        {
            var driveIndex = (uint)numericDriveIndex.Value;
            AppendInstructionLog($"ドライブ {driveIndex} のテープをリテンション");
            await ExecuteTapeOperationAsync(
                "テープリテンション",
                true,
                handle =>
                {
                    var status = handle.Prepare(TapeTension);
                    EnsureTapeStatusSuccess(status, "テープのリテンションに失敗しました。");
                    return "テープのリテンションが完了しました。";
                });
        }

        /// <summary>パーティション操作フォームを表示し、選択された操作を実行する。</summary>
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
                await CreatePartitionAsync(dialog.PartitionSizeMb);
            else if (result == DialogResult.No)
                await RemovePartitionAsync();
            else if (result == DialogResult.Abort)
                await ClearPartitionInfoByScsiAsync();
        }

        /// <summary>既存データの上書きを確認し、4 GiB の書き込みと読み戻し検証を開始する。</summary>
        private async void buttonTapeSpeedTest_Click(object sender, EventArgs e)
        {
            var driveIndex = (uint)numericDriveIndex.Value;
            var length = TapeSpeedTest.TapeRoundTripTestLength;
            var confirm = MessageBox.Show(
                this,
                $"{(_useVirtualTape ? "模擬テープ" : $"ドライブ {driveIndex} のテープ")}を巻き戻し、先頭から 4 GiB ({length:N0} バイト) を書き込みます。\n\n既存データは上書きされ、途中でキャンセルまたは失敗しても元に戻せません。書き込み後に巻き戻して読み戻し検証します。\n\n空、または上書きしてよいテープであることを確認して続行しますか？",
                "4 GiB テープ読み書きテストの確認",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);

            if (confirm != DialogResult.Yes)
            {
                AppendLog($"[{DateTime.Now:HH:mm:ss}] 4 GiB テープ読み書きテストは開始されませんでした。");
                return;
            }

            var bufferSize = (int)numericBufferSizeKiB.Value * 1024;
            StartIoElapsedTimer();
            var progress = CreateIoProgressReporter("4 GiB テープ検証", length * 2);
            var status = CreateIoStatusReporter("4 GiB テープ検証");
            AppendLog($"[{DateTime.Now:HH:mm:ss}] テープ検証開始: ドライブ {driveIndex}, 書き込み量 {length:N0} バイト");

            await ExecuteTapeOperationAsync(
                "4 GiB テープ書き込み・読み込み検証",
                true,
                (handle, cancellationToken) => TapeSpeedTest.RunTapeRoundTripTest(handle, bufferSize, progress, status,
                    device => GetMediaParameters(device).BlockSize, ValidateTapeBufferSize, RewindTape, WriteSingleFileMark,
                    EnsureTapeStatusSuccess, CreateDetailedWin32Exception, cancellationToken),
                allowCancellation: true);
        }

        /// <summary>「テープ全体を消去」押下時、選択した消去方式で確認後にテープ全体を消去する。</summary>
        private async void buttonEraseTape_Click(object sender, EventArgs e)
        {
            if (comboBoxEraseType.SelectedIndex < 0)
            {
                AppendLog($"[{DateTime.Now:HH:mm:ss}] 消去方式が未選択です。");
                MessageBox.Show(this, "消去方式を選択してください。", "テープ消去", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var eraseType = comboBoxEraseType.SelectedIndex == 1 ? TapeEraseLong : TapeEraseShort;
            var eraseTypeName = comboBoxEraseType.SelectedIndex == 1 ? "ロング消去" : "ショート消去";
            var driveIndex = (uint)numericDriveIndex.Value;
            AppendInstructionLog($"ドライブ {driveIndex} を {eraseTypeName} でテープ全体消去");

            var confirm = MessageBox.Show(
                this,
                $"テープ全体を{eraseTypeName}します。実行しますか？\n\nキャンセルしても直ちに停止するとは限らず、消去済みデータは元に戻りません。媒体やドライブの状態が不明になる場合があります。",
                "テープ消去の確認",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);

            if (confirm != DialogResult.Yes)
            {
                AppendLog($"[{DateTime.Now:HH:mm:ss}] テープ消去はキャンセルされました。");
                return;
            }

            const string eraseWarning = "消去が途中で中断された可能性があります。データは元に戻らず、媒体とドライブの状態は不明です。ドライブの動作が停止したことと媒体の状態を確認してから操作してください。";
            await ExecuteTapeOperationAsync(
                "テープ全体消去",
                true,
                (handle, cancellationToken) =>
                {
                    EraseWholeTape(handle, eraseType, cancellationToken, error => Invoke(() =>
                        AppendLog($"[{DateTime.Now:HH:mm:ss}] テープ消去のキャンセル要求に失敗しました: {CreateDetailedWin32Exception(error, "中断要求エラー").Message}")));
                    Invoke(() => buttonCancelOperation.Enabled = false);
                    return $"{eraseTypeName}を実行しました。";
                },
                allowCancellation: true,
                cancellationWarning: eraseWarning,
                failureWarning: eraseWarning);
        }

        /// <summary>「テープ状態を取得」押下時、ドライブ状態と現在のファイル Index をログへ出力する。</summary>
        private async void buttonGetTapeStatus_Click(object sender, EventArgs e)
        {
            var driveIndex = (uint)numericDriveIndex.Value;
            AppendInstructionLog($"ドライブ {driveIndex} のテープ状態取得");

            await ExecuteTapeOperationAsync(
                "テープ状態取得",
                false,
                handle =>
                {
                    var statusCode = handle.GetStatus();
                    var index = GetCurrentFileMarkIndex(handle);
                    var indexText = index.HasValue ? index.Value.ToString() : "取得不可(ドライブ未対応)";
                    return $"{FormatTapeStatus(statusCode)}, 現在Index={indexText}";
                });
        }

        /// <summary>「パーティーション作成」押下時、確認後に指定サイズと残り領域の2領域を作成する。</summary>
        private async Task CreatePartitionAsync(uint firstPartitionSizeMb)
        {
            var driveIndex = (uint)numericDriveIndex.Value;
            AppendInstructionLog($"ドライブ {driveIndex} にサイズ指定パーティションを作成 ({firstPartitionSizeMb}MB、残り領域)");

            var confirm = MessageBox.Show(
                this,
                $"対象: ドライブ {driveIndex} (\\\\.\\TAPE{driveIndex})\n指定サイズ: {firstPartitionSizeMb} MB、残り: もう一方の領域\n\nテープを再構成し、既存データはすべて失われます。\nバックアップを確認のうえ実行しますか？",
                "パーティーション作成の確認",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);

            if (confirm != DialogResult.Yes)
            {
                AppendLog($"[{DateTime.Now:HH:mm:ss}] パーティーション作成はキャンセルされました。");
                return;
            }

            await ExecuteTapeOperationAsync(
                "パーティーション作成",
                true,
                handle =>
                {
                    CreateFixedPartitions(handle, firstPartitionSizeMb);
                    return $"サイズ {firstPartitionSizeMb} MB と残り領域を要求し、2パーティションを確認しました。実際のサイズはドライブで確認してください。";
                });
        }

        /// <summary>「パーティーション解除」押下時、確認後に1パーティーションへ再構成する。</summary>
        private async Task RemovePartitionAsync()
        {
            var driveIndex = (uint)numericDriveIndex.Value;
            AppendInstructionLog($"ドライブ {driveIndex} のパーティーション解除 (1パーティーションへ再構成)");

            var confirm = MessageBox.Show(
                this,
                $"対象: ドライブ {driveIndex} (\\\\.\\TAPE{driveIndex})\n1つのパーティションへ再構成します。\n\nテープ上の既存データはすべて失われます。\nバックアップを確認のうえ実行しますか？",
                "パーティーション解除の確認",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);

            if (confirm != DialogResult.Yes)
            {
                AppendLog($"[{DateTime.Now:HH:mm:ss}] パーティーション解除はキャンセルされました。");
                return;
            }

            await ExecuteTapeOperationAsync(
                "パーティーション解除",
                true,
                handle =>
                {
                    RemovePartitions(handle);
                    return "パーティーションを解除し、1パーティーションへ再構成しました。";
                });
        }

        /// <summary>「ドライブ情報を取得」押下時、ドライブ情報をログへ出力する。</summary>
        private async void buttonGetDriveInfo_Click(object sender, EventArgs e)
        {
            var driveIndex = (uint)numericDriveIndex.Value;
            AppendInstructionLog($"ドライブ {driveIndex} のドライブ情報取得");

            await ExecuteTapeOperationAsync(
                "ドライブ情報取得",
                false,
                handle =>
                {
                    var parameters = GetDriveParameters(handle);
                    return FormatDriveParameters(parameters);
                });
        }

        /// <summary>ドライブ圧縮ボタン押下時、現在の圧縮状態を反転してボタン表示とログを更新する。</summary>
        private async void buttonEnableDriveCompression_Click(object sender, EventArgs e)
        {
            var driveIndex = (uint)numericDriveIndex.Value;
            AppendInstructionLog($"ドライブ {driveIndex} の圧縮状態を切り替え");
            bool? updatedCompression = null;

            await ExecuteTapeOperationAsync(
                "ドライブ圧縮状態切り替え",
                true,
                handle =>
                {
                    var current = GetDriveParameters(handle);
                    var requestedCompression = !current.Compression;
                    SetDriveCompression(handle, requestedCompression);
                    var updated = GetDriveParameters(handle);
                    updatedCompression = updated.Compression;
                    if (updated.Compression != requestedCompression)
                    {
                        throw new IOException($"ドライブ圧縮設定が要求した状態に変更されませんでした。{FormatCompressionState(updated)}");
                    }

                    return $"{FormatCompressionState(updated)} に切り替えました。";
                });

            if (updatedCompression.HasValue)
            {
                UpdateDriveCompressionButton(updatedCompression.Value);
            }
        }

        /// <summary>「ドライブ圧縮状態を確認」押下時、ハードウェア圧縮の有効/無効をログとボタンへ反映する。</summary>
        private async void buttonCheckDriveCompression_Click(object sender, EventArgs e)
        {
            var driveIndex = (uint)numericDriveIndex.Value;
            AppendInstructionLog($"ドライブ {driveIndex} の圧縮機能状態確認");

            bool? compressionEnabled = null;
            await ExecuteTapeOperationAsync(
                "ドライブ圧縮状態確認",
                false,
                handle =>
                {
                    var parameters = GetDriveParameters(handle);
                    compressionEnabled = parameters.Compression;
                    return FormatCompressionState(parameters);
                });

            if (compressionEnabled.HasValue)
            {
                UpdateDriveCompressionButton(compressionEnabled.Value);
            }
        }

        /// <summary>「SCSIでパーティーション情報削除」押下時、確認後に SCSI MODE SELECT でパーティーション情報を削除する。</summary>
        private async Task ClearPartitionInfoByScsiAsync()
        {
            var driveIndex = (uint)numericDriveIndex.Value;
            AppendInstructionLog($"ドライブ {driveIndex} でSCSI MODE SELECTによりパーティーション情報削除");

            var confirm = MessageBox.Show(
                this,
                $"対象: ドライブ {driveIndex} (\\\\.\\TAPE{driveIndex})\nSCSIレベルでパーティション情報を変更します。\n\n既存データが失われる可能性があります。\nバックアップを確認のうえ実行しますか？",
                "SCSIパーティーション情報削除の確認",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);

            if (confirm != DialogResult.Yes)
            {
                AppendLog($"[{DateTime.Now:HH:mm:ss}] SCSIパーティーション情報削除はキャンセルされました。");
                return;
            }

            await ExecuteTapeOperationAsync(
                "SCSIパーティーション情報削除",
                true,
                handle =>
                {
                    ClearPartitionInfoByScsi(handle);
                    TapeGetMediaParameters media;
                    try
                    {
                        media = GetMediaParameters(handle);
                    }
                    catch (IOException ex)
                    {
                        throw new IOException("SCSI命令は成功しましたが、変更後の情報を取得できません。媒体の状態を再確認してください。", ex);
                    }

                    if (media.PartitionCount == 0)
                    {
                        throw new IOException("SCSI命令は成功しましたが、変更後のパーティション数を確認できません。媒体の状態を再確認してください。");
                    }

                    return $"SCSI MODE SELECTを実行しました。変更後の報告パーティション数={media.PartitionCount}。";
                });
        }

        /// <summary>テープ操作と媒体交換を接続し、フォルダを複数巻 tar として書き込む。</summary>
        private TapeWriteStatistics WriteMultiVolumeTarArchiveStreaming(ITapeDevice handle, string sourceDirectoryPath,
            int bufferSize, Action<long>? progressCallback, Func<int, bool> requestNextTape,
            CancellationToken cancellationToken, Action<string, Exception, bool> reportDiskFailure, bool includeAcl = false)
        {
            var writer = new MultiVolumeStreamingWriter(device => GetMediaParameters(device).BlockSize,
                ValidateTapeBufferSize, device => RewindAfterMediaExchange(device, cancellationToken), WriteSingleFileMark, CreateDetailedWin32Exception);
            var result = writer.WriteMultiVolumeTarArchiveStreaming(handle, sourceDirectoryPath, bufferSize, progressCallback,
                requestNextTape, cancellationToken, reportDiskFailure, ReportLoadedTapeInfo, includeAcl);
            return new TapeWriteStatistics(result.WriteCallCount, result.MinimumWriteSize, result.MaximumWriteSize, result.TotalBytesWritten);
        }

        /// <summary>複数巻または従来の単巻形式を判別し、指定フォルダへ復元する。</summary>
        private (long BytesRead, string Format) RestoreArchiveFromTape(ITapeDevice handle, string destinationDirectoryPath,
            int bufferSize, Action<long>? progressCallback, Func<int, bool> requestNextTape,
            Action<bool> reportMediaExchangeSupport, Action<string, Exception, bool> reportExtractionFailure,
            Action<string, Exception, bool> reportTemporaryWriteFailure, Action<string, Exception, bool> reportTemporaryReadFailure,
            CancellationToken cancellationToken, bool restoreAcl = false)
            => MultiVolumeArchiveReader.RestoreArchiveFromTape(handle, destinationDirectoryPath, bufferSize, progressCallback,
                requestNextTape, reportMediaExchangeSupport, reportExtractionFailure, reportTemporaryWriteFailure,
                reportTemporaryReadFailure, ReportLoadedTapeInfo, device => GetMediaParameters(device).BlockSize,
                ValidateTapeBufferSize, device => RewindAfterMediaExchange(device, cancellationToken),
                (path, destination, report, readReport, token) => ExtractArchiveToDirectory(path, destination, report, readReport, token, restoreAcl),
                DeleteTemporaryFileIfExists, cancellationToken, restoreAcl);

        /// <summary>媒体交換後の巻き戻し時に、媒体変更通知の再試行をログに記録する。</summary>
        private void RewindAfterMediaExchange(ITapeDevice device, CancellationToken cancellationToken)
        {
            TapeMediaExchange.RewindAfterExchange(device, cancellationToken,
                () => Invoke(() => AppendLog($"[{DateTime.Now:HH:mm:ss}] 媒体変更を検出しました。交換後のテープ巻き戻しを再試行します。")));
        }

        /// <summary>
        /// 「フォルダをアーカイブ化して現在位置へ保存」押下時、選択したフォルダを選択中の形式でアーカイブ化し、
        /// 現在位置へストリーミング書き込みする。中断時の復旧位置には画面のファイル Index を使用する。キャンセル可能。
        /// </summary>
        private async void buttonWriteFolderTarGz_Click(object sender, EventArgs e)
        {
            var driveIndex = (uint)numericDriveIndex.Value;
            var archiveFormat = GetArchiveFormatName();
            AppendInstructionLog($"ドライブ {driveIndex} の現在位置へフォルダを{archiveFormat}化して保存");

            using var dialog = new FolderBrowserDialog
            {
                Description = "テープへ保存するフォルダを選択してください",
                UseDescriptionForTitle = true,
                ShowNewFolderButton = false
            };

            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                AppendLog($"[{DateTime.Now:HH:mm:ss}] フォルダ選択がキャンセルされました。");
                return;
            }

            var sourceDirectoryPath = dialog.SelectedPath;
            var bufferSize = (int)numericBufferSizeKiB.Value * 1024;
            var currentFileIndex = (uint)numericFileIndex.Value;
            var selectedArchiveFormat = _selectedArchiveFormat;
            var includeAcl = checkBoxArchiveAcl.Checked;
            StartIoElapsedTimer();
            var ioProgress = CreateIoProgressReporter("アーカイブ保存");
            var ioStatus = CreateIoStatusReporter("アーカイブ保存");
            AppendLog($"[{DateTime.Now:HH:mm:ss}] 保存元フォルダ: {sourceDirectoryPath}, バッファサイズ: {bufferSize:N0} バイト, ACL 保存: {(includeAcl ? "有効" : "無効")}");

            await ExecuteTapeOperationAsync(
                "フォルダアーカイブ保存",
                true,
                (handle, cancellationToken) =>
                {
                    var media = GetMediaParameters(handle);
                    ioStatus($"媒体BlockSize={media.BlockSize:N0} バイト");
                    ioStatus($"変換開始 形式={archiveFormat}");
                    var skippedCount = 0;
                    void ReportFailure(string path, Exception ex, bool skipped)
                    {
                        if (skipped) skippedCount++;
                        RecordDiskFailure("ディスク読み出し", path, ex, skipped);
                    }
                    var writeStatistics = selectedArchiveFormat == ArchiveFormat.Tar
                        ? WriteMultiVolumeTarArchiveStreaming(
                            handle,
                            sourceDirectoryPath,
                            bufferSize,
                            ioProgress,
                            volume => TapeMediaExchange.RequestNextTape(this, _useVirtualTape, SetLoadedTapeInfoUnknown,
                                () => SelectVirtualTapeCore(exchange: true), volume, "tar保存"),
                            cancellationToken,
                            ReportFailure,
                            includeAcl)
                        : WriteDirectoryArchiveToTapeStreaming(handle, sourceDirectoryPath, selectedArchiveFormat, currentFileIndex, bufferSize, ioProgress, cancellationToken, ReportFailure, includeAcl);
                    ioStatus(selectedArchiveFormat == ArchiveFormat.Tar ? "tar書き込み完了" : "FileMark書き込み開始");
                    var sourceName = Path.GetFileName(Path.TrimEndingDirectorySeparator(sourceDirectoryPath));
                    if (string.IsNullOrEmpty(sourceName)) sourceName = sourceDirectoryPath;
                    return $"{sourceName} を{archiveFormat}化して {writeStatistics.TotalBytesWritten:N0} バイト書き込みました。アクセス拒否によるスキップ: {skippedCount} 件。{FormatWriteStatistics(writeStatistics)}";
                },
                allowCancellation: true,
                mediaExchangeStatus: selectedArchiveFormat == ArchiveFormat.Tar ? "対応" : "非対応");
        }

        /// <summary>
        /// 「現在位置からアーカイブを読み出してフォルダ復元」押下時、現在位置から次の FileMark までを一時ファイルへ読み出し、
        /// 形式を判別して選択したフォルダへ展開する。一時ファイルは処理後に削除する。キャンセル可能。
        /// </summary>
        private async void buttonRestoreFolderTarGz_Click(object sender, EventArgs e)
        {
            var driveIndex = (uint)numericDriveIndex.Value;
            AppendInstructionLog($"ドライブ {driveIndex} の現在位置からtar.gzを読み出してフォルダ復元");

            using var dialog = new FolderBrowserDialog
            {
                Description = "復元先フォルダを選択してください",
                UseDescriptionForTitle = true,
                ShowNewFolderButton = true
            };

            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                AppendLog($"[{DateTime.Now:HH:mm:ss}] 復元先フォルダ選択がキャンセルされました。");
                return;
            }

            var destinationDirectoryPath = dialog.SelectedPath;
            var bufferSize = (int)numericBufferSizeKiB.Value * 1024;
            var restoreAcl = checkBoxArchiveAcl.Checked;
            if (restoreAcl && MessageBox.Show(this,
                "保存されたアクセス許可を適用します。復元先の既存フォルダの権限も変更される場合があります。信頼できるアーカイブだけを復元してください。\n\nACL 情報がない場合や適用に失敗した場合、途中で復元を中止します。続行しますか？",
                "ACL 復元の確認", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                AppendLog($"[{DateTime.Now:HH:mm:ss}] ACL 復元がキャンセルされました。");
                return;
            }
            StartIoElapsedTimer();
            var ioProgress = CreateIoProgressReporter("アーカイブ復元");
            var ioStatus = CreateIoStatusReporter("アーカイブ復元");
            AppendLog($"[{DateTime.Now:HH:mm:ss}] 復元先フォルダ: {destinationDirectoryPath}, バッファサイズ: {bufferSize:N0} バイト, ACL 復元: {(restoreAcl ? "有効" : "無効")}");

            await ExecuteTapeOperationAsync(
                "アーカイブフォルダ復元",
                false,
                (handle, cancellationToken) =>
                {
                    var media = GetMediaParameters(handle);
                    ioStatus($"媒体BlockSize={media.BlockSize:N0} バイト");
                    ioStatus("テープ読み出し・展開開始");
                    var skippedCount = 0;
                    void ReportExtractionFailure(string path, Exception ex, bool skipped)
                    {
                        if (skipped) skippedCount++;
                        RecordDiskFailure("ディスク書き込み", path, ex, skipped);
                    }
                    var (readBytes, detectedFormat) = RestoreArchiveFromTape(
                        handle,
                        destinationDirectoryPath,
                        bufferSize,
                        ioProgress,
                        volume => TapeMediaExchange.RequestNextTape(this, _useVirtualTape, SetLoadedTapeInfoUnknown,
                            () => SelectVirtualTapeCore(exchange: true), volume, "アーカイブ復元"),
                        supported => Invoke(new Action(() => labelMediaExchange.Text = $"メディア交換: {(supported ? "対応" : "非対応")}")),
                        ReportExtractionFailure,
                        (path, ex, skipped) => RecordDiskFailure("一時ファイル書き込み", path, ex, skipped),
                        (path, ex, skipped) => RecordDiskFailure("一時ファイル読み出し", path, ex, skipped),
                        cancellationToken,
                        restoreAcl);
                    ioStatus("展開完了");
                    return $"{detectedFormat}データを {readBytes:N0} バイト読み出してフォルダへ復元しました。アクセス拒否によるスキップ: {skippedCount} 件。";
                },
                allowCancellation: true,
                mediaExchangeStatus: "判別中");
        }

        /// <summary>
        /// アーカイブファイルの形式を判別し、指定フォルダへ展開する(既存ファイルは上書き)。
        /// マジックヘッダがあればその形式を優先し、無効フラグ付きの場合は展開を中止する。
        /// </summary>
        /// <param name="archivePath">アーカイブファイルのパス。</param>
        /// <param name="destinationDirectoryPath">展開先フォルダ。存在しない場合は作成する。</param>
        /// <returns>展開した形式の表示名("tar.gz" または "tar")。</returns>
        /// <exception cref="InvalidDataException">無効化されたアーカイブ、または tar/tar.gz として展開できない場合。</exception>
        private static string ExtractArchiveToDirectory(string archivePath, string destinationDirectoryPath,
            Action<string, Exception, bool> reportFailure, Action<string, Exception, bool> reportReadFailure, CancellationToken cancellationToken,
            bool restoreAcl = false)
        {
            ArchiveFormat detectedFormat;
            FileStream archiveFile;
            try
            {
                detectedFormat = DetectArchiveFormat(archivePath);
                archiveFile = File.OpenRead(archivePath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                reportReadFailure(archivePath, ex, false);
                throw;
            }

            using (archiveFile)
            using (var inputStream = new ReportedReadStream(archiveFile, archivePath, reportReadFailure))
            {
                _ = TryReadSourceMetadataHeader(inputStream, out _);
                if (TryReadArchiveMagicHeader(inputStream, out var headerFormat, out var isValid))
                {
                    if (!isValid)
                    {
                        throw new InvalidDataException("読み出しデータはキャンセル済みアーカイブとして無効化されています。復元を停止します。");
                    }

                    detectedFormat = headerFormat;
                }

                if (detectedFormat == ArchiveFormat.TarGz)
                {
                    using var gzipStream = new GZipStream(inputStream, CompressionMode.Decompress);
                    ArchiveExtraction.ExtractArchiveEntries(gzipStream, destinationDirectoryPath, reportFailure, cancellationToken, restoreAcl);
                    return "tar.gz";
                }

                ArchiveExtraction.ExtractArchiveEntries(inputStream, destinationDirectoryPath, reportFailure, cancellationToken, restoreAcl);
                return "tar";
            }
        }

        /// <summary>
        /// アーカイブファイルの形式を判別する。
        /// マジックヘッダ → gzip シグネチャ(1F 8B) → tar ヘッダ(全ゼロ、または "ustar" シグネチャ)の順に判定する。
        /// </summary>
        /// <param name="archivePath">アーカイブファイルのパス。</param>
        /// <returns>判別した形式。</returns>
        /// <exception cref="InvalidDataException">無効化されたアーカイブ、または tar/tar.gz と判別できない場合。</exception>
        private static ArchiveFormat DetectArchiveFormat(string archivePath)
        {
            using var stream = File.OpenRead(archivePath);
            var hasSourceMetadata = TryReadSourceMetadataHeader(stream, out _);

            if (TryReadArchiveMagicHeader(stream, out var headerFormat, out var isValid))
            {
                if (!isValid)
                {
                    throw new InvalidDataException("読み出しデータはキャンセル済みアーカイブとして無効化されています。復元を停止します。");
                }

                return headerFormat;
            }

            if (hasSourceMetadata)
            {
                throw new InvalidDataException("保存元情報に続くアーカイブヘッダーがありません。");
            }

            Span<byte> magic = stackalloc byte[2];
            if (stream.Read(magic) == 2 && magic[0] == 0x1F && magic[1] == 0x8B)
            {
                return ArchiveFormat.TarGz;
            }

            stream.Position = 0;
            var header = new byte[512];
            var read = stream.Read(header, 0, header.Length);
            if (read < header.Length)
            {
                throw new InvalidDataException("読み出しデータは tar/tar.gz 形式ではありません。復元を停止します。");
            }

            var isZeroHeader = true;
            for (var i = 0; i < header.Length; i++)
            {
                if (header[i] != 0)
                {
                    isZeroHeader = false;
                    break;
                }
            }
            if (isZeroHeader)
            {
                return ArchiveFormat.Tar;
            }

            var signature = Encoding.ASCII.GetString(header, 257, 5);
            if (signature == "ustar")
            {
                return ArchiveFormat.Tar;
            }

            throw new InvalidDataException("読み出しデータは tar/tar.gz 形式ではありません。復元を停止します。");
        }

        /// <summary>一時ファイルが存在すれば削除する。削除時の例外は無視する。</summary>
        /// <param name="filePath">削除するファイルのパス。</param>
        private static void DeleteTemporaryFileIfExists(string filePath)
        {
            try
            {
                if (File.Exists(filePath))
                {
                    File.Delete(filePath);
                }
            }
            catch
            {
            }
        }

        /// <summary>固定ブロック媒体の入出力サイズがブロック境界に合っていることを確認する。</summary>
        internal static void ValidateTapeBufferSize(int bufferSize, uint blockSize)
        {
            if (blockSize > 1 && (bufferSize < blockSize || bufferSize % blockSize != 0))
            {
                throw new ArgumentException($"バッファサイズ {bufferSize:N0} バイトは、媒体BlockSize {blockSize:N0} バイト以上の整数倍にしてください。");
            }
        }

        /// <summary>
        /// ホスト上のファイルをテープの現在位置へ書き込み、最後に FileMark を1つ書き込む。
        /// 末尾の端数はブロックサイズまでゼロ埋めされる。
        /// </summary>
        /// <param name="tapeHandle">テープハンドル。</param>
        /// <param name="sourcePath">書き込み元ファイルのパス。</param>
        /// <param name="bufferSize">テープ書き込みバッファサイズ。</param>
        /// <param name="progressCallback">進捗通知コールバック。不要なら null。</param>
        /// <param name="cancellationToken">キャンセルトークン。</param>
        /// <returns>テープへの WriteFile 呼び出し統計。</returns>
        private static TapeWriteStatistics? WriteHostFileToTape(
            ITapeDevice tapeHandle,
            string sourcePath,
            int bufferSize,
            Action<long>? progressCallback,
            CancellationToken cancellationToken,
            Action<string, Exception, bool> reportDiskFailure)
        {
            FileStream file;
            try
            {
                file = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                var skipped = IsAccessDenied(ex);
                reportDiskFailure(sourcePath, ex, skipped);
                if (skipped) return null;
                throw;
            }
            using var sourceFile = file;
            using var source = new ReportedReadStream(sourceFile, sourcePath, reportDiskFailure);
            var media = GetMediaParameters(tapeHandle);
            ValidateTapeBufferSize(bufferSize, media.BlockSize);
            var blockSize = media.BlockSize > 1 ? (int)media.BlockSize : 1;

            using var tapeStream = new TapeWriteStream(tapeHandle, blockSize, bufferSize, progressCallback, cancellationToken);
            source.CopyTo(tapeStream);
            tapeStream.Flush();
            cancellationToken.ThrowIfCancellationRequested();
            progressCallback?.Invoke(tapeStream.TotalBytesWritten);

            WriteSingleFileMark(tapeHandle);
            return tapeStream.GetWriteStatistics();
        }

        /// <summary>
        /// テープの現在位置から FileMark・データ終端・媒体終端のいずれかに達するまで読み込み、ホスト上のファイルへ保存する。
        /// </summary>
        /// <param name="tapeHandle">テープハンドル。</param>
        /// <param name="destinationPath">保存先ファイルのパス(既存の場合は上書き)。</param>
        /// <param name="bufferSize">テープ読み出しバッファサイズ。</param>
        /// <param name="progressCallback">進捗通知コールバック。不要なら null。</param>
        /// <param name="cancellationToken">キャンセルトークン。</param>
        /// <returns>読み込んだバイト数。</returns>
        /// <exception cref="Win32Exception">終端以外の理由で読み込みに失敗した場合。</exception>
        private static long? ReadTapeToHostFile(
            ITapeDevice tapeHandle,
            string destinationPath,
            int bufferSize,
            Action<long>? progressCallback,
            CancellationToken cancellationToken,
            Action<string, Exception, bool> reportDiskFailure)
        {
            var media = GetMediaParameters(tapeHandle);
            ValidateTapeBufferSize(bufferSize, media.BlockSize);
            FileStream destinationFile;
            try
            {
                destinationFile = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize: 0);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                var skipped = IsAccessDenied(ex);
                reportDiskFailure(destinationPath, ex, skipped);
                if (skipped) return null;
                throw;
            }
            using var destination = destinationFile;
            void WriteDestination(byte[] bytes, int count)
            {
                try { destination.Write(bytes, 0, count); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                {
                    reportDiskFailure(destinationPath, ex, false);
                    throw;
                }
            }
            var buffer = new byte[bufferSize];
            long totalRead = 0;

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var error = tapeHandle.Read(buffer, buffer.Length, out var bytesRead);
                if (error == 0)
                {
                    if (bytesRead == 0)
                    {
                        break;
                    }

                    WriteDestination(buffer, bytesRead);
                    totalRead += bytesRead;
                    progressCallback?.Invoke(totalRead);
                    continue;
                }

                if (bytesRead > 0)
                {
                    WriteDestination(buffer, bytesRead);
                    totalRead += bytesRead;
                    progressCallback?.Invoke(totalRead);
                }

                if (error == ErrorFilemarkDetected || error == ErrorNoDataDetected || error == ErrorEndOfMedia)
                {
                    break;
                }

                throw new Win32Exception(error, "テープからの読み込みに失敗しました。");
            }

            try { destination.Flush(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                reportDiskFailure(destinationPath, ex, false);
                throw;
            }
            progressCallback?.Invoke(totalRead);
            return totalRead;
        }

        private void checkBoxButtonTapeSpeedTest_CheckedChanged(object sender, EventArgs e)
        {
            buttonTapeSpeedTest.Enabled = checkBoxButtonTapeSpeedTest.Checked;
        }
    }
}
