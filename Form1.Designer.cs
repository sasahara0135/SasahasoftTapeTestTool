namespace SasahasoftTapeTestTool
{
    partial class Form1
    {
        /// <summary>
        ///  Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        ///  Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        /// <summary>
        ///  Required method for Designer support - do not modify
        ///  the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            labelDrive = new Label();
            numericDriveIndex = new NumericUpDown();
            labelFileIndex = new Label();
            numericFileIndex = new NumericUpDown();
            buttonMoveToStart = new Button();
            buttonMoveToEnd = new Button();
            buttonWriteFile = new Button();
            buttonReadFile = new Button();
            labelEraseType = new Label();
            comboBoxEraseType = new ComboBox();
            buttonEraseTape = new Button();
            buttonPartitionTools = new Button();
            labelPartitionStatus = new Label();
            buttonGetTapeStatus = new Button();
            buttonEjectTape = new Button();
            buttonRetensionTape = new Button();
            labelBufferSize = new Label();
            numericBufferSizeKiB = new NumericUpDown();
            buttonGetDriveInfo = new Button();
            buttonWriteFolderTarGz = new Button();
            buttonRestoreFolderTarGz = new Button();
            buttonArchiveFormatToggle = new Button();
            checkBoxArchiveAcl = new CheckBox();
            buttonEnableDriveCompression = new Button();
            buttonCheckDriveCompression = new Button();
            buttonCancelOperation = new Button();
            buttonTapeSpeedTest = new Button();
            labelMediaExchange = new Label();
            labelIoProgress = new Label();
            statusLabelElapsed = new ToolStripStatusLabel();
            labelTapePosition = new Label();
            labelTapeBlockSize = new Label();
            statusStripIo = new StatusStrip();
            statusLabelIo = new ToolStripStatusLabel();
            progressBarIo = new ToolStripProgressBar();
            textBoxLog = new TextBox();
            textBoxDiskFailures = new TextBox();
            labelDiskFailures = new Label();
            splitLogs = new SplitContainer();
            panel1 = new Panel();
            checkBoxButtonTapeSpeedTest = new CheckBox();
            buttonCreateVirtualTapes = new Button();
            panel3 = new Panel();
            labelTapeMode = new Label();
            comboBoxTapeMode = new ComboBox();
            buttonSelectVirtualTape = new Button();
            panel5 = new Panel();
            panelLoadedTapeInfo = new Panel();
            buttonRefreshLoadedTapeInfo = new Button();
            labelLoadedTapeInfo = new Label();
            panel6 = new Panel();
            ((System.ComponentModel.ISupportInitialize)numericDriveIndex).BeginInit();
            ((System.ComponentModel.ISupportInitialize)numericFileIndex).BeginInit();
            ((System.ComponentModel.ISupportInitialize)numericBufferSizeKiB).BeginInit();
            statusStripIo.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)splitLogs).BeginInit();
            splitLogs.Panel1.SuspendLayout();
            splitLogs.Panel2.SuspendLayout();
            splitLogs.SuspendLayout();
            panel1.SuspendLayout();
            panel3.SuspendLayout();
            panel5.SuspendLayout();
            panelLoadedTapeInfo.SuspendLayout();
            panel6.SuspendLayout();
            SuspendLayout();
            // 
            // labelDrive
            // 
            labelDrive.AutoSize = true;
            labelDrive.Location = new Point(11, 19);
            labelDrive.Margin = new Padding(4, 0, 4, 0);
            labelDrive.Name = "labelDrive";
            labelDrive.Size = new Size(142, 25);
            labelDrive.TabIndex = 0;
            labelDrive.Text = "テープドライブ番号:";
            // 
            // numericDriveIndex
            // 
            numericDriveIndex.Location = new Point(166, 16);
            numericDriveIndex.Margin = new Padding(4, 5, 4, 5);
            numericDriveIndex.Maximum = new decimal(new int[] { 99, 0, 0, 0 });
            numericDriveIndex.Name = "numericDriveIndex";
            numericDriveIndex.Size = new Size(64, 31);
            numericDriveIndex.TabIndex = 1;
            // 
            // labelFileIndex
            // 
            labelFileIndex.AutoSize = true;
            labelFileIndex.Location = new Point(17, 19);
            labelFileIndex.Margin = new Padding(4, 0, 4, 0);
            labelFileIndex.Name = "labelFileIndex";
            labelFileIndex.Size = new Size(110, 25);
            labelFileIndex.TabIndex = 2;
            labelFileIndex.Text = "ファイルIndex:";
            // 
            // numericFileIndex
            // 
            numericFileIndex.Location = new Point(146, 16);
            numericFileIndex.Margin = new Padding(4, 5, 4, 5);
            numericFileIndex.Maximum = new decimal(new int[] { 1000000, 0, 0, 0 });
            numericFileIndex.Name = "numericFileIndex";
            numericFileIndex.Size = new Size(57, 31);
            numericFileIndex.TabIndex = 3;
            // 
            // buttonMoveToStart
            // 
            buttonMoveToStart.Location = new Point(12, 114);
            buttonMoveToStart.Margin = new Padding(4, 5, 4, 5);
            buttonMoveToStart.Name = "buttonMoveToStart";
            buttonMoveToStart.Size = new Size(191, 45);
            buttonMoveToStart.TabIndex = 4;
            buttonMoveToStart.Text = "指定Index先頭へ移動";
            buttonMoveToStart.UseVisualStyleBackColor = true;
            buttonMoveToStart.Click += buttonMoveToStart_Click;
            // 
            // buttonMoveToEnd
            // 
            buttonMoveToEnd.Location = new Point(12, 60);
            buttonMoveToEnd.Margin = new Padding(4, 5, 4, 5);
            buttonMoveToEnd.Name = "buttonMoveToEnd";
            buttonMoveToEnd.Size = new Size(191, 45);
            buttonMoveToEnd.TabIndex = 5;
            buttonMoveToEnd.Text = "指定Index終端へ移動";
            buttonMoveToEnd.UseVisualStyleBackColor = true;
            buttonMoveToEnd.Click += buttonMoveToEnd_Click;
            // 
            // buttonWriteFile
            // 
            buttonWriteFile.Location = new Point(409, 9);
            buttonWriteFile.Margin = new Padding(4, 5, 4, 5);
            buttonWriteFile.Name = "buttonWriteFile";
            buttonWriteFile.Size = new Size(313, 45);
            buttonWriteFile.TabIndex = 6;
            buttonWriteFile.Text = "現在位置へファイル書き込み";
            buttonWriteFile.UseVisualStyleBackColor = true;
            buttonWriteFile.Click += buttonWriteFile_Click;
            // 
            // buttonReadFile
            // 
            buttonReadFile.Location = new Point(730, 9);
            buttonReadFile.Margin = new Padding(4, 5, 4, 5);
            buttonReadFile.Name = "buttonReadFile";
            buttonReadFile.Size = new Size(313, 45);
            buttonReadFile.TabIndex = 7;
            buttonReadFile.Text = "現在位置からファイル読み込み";
            buttonReadFile.UseVisualStyleBackColor = true;
            buttonReadFile.Click += buttonReadFile_Click;
            // 
            // labelEraseType
            // 
            labelEraseType.AutoSize = true;
            labelEraseType.Location = new Point(10, 12);
            labelEraseType.Margin = new Padding(4, 0, 4, 0);
            labelEraseType.Name = "labelEraseType";
            labelEraseType.Size = new Size(88, 25);
            labelEraseType.TabIndex = 8;
            labelEraseType.Text = "消去方式:";
            // 
            // comboBoxEraseType
            // 
            comboBoxEraseType.DropDownStyle = ComboBoxStyle.DropDownList;
            comboBoxEraseType.FormattingEnabled = true;
            comboBoxEraseType.Items.AddRange(new object[] { "ショート消去", "ロング消去" });
            comboBoxEraseType.Location = new Point(10, 39);
            comboBoxEraseType.Margin = new Padding(4, 5, 4, 5);
            comboBoxEraseType.Name = "comboBoxEraseType";
            comboBoxEraseType.Size = new Size(196, 33);
            comboBoxEraseType.TabIndex = 9;
            // 
            // buttonEraseTape
            // 
            buttonEraseTape.Location = new Point(10, 86);
            buttonEraseTape.Margin = new Padding(4, 5, 4, 5);
            buttonEraseTape.Name = "buttonEraseTape";
            buttonEraseTape.Size = new Size(196, 45);
            buttonEraseTape.TabIndex = 10;
            buttonEraseTape.Text = "テープ全体を消去";
            buttonEraseTape.UseVisualStyleBackColor = true;
            buttonEraseTape.Click += buttonEraseTape_Click;
            // 
            // buttonPartitionTools
            // 
            buttonPartitionTools.Location = new Point(10, 145);
            buttonPartitionTools.Name = "buttonPartitionTools";
            buttonPartitionTools.Size = new Size(196, 45);
            buttonPartitionTools.TabIndex = 11;
            buttonPartitionTools.Text = "パーティション操作";
            buttonPartitionTools.UseVisualStyleBackColor = true;
            buttonPartitionTools.Click += buttonPartitionTools_Click;
            // 
            // labelPartitionStatus
            // 
            labelPartitionStatus.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            labelPartitionStatus.AutoEllipsis = true;
            labelPartitionStatus.BorderStyle = BorderStyle.FixedSingle;
            labelPartitionStatus.Location = new Point(15, 799);
            labelPartitionStatus.Name = "labelPartitionStatus";
            labelPartitionStatus.Size = new Size(1529, 44);
            labelPartitionStatus.TabIndex = 41;
            labelPartitionStatus.Text = "パーティション: 未取得";
            labelPartitionStatus.TextAlign = ContentAlignment.MiddleLeft;
            // 
            // buttonGetTapeStatus
            // 
            buttonGetTapeStatus.Location = new Point(417, 9);
            buttonGetTapeStatus.Margin = new Padding(4, 5, 4, 5);
            buttonGetTapeStatus.Name = "buttonGetTapeStatus";
            buttonGetTapeStatus.Size = new Size(146, 45);
            buttonGetTapeStatus.TabIndex = 11;
            buttonGetTapeStatus.Text = "テープ状態を取得";
            buttonGetTapeStatus.UseVisualStyleBackColor = true;
            buttonGetTapeStatus.Click += buttonGetTapeStatus_Click;
            // 
            // buttonEjectTape
            // 
            buttonEjectTape.Location = new Point(576, 9);
            buttonEjectTape.Margin = new Padding(4, 5, 4, 5);
            buttonEjectTape.Name = "buttonEjectTape";
            buttonEjectTape.Size = new Size(139, 45);
            buttonEjectTape.TabIndex = 24;
            buttonEjectTape.Text = "テープをイジェクト";
            buttonEjectTape.UseVisualStyleBackColor = true;
            buttonEjectTape.Click += buttonEjectTape_Click;
            // 
            // buttonRetensionTape
            // 
            buttonRetensionTape.Location = new Point(728, 9);
            buttonRetensionTape.Margin = new Padding(4, 5, 4, 5);
            buttonRetensionTape.Name = "buttonRetensionTape";
            buttonRetensionTape.Size = new Size(175, 45);
            buttonRetensionTape.TabIndex = 25;
            buttonRetensionTape.Text = "テープをリテンション";
            buttonRetensionTape.UseVisualStyleBackColor = true;
            buttonRetensionTape.Click += buttonRetensionTape_Click;
            // 
            // labelBufferSize
            // 
            labelBufferSize.AutoSize = true;
            labelBufferSize.Location = new Point(226, 22);
            labelBufferSize.Margin = new Padding(4, 0, 4, 0);
            labelBufferSize.Name = "labelBufferSize";
            labelBufferSize.Size = new Size(146, 25);
            labelBufferSize.TabIndex = 26;
            labelBufferSize.Text = "バッファサイズ (KiB):";
            // 
            // numericBufferSizeKiB
            // 
            numericBufferSizeKiB.Location = new Point(284, 52);
            numericBufferSizeKiB.Margin = new Padding(4, 5, 4, 5);
            numericBufferSizeKiB.Maximum = new decimal(new int[] { 16384, 0, 0, 0 });
            numericBufferSizeKiB.Minimum = new decimal(new int[] { 1, 0, 0, 0 });
            numericBufferSizeKiB.Name = "numericBufferSizeKiB";
            numericBufferSizeKiB.Size = new Size(78, 31);
            numericBufferSizeKiB.TabIndex = 27;
            numericBufferSizeKiB.Value = new decimal(new int[] { 64, 0, 0, 0 });
            // 
            // buttonGetDriveInfo
            // 
            buttonGetDriveInfo.Location = new Point(243, 9);
            buttonGetDriveInfo.Margin = new Padding(4, 5, 4, 5);
            buttonGetDriveInfo.Name = "buttonGetDriveInfo";
            buttonGetDriveInfo.Size = new Size(161, 45);
            buttonGetDriveInfo.TabIndex = 16;
            buttonGetDriveInfo.Text = "ドライブ情報を取得";
            buttonGetDriveInfo.UseVisualStyleBackColor = true;
            buttonGetDriveInfo.Click += buttonGetDriveInfo_Click;
            // 
            // buttonWriteFolderTarGz
            // 
            buttonWriteFolderTarGz.Location = new Point(409, 64);
            buttonWriteFolderTarGz.Margin = new Padding(4, 5, 4, 5);
            buttonWriteFolderTarGz.Name = "buttonWriteFolderTarGz";
            buttonWriteFolderTarGz.Size = new Size(313, 89);
            buttonWriteFolderTarGz.TabIndex = 18;
            buttonWriteFolderTarGz.Text = "フォルダをtarアーカイブ化つつ\r\nストリームで現在位置へ保存";
            buttonWriteFolderTarGz.UseVisualStyleBackColor = true;
            buttonWriteFolderTarGz.Click += buttonWriteFolderTarGz_Click;
            // 
            // buttonRestoreFolderTarGz
            // 
            buttonRestoreFolderTarGz.Location = new Point(730, 64);
            buttonRestoreFolderTarGz.Margin = new Padding(4, 5, 4, 5);
            buttonRestoreFolderTarGz.Name = "buttonRestoreFolderTarGz";
            buttonRestoreFolderTarGz.Size = new Size(313, 89);
            buttonRestoreFolderTarGz.TabIndex = 19;
            buttonRestoreFolderTarGz.Text = "現在位置からtarアーカイブを読み出して\r\nフォルダとして復元";
            buttonRestoreFolderTarGz.UseVisualStyleBackColor = true;
            buttonRestoreFolderTarGz.Click += buttonRestoreFolderTarGz_Click;
            // 
            // buttonArchiveFormatToggle
            // 
            buttonArchiveFormatToggle.Location = new Point(409, 163);
            buttonArchiveFormatToggle.Margin = new Padding(4, 5, 4, 5);
            buttonArchiveFormatToggle.Name = "buttonArchiveFormatToggle";
            buttonArchiveFormatToggle.Size = new Size(229, 45);
            buttonArchiveFormatToggle.TabIndex = 20;
            buttonArchiveFormatToggle.Text = "アーカイブ形式";
            buttonArchiveFormatToggle.UseVisualStyleBackColor = true;
            buttonArchiveFormatToggle.Click += buttonArchiveFormatToggle_Click;
            // 
            // checkBoxArchiveAcl
            // 
            checkBoxArchiveAcl.AutoSize = true;
            checkBoxArchiveAcl.Location = new Point(17, 172);
            checkBoxArchiveAcl.Name = "checkBoxArchiveAcl";
            checkBoxArchiveAcl.Size = new Size(213, 29);
            checkBoxArchiveAcl.TabIndex = 46;
            checkBoxArchiveAcl.Text = "フォルダ ACL 保存・復元";
            checkBoxArchiveAcl.UseVisualStyleBackColor = true;
            // 
            // buttonEnableDriveCompression
            // 
            buttonEnableDriveCompression.Location = new Point(646, 162);
            buttonEnableDriveCompression.Margin = new Padding(4, 5, 4, 5);
            buttonEnableDriveCompression.Name = "buttonEnableDriveCompression";
            buttonEnableDriveCompression.Size = new Size(203, 45);
            buttonEnableDriveCompression.TabIndex = 21;
            buttonEnableDriveCompression.Text = "ドライブ圧縮を有効化";
            buttonEnableDriveCompression.UseVisualStyleBackColor = true;
            buttonEnableDriveCompression.Click += buttonEnableDriveCompression_Click;
            // 
            // buttonCheckDriveCompression
            // 
            buttonCheckDriveCompression.Location = new Point(857, 162);
            buttonCheckDriveCompression.Margin = new Padding(4, 5, 4, 5);
            buttonCheckDriveCompression.Name = "buttonCheckDriveCompression";
            buttonCheckDriveCompression.Size = new Size(222, 45);
            buttonCheckDriveCompression.TabIndex = 22;
            buttonCheckDriveCompression.Text = "ドライブ圧縮状態を確認";
            buttonCheckDriveCompression.UseVisualStyleBackColor = true;
            buttonCheckDriveCompression.Click += buttonCheckDriveCompression_Click;
            // 
            // buttonCancelOperation
            // 
            buttonCancelOperation.Enabled = false;
            buttonCancelOperation.Location = new Point(907, 9);
            buttonCancelOperation.Margin = new Padding(4, 5, 4, 5);
            buttonCancelOperation.Name = "buttonCancelOperation";
            buttonCancelOperation.Size = new Size(119, 45);
            buttonCancelOperation.TabIndex = 23;
            buttonCancelOperation.Text = "キャンセル";
            buttonCancelOperation.UseVisualStyleBackColor = true;
            buttonCancelOperation.Click += buttonCancelOperation_Click;
            // 
            // buttonTapeSpeedTest
            // 
            buttonTapeSpeedTest.Enabled = false;
            buttonTapeSpeedTest.Location = new Point(220, 86);
            buttonTapeSpeedTest.Name = "buttonTapeSpeedTest";
            buttonTapeSpeedTest.Size = new Size(170, 104);
            buttonTapeSpeedTest.TabIndex = 42;
            buttonTapeSpeedTest.Text = "破壊式4 GiB\r\n書き込み・読込テスト";
            buttonTapeSpeedTest.UseVisualStyleBackColor = true;
            buttonTapeSpeedTest.Click += buttonTapeSpeedTest_Click;
            // 
            // labelMediaExchange
            // 
            labelMediaExchange.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            labelMediaExchange.AutoEllipsis = true;
            labelMediaExchange.Location = new Point(13, 443);
            labelMediaExchange.Margin = new Padding(4, 0, 4, 0);
            labelMediaExchange.Name = "labelMediaExchange";
            labelMediaExchange.Size = new Size(1537, 25);
            labelMediaExchange.TabIndex = 40;
            labelMediaExchange.Text = "メディア交換: 待機中";
            // 
            // labelIoProgress
            // 
            labelIoProgress.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            labelIoProgress.AutoEllipsis = true;
            labelIoProgress.Location = new Point(13, 403);
            labelIoProgress.Margin = new Padding(4, 0, 4, 0);
            labelIoProgress.Name = "labelIoProgress";
            labelIoProgress.Size = new Size(1537, 25);
            labelIoProgress.TabIndex = 35;
            labelIoProgress.Text = "入出力進捗: 待機中";
            // 
            // statusLabelElapsed
            // 
            statusLabelElapsed.Name = "statusLabelElapsed";
            statusLabelElapsed.Size = new Size(161, 25);
            statusLabelElapsed.Text = "経過時間: 00:00:00";
            // 
            // labelTapePosition
            // 
            labelTapePosition.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            labelTapePosition.AutoEllipsis = true;
            labelTapePosition.BorderStyle = BorderStyle.FixedSingle;
            labelTapePosition.Location = new Point(15, 843);
            labelTapePosition.Margin = new Padding(4, 0, 4, 0);
            labelTapePosition.Name = "labelTapePosition";
            labelTapePosition.Size = new Size(1529, 44);
            labelTapePosition.TabIndex = 38;
            labelTapePosition.Text = "現在テープ位置: 未取得";
            labelTapePosition.TextAlign = ContentAlignment.MiddleLeft;
            // 
            // labelTapeBlockSize
            // 
            labelTapeBlockSize.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            labelTapeBlockSize.AutoEllipsis = true;
            labelTapeBlockSize.BorderStyle = BorderStyle.FixedSingle;
            labelTapeBlockSize.Location = new Point(15, 887);
            labelTapeBlockSize.Margin = new Padding(4, 0, 4, 0);
            labelTapeBlockSize.Name = "labelTapeBlockSize";
            labelTapeBlockSize.Size = new Size(1529, 44);
            labelTapeBlockSize.TabIndex = 39;
            labelTapeBlockSize.Text = "現在ブロックサイズ: 未取得";
            labelTapeBlockSize.TextAlign = ContentAlignment.MiddleLeft;
            // 
            // statusStripIo
            // 
            statusStripIo.ImageScalingSize = new Size(24, 24);
            statusStripIo.Items.AddRange(new ToolStripItem[] { statusLabelIo, statusLabelElapsed, progressBarIo });
            statusStripIo.Location = new Point(0, 968);
            statusStripIo.Name = "statusStripIo";
            statusStripIo.Size = new Size(1562, 32);
            statusStripIo.SizingGrip = false;
            statusStripIo.TabIndex = 0;
            // 
            // statusLabelIo
            // 
            statusLabelIo.Name = "statusLabelIo";
            statusLabelIo.Size = new Size(1386, 25);
            statusLabelIo.Spring = true;
            statusLabelIo.Text = "テープ入出力: 待機中";
            statusLabelIo.TextAlign = ContentAlignment.MiddleLeft;
            // 
            // progressBarIo
            // 
            progressBarIo.AutoSize = false;
            progressBarIo.MarqueeAnimationSpeed = 30;
            progressBarIo.Name = "progressBarIo";
            progressBarIo.Size = new Size(250, 24);
            progressBarIo.Visible = false;
            // 
            // textBoxLog
            // 
            textBoxLog.Dock = DockStyle.Fill;
            textBoxLog.Location = new Point(0, 0);
            textBoxLog.Multiline = true;
            textBoxLog.Name = "textBoxLog";
            textBoxLog.ReadOnly = true;
            textBoxLog.ScrollBars = ScrollBars.Both;
            textBoxLog.Size = new Size(761, 310);
            textBoxLog.TabIndex = 28;
            textBoxLog.WordWrap = false;
            // 
            // textBoxDiskFailures
            // 
            textBoxDiskFailures.Dock = DockStyle.Fill;
            textBoxDiskFailures.Location = new Point(0, 25);
            textBoxDiskFailures.Multiline = true;
            textBoxDiskFailures.Name = "textBoxDiskFailures";
            textBoxDiskFailures.ReadOnly = true;
            textBoxDiskFailures.ScrollBars = ScrollBars.Both;
            textBoxDiskFailures.Size = new Size(772, 285);
            textBoxDiskFailures.TabIndex = 0;
            textBoxDiskFailures.WordWrap = false;
            // 
            // labelDiskFailures
            // 
            labelDiskFailures.Dock = DockStyle.Top;
            labelDiskFailures.Location = new Point(0, 0);
            labelDiskFailures.Name = "labelDiskFailures";
            labelDiskFailures.Size = new Size(772, 25);
            labelDiskFailures.TabIndex = 1;
            labelDiskFailures.Text = "ディスク入出力の失敗 (実行中のみ保持)";
            // 
            // splitLogs
            // 
            splitLogs.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            splitLogs.Location = new Point(13, 475);
            splitLogs.Name = "splitLogs";
            // 
            // splitLogs.Panel1
            // 
            splitLogs.Panel1.Controls.Add(textBoxLog);
            // 
            // splitLogs.Panel2
            // 
            splitLogs.Panel2.Controls.Add(textBoxDiskFailures);
            splitLogs.Panel2.Controls.Add(labelDiskFailures);
            splitLogs.Size = new Size(1537, 310);
            splitLogs.SplitterDistance = 761;
            splitLogs.TabIndex = 42;
            // 
            // panel1
            // 
            panel1.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            panel1.BorderStyle = BorderStyle.FixedSingle;
            panel1.Controls.Add(checkBoxButtonTapeSpeedTest);
            panel1.Controls.Add(buttonEraseTape);
            panel1.Controls.Add(buttonPartitionTools);
            panel1.Controls.Add(buttonTapeSpeedTest);
            panel1.Controls.Add(labelEraseType);
            panel1.Controls.Add(comboBoxEraseType);
            panel1.Location = new Point(1111, 161);
            panel1.Name = "panel1";
            panel1.Size = new Size(439, 220);
            panel1.TabIndex = 29;
            // 
            // checkBoxButtonTapeSpeedTest
            // 
            checkBoxButtonTapeSpeedTest.AutoSize = true;
            checkBoxButtonTapeSpeedTest.Location = new Point(225, 51);
            checkBoxButtonTapeSpeedTest.Name = "checkBoxButtonTapeSpeedTest";
            checkBoxButtonTapeSpeedTest.Size = new Size(169, 29);
            checkBoxButtonTapeSpeedTest.TabIndex = 47;
            checkBoxButtonTapeSpeedTest.Text = "デバイス性能テスト";
            checkBoxButtonTapeSpeedTest.UseVisualStyleBackColor = true;
            checkBoxButtonTapeSpeedTest.CheckedChanged += checkBoxButtonTapeSpeedTest_CheckedChanged;
            // 
            // buttonCreateVirtualTapes
            // 
            buttonCreateVirtualTapes.Location = new Point(291, 9);
            buttonCreateVirtualTapes.Name = "buttonCreateVirtualTapes";
            buttonCreateVirtualTapes.Size = new Size(170, 45);
            buttonCreateVirtualTapes.TabIndex = 43;
            buttonCreateVirtualTapes.Text = "模擬媒体一括作成";
            buttonCreateVirtualTapes.UseVisualStyleBackColor = true;
            buttonCreateVirtualTapes.Click += CreateVirtualTapes;
            // 
            // panel3
            // 
            panel3.BorderStyle = BorderStyle.FixedSingle;
            panel3.Controls.Add(labelFileIndex);
            panel3.Controls.Add(numericFileIndex);
            panel3.Controls.Add(buttonMoveToStart);
            panel3.Controls.Add(buttonMoveToEnd);
            panel3.Controls.Add(buttonWriteFile);
            panel3.Controls.Add(numericBufferSizeKiB);
            panel3.Controls.Add(labelBufferSize);
            panel3.Controls.Add(buttonCheckDriveCompression);
            panel3.Controls.Add(buttonReadFile);
            panel3.Controls.Add(buttonEnableDriveCompression);
            panel3.Controls.Add(buttonWriteFolderTarGz);
            panel3.Controls.Add(buttonArchiveFormatToggle);
            panel3.Controls.Add(checkBoxArchiveAcl);
            panel3.Controls.Add(buttonRestoreFolderTarGz);
            panel3.Location = new Point(12, 161);
            panel3.Name = "panel3";
            panel3.Size = new Size(1090, 220);
            panel3.TabIndex = 31;
            // 
            // labelTapeMode
            // 
            labelTapeMode.AutoSize = true;
            labelTapeMode.Location = new Point(12, 18);
            labelTapeMode.Name = "labelTapeMode";
            labelTapeMode.Size = new Size(63, 25);
            labelTapeMode.TabIndex = 43;
            labelTapeMode.Text = "ドライブ";
            // 
            // comboBoxTapeMode
            // 
            comboBoxTapeMode.DropDownStyle = ComboBoxStyle.DropDownList;
            comboBoxTapeMode.Items.AddRange(new object[] { "物理", "模擬" });
            comboBoxTapeMode.Location = new Point(77, 14);
            comboBoxTapeMode.Name = "comboBoxTapeMode";
            comboBoxTapeMode.Size = new Size(100, 33);
            comboBoxTapeMode.TabIndex = 44;
            comboBoxTapeMode.SelectedIndexChanged += TapeModeChanged;
            // 
            // buttonSelectVirtualTape
            // 
            buttonSelectVirtualTape.Location = new Point(185, 8);
            buttonSelectVirtualTape.Name = "buttonSelectVirtualTape";
            buttonSelectVirtualTape.Size = new Size(100, 45);
            buttonSelectVirtualTape.TabIndex = 45;
            buttonSelectVirtualTape.Text = "媒体選択";
            buttonSelectVirtualTape.UseVisualStyleBackColor = true;
            buttonSelectVirtualTape.Click += SelectVirtualTape;
            // 
            // panel5
            // 
            panel5.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            panel5.BorderStyle = BorderStyle.FixedSingle;
            panel5.Controls.Add(buttonEjectTape);
            panel5.Controls.Add(labelDrive);
            panel5.Controls.Add(buttonRetensionTape);
            panel5.Controls.Add(numericDriveIndex);
            panel5.Controls.Add(buttonGetTapeStatus);
            panel5.Controls.Add(buttonGetDriveInfo);
            panel5.Controls.Add(buttonCancelOperation);
            panel5.Location = new Point(505, 12);
            panel5.Name = "panel5";
            panel5.Size = new Size(1044, 61);
            panel5.TabIndex = 34;
            // 
            // panelLoadedTapeInfo
            // 
            panelLoadedTapeInfo.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            panelLoadedTapeInfo.BorderStyle = BorderStyle.FixedSingle;
            panelLoadedTapeInfo.Controls.Add(buttonRefreshLoadedTapeInfo);
            panelLoadedTapeInfo.Controls.Add(labelLoadedTapeInfo);
            panelLoadedTapeInfo.Location = new Point(11, 79);
            panelLoadedTapeInfo.Name = "panelLoadedTapeInfo";
            panelLoadedTapeInfo.Size = new Size(1538, 70);
            panelLoadedTapeInfo.TabIndex = 44;
            // 
            // buttonRefreshLoadedTapeInfo
            // 
            buttonRefreshLoadedTapeInfo.Location = new Point(5, 5);
            buttonRefreshLoadedTapeInfo.Name = "buttonRefreshLoadedTapeInfo";
            buttonRefreshLoadedTapeInfo.Size = new Size(170, 60);
            buttonRefreshLoadedTapeInfo.TabIndex = 0;
            buttonRefreshLoadedTapeInfo.Text = "指定Indexを確認";
            buttonRefreshLoadedTapeInfo.UseVisualStyleBackColor = true;
            buttonRefreshLoadedTapeInfo.Click += RefreshLoadedTapeInfo;
            // 
            // labelLoadedTapeInfo
            // 
            labelLoadedTapeInfo.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            labelLoadedTapeInfo.AutoEllipsis = true;
            labelLoadedTapeInfo.Location = new Point(185, 5);
            labelLoadedTapeInfo.Name = "labelLoadedTapeInfo";
            labelLoadedTapeInfo.Size = new Size(1343, 60);
            labelLoadedTapeInfo.TabIndex = 1;
            labelLoadedTapeInfo.Text = "セット中のテープ情報: 未確認。指定Indexを確認してください";
            labelLoadedTapeInfo.TextAlign = ContentAlignment.MiddleLeft;
            // 
            // panel6
            // 
            panel6.BorderStyle = BorderStyle.FixedSingle;
            panel6.Controls.Add(buttonCreateVirtualTapes);
            panel6.Controls.Add(buttonSelectVirtualTape);
            panel6.Controls.Add(comboBoxTapeMode);
            panel6.Controls.Add(labelTapeMode);
            panel6.Location = new Point(13, 12);
            panel6.Name = "panel6";
            panel6.Size = new Size(486, 61);
            panel6.TabIndex = 45;
            // 
            // Form1
            // 
            AutoScaleDimensions = new SizeF(10F, 25F);
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(1562, 1000);
            Controls.Add(labelTapeBlockSize);
            Controls.Add(labelPartitionStatus);
            Controls.Add(labelTapePosition);
            Controls.Add(statusStripIo);
            Controls.Add(panel6);
            Controls.Add(panelLoadedTapeInfo);
            Controls.Add(panel5);
            Controls.Add(panel3);
            Controls.Add(panel1);
            Controls.Add(labelMediaExchange);
            Controls.Add(labelIoProgress);
            Controls.Add(splitLogs);
            Margin = new Padding(4, 5, 4, 5);
            MinimumSize = new Size(1130, 900);
            Name = "Form1";
            Text = "シンプルテープドライブユーティリティ";
            ((System.ComponentModel.ISupportInitialize)numericDriveIndex).EndInit();
            ((System.ComponentModel.ISupportInitialize)numericFileIndex).EndInit();
            ((System.ComponentModel.ISupportInitialize)numericBufferSizeKiB).EndInit();
            statusStripIo.ResumeLayout(false);
            statusStripIo.PerformLayout();
            splitLogs.Panel1.ResumeLayout(false);
            splitLogs.Panel1.PerformLayout();
            splitLogs.Panel2.ResumeLayout(false);
            splitLogs.Panel2.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)splitLogs).EndInit();
            splitLogs.ResumeLayout(false);
            panel1.ResumeLayout(false);
            panel1.PerformLayout();
            panel3.ResumeLayout(false);
            panel3.PerformLayout();
            panel5.ResumeLayout(false);
            panel5.PerformLayout();
            panelLoadedTapeInfo.ResumeLayout(false);
            panel6.ResumeLayout(false);
            panel6.PerformLayout();
            ResumeLayout(false);
            PerformLayout();
        }

        #endregion

        /// <summary>「テープドライブ番号:」ラベル。</summary>
        private Label labelDrive;
        /// <summary>操作対象のテープドライブ番号(\\.\TAPEn の n、0～99)。</summary>
        private NumericUpDown numericDriveIndex;
        /// <summary>「ファイルIndex:」ラベル。</summary>
        private Label labelFileIndex;
        /// <summary>操作対象のファイル Index(先頭からの FileMark 区切り番号)。位置移動やアーカイブ書き込み中断時の復旧位置に使用。</summary>
        private NumericUpDown numericFileIndex;
        /// <summary>「指定Index先頭へ移動」ボタン。</summary>
        private Button buttonMoveToStart;
        /// <summary>「指定Index終端へ移動」ボタン。</summary>
        private Button buttonMoveToEnd;
        /// <summary>「現在位置へファイル書き込み」ボタン。</summary>
        private Button buttonWriteFile;
        /// <summary>「現在位置からファイル読み込み」ボタン。</summary>
        private Button buttonReadFile;
        /// <summary>「消去方式:」ラベル。</summary>
        private Label labelEraseType;
        /// <summary>消去方式の選択(0=ショート消去, 1=ロング消去)。</summary>
        private ComboBox comboBoxEraseType;
        /// <summary>「テープ全体を消去」ボタン。</summary>
        private Button buttonEraseTape;
        /// <summary>パーティション情報の取得と移動を行うボタン。</summary>
        private Button buttonPartitionTools;
        /// <summary>4 GiBをテープへ書き込み、巻き戻して読み戻し検証するボタン。</summary>
        private Button buttonTapeSpeedTest;
        /// <summary>現在の媒体のパーティション情報。</summary>
        private Label labelPartitionStatus;
        /// <summary>「テープ状態を取得」ボタン。</summary>
        private Button buttonGetTapeStatus;
        /// <summary>「テープをイジェクト」ボタン。</summary>
        private Button buttonEjectTape;
        /// <summary>「テープをリテンション」ボタン。</summary>
        private Button buttonRetensionTape;
        /// <summary>バッファサイズのラベル。</summary>
        private Label labelBufferSize;
        /// <summary>テープ入出力バッファサイズ (KiB)。</summary>
        private NumericUpDown numericBufferSizeKiB;
        /// <summary>「ドライブ情報を取得」ボタン。</summary>
        private Button buttonGetDriveInfo;
        /// <summary>「フォルダをアーカイブ化して現在位置へ保存」ボタン。</summary>
        private Button buttonWriteFolderTarGz;
        /// <summary>「現在位置からアーカイブを読み出してフォルダ復元」ボタン。</summary>
        private Button buttonRestoreFolderTarGz;
        /// <summary>アーカイブ形式(tar.gz / tar)の切り替えボタン。表示文字列は選択中の形式に応じて更新される。</summary>
        private Button buttonArchiveFormatToggle;
        private CheckBox checkBoxArchiveAcl;
        /// <summary>「ドライブ圧縮を有効化」ボタン。</summary>
        private Button buttonEnableDriveCompression;
        /// <summary>「ドライブ圧縮状態を確認」ボタン。</summary>
        private Button buttonCheckDriveCompression;
        /// <summary>「キャンセル」ボタン。キャンセル可能な操作の実行中のみ有効。</summary>
        private Button buttonCancelOperation;
        /// <summary>実行中の操作におけるメディア交換対応状態を表示するラベル。</summary>
        private Label labelMediaExchange;
        /// <summary>現在のテープ入出力状態を表示するラベル。</summary>
        private Label labelIoProgress;
        /// <summary>現在のテープパーティションとブロック位置を表示するラベル。</summary>
        private Label labelTapePosition;
        /// <summary>現在のテープブロックサイズを表示するラベル。</summary>
        private Label labelTapeBlockSize;
        private StatusStrip statusStripIo;
        private ToolStripStatusLabel statusLabelIo;
        /// <summary>テープ入出力の経過時間を表示するステータス項目。</summary>
        private ToolStripStatusLabel statusLabelElapsed;
        /// <summary>テープ入出力の進捗を表示するステータスバー上のプログレスバー。</summary>
        private ToolStripProgressBar progressBarIo;
        /// <summary>操作・結果・進捗を表示する読み取り専用のログ欄。</summary>
        private TextBox textBoxLog;
        private TextBox textBoxDiskFailures;
        private Label labelDiskFailures;
        private SplitContainer splitLogs;
        private Panel panel1;
        private Panel panel3;
        private Panel panel5;
        private Panel panelLoadedTapeInfo;
        private Button buttonRefreshLoadedTapeInfo;
        private Label labelLoadedTapeInfo;
        private Label labelTapeMode;
        private ComboBox comboBoxTapeMode;
        private Button buttonSelectVirtualTape;
        private Button buttonCreateVirtualTapes;
        private Panel panel6;
        private CheckBox checkBoxButtonTapeSpeedTest;
    }
}
