namespace SasahasoftTapeTestTool
{
    partial class VirtualTapeBatchForm
    {
        private System.ComponentModel.IContainer components = null;

        /// <inheritdoc />
        protected override void Dispose(bool disposing)
        {
            if (disposing) components?.Dispose();
            base.Dispose(disposing);
        }

        private void InitializeComponent()
        {
            labelPrefix = new Label();
            textPrefix = new TextBox();
            labelCapacity = new Label();
            numericCapacity = new NumericUpDown();
            labelCount = new Label();
            numericCount = new NumericUpDown();
            labelDirectory = new Label();
            textDirectory = new TextBox();
            buttonBrowse = new Button();
            labelFormat = new Label();
            labelStatus = new Label();
            buttonCreate = new Button();
            buttonClose = new Button();
            ((System.ComponentModel.ISupportInitialize)numericCapacity).BeginInit();
            ((System.ComponentModel.ISupportInitialize)numericCount).BeginInit();
            SuspendLayout();
            labelPrefix.AutoSize = true;
            labelPrefix.Location = new Point(20, 23);
            labelPrefix.Name = "labelPrefix";
            labelPrefix.TabIndex = 0;
            labelPrefix.Text = "プリフィックス:";
            textPrefix.Location = new Point(180, 20);
            textPrefix.Name = "textPrefix";
            textPrefix.Size = new Size(280, 31);
            textPrefix.TabIndex = 1;
            textPrefix.Text = "tape_";
            labelCapacity.AutoSize = true;
            labelCapacity.Location = new Point(20, 68);
            labelCapacity.Name = "labelCapacity";
            labelCapacity.TabIndex = 2;
            labelCapacity.Text = "容量 (GiB):";
            numericCapacity.Location = new Point(180, 65);
            numericCapacity.Name = "numericCapacity";
            numericCapacity.Minimum = 1;
            numericCapacity.Maximum = 1048576;
            numericCapacity.Value = 8;
            numericCapacity.Size = new Size(140, 31);
            numericCapacity.TabIndex = 3;
            labelCount.AutoSize = true;
            labelCount.Location = new Point(20, 113);
            labelCount.Name = "labelCount";
            labelCount.TabIndex = 4;
            labelCount.Text = "作成本数:";
            numericCount.Location = new Point(180, 110);
            numericCount.Name = "numericCount";
            numericCount.Minimum = 1;
            numericCount.Maximum = 10000;
            numericCount.Value = 1;
            numericCount.Size = new Size(140, 31);
            numericCount.TabIndex = 5;
            labelDirectory.AutoSize = true;
            labelDirectory.Location = new Point(20, 158);
            labelDirectory.Name = "labelDirectory";
            labelDirectory.TabIndex = 6;
            labelDirectory.Text = "保存フォルダ:";
            textDirectory.Location = new Point(20, 188);
            textDirectory.Name = "textDirectory";
            textDirectory.Size = new Size(380, 31);
            textDirectory.TabIndex = 7;
            buttonBrowse.Location = new Point(410, 184);
            buttonBrowse.Name = "buttonBrowse";
            buttonBrowse.Size = new Size(100, 38);
            buttonBrowse.TabIndex = 8;
            buttonBrowse.Text = "参照...";
            buttonBrowse.Click += buttonBrowse_Click;
            labelFormat.AutoSize = true;
            labelFormat.Location = new Point(20, 235);
            labelFormat.Name = "labelFormat";
            labelFormat.TabIndex = 9;
            labelFormat.Text = "例: tape_001.sttape（連番は1から、最低3桁）";
            labelStatus.AutoSize = true;
            labelStatus.Location = new Point(20, 273);
            labelStatus.Name = "labelStatus";
            labelStatus.TabIndex = 10;
            labelStatus.Text = "待機中";
            buttonCreate.Location = new Point(235, 315);
            buttonCreate.Name = "buttonCreate";
            buttonCreate.Size = new Size(125, 45);
            buttonCreate.TabIndex = 11;
            buttonCreate.Text = "作成";
            buttonCreate.Click += buttonCreate_Click;
            buttonClose.Location = new Point(375, 315);
            buttonClose.Name = "buttonClose";
            buttonClose.Size = new Size(125, 45);
            buttonClose.TabIndex = 12;
            buttonClose.Text = "閉じる";
            buttonClose.Click += buttonClose_Click;
            AcceptButton = buttonCreate;
            AutoScaleDimensions = new SizeF(10F, 25F);
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(530, 380);
            Controls.Add(labelPrefix);
            Controls.Add(textPrefix);
            Controls.Add(labelCapacity);
            Controls.Add(numericCapacity);
            Controls.Add(labelCount);
            Controls.Add(numericCount);
            Controls.Add(labelDirectory);
            Controls.Add(textDirectory);
            Controls.Add(buttonBrowse);
            Controls.Add(labelFormat);
            Controls.Add(labelStatus);
            Controls.Add(buttonCreate);
            Controls.Add(buttonClose);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            Name = "VirtualTapeBatchForm";
            StartPosition = FormStartPosition.CenterParent;
            Text = "模擬媒体の一括作成";
            ((System.ComponentModel.ISupportInitialize)numericCapacity).EndInit();
            ((System.ComponentModel.ISupportInitialize)numericCount).EndInit();
            ResumeLayout(false);
            PerformLayout();
        }

        private Label labelPrefix;
        private TextBox textPrefix;
        private Label labelCapacity;
        private NumericUpDown numericCapacity;
        private Label labelCount;
        private NumericUpDown numericCount;
        private Label labelDirectory;
        private TextBox textDirectory;
        private Button buttonBrowse;
        private Label labelFormat;
        private Label labelStatus;
        private Button buttonCreate;
        private Button buttonClose;
    }
}
