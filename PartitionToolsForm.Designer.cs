namespace SasahasoftTapeTestTool
{
    partial class PartitionToolsForm
    {
        private System.ComponentModel.IContainer components = null;

        /// <inheritdoc />
        protected override void Dispose(bool disposing)
        {
            if (disposing) components?.Dispose();
            base.Dispose(disposing);
        }

        /// <summary>デザイナーで管理するコントロールを初期化する。</summary>
        private void InitializeComponent()
        {
            labelPartitionNumber = new Label();
            numericPartitionNumber = new NumericUpDown();
            buttonMove = new Button();
            buttonRefresh = new Button();
            labelPartitionSize = new Label();
            numericPartitionSizeMb = new NumericUpDown();
            buttonCreate = new Button();
            buttonRemove = new Button();
            buttonScsi = new Button();
            buttonClose = new Button();
            ((System.ComponentModel.ISupportInitialize)numericPartitionNumber).BeginInit();
            ((System.ComponentModel.ISupportInitialize)numericPartitionSizeMb).BeginInit();
            SuspendLayout();
            labelPartitionNumber.AutoSize = true;
            labelPartitionNumber.Location = new Point(15, 15);
            labelPartitionNumber.Name = "labelPartitionNumber";
            labelPartitionNumber.Text = "パーティション番号 (1から、現在の媒体内):";
            numericPartitionNumber.Location = new Point(20, 50);
            numericPartitionNumber.Maximum = 65535;
            numericPartitionNumber.Minimum = 1;
            numericPartitionNumber.Name = "numericPartitionNumber";
            numericPartitionNumber.Size = new Size(120, 31);
            numericPartitionNumber.TabIndex = 0;
            numericPartitionNumber.Value = 1;
            buttonMove.DialogResult = DialogResult.OK;
            buttonMove.Location = new Point(155, 45);
            buttonMove.Name = "buttonMove";
            buttonMove.Size = new Size(225, 42);
            buttonMove.TabIndex = 1;
            buttonMove.Text = "指定番号の先頭へ移動";
            buttonMove.UseVisualStyleBackColor = true;
            buttonRefresh.DialogResult = DialogResult.Retry;
            buttonRefresh.Location = new Point(20, 100);
            buttonRefresh.Name = "buttonRefresh";
            buttonRefresh.Size = new Size(160, 42);
            buttonRefresh.TabIndex = 2;
            buttonRefresh.Text = "情報を取得";
            buttonRefresh.UseVisualStyleBackColor = true;
            labelPartitionSize.AutoSize = true;
            labelPartitionSize.Location = new Point(15, 160);
            labelPartitionSize.Name = "labelPartitionSize";
            labelPartitionSize.Text = "パーティション作成（2領域） 指定サイズ (MB):";
            numericPartitionSizeMb.Location = new Point(20, 195);
            numericPartitionSizeMb.Maximum = 1048576;
            numericPartitionSizeMb.Minimum = 1;
            numericPartitionSizeMb.Name = "numericPartitionSizeMb";
            numericPartitionSizeMb.Size = new Size(160, 31);
            numericPartitionSizeMb.TabIndex = 3;
            numericPartitionSizeMb.Value = 1024;
            buttonCreate.DialogResult = DialogResult.Yes;
            buttonCreate.Location = new Point(195, 190);
            buttonCreate.Name = "buttonCreate";
            buttonCreate.Size = new Size(200, 42);
            buttonCreate.TabIndex = 4;
            buttonCreate.Text = "パーティーション作成";
            buttonCreate.UseVisualStyleBackColor = true;
            buttonRemove.DialogResult = DialogResult.No;
            buttonRemove.Location = new Point(20, 250);
            buttonRemove.Name = "buttonRemove";
            buttonRemove.Size = new Size(200, 42);
            buttonRemove.TabIndex = 5;
            buttonRemove.Text = "パーティーション解除";
            buttonRemove.UseVisualStyleBackColor = true;
            buttonScsi.DialogResult = DialogResult.Abort;
            buttonScsi.Location = new Point(230, 250);
            buttonScsi.Name = "buttonScsi";
            buttonScsi.Size = new Size(270, 42);
            buttonScsi.TabIndex = 6;
            buttonScsi.Text = "SCSIでパーティーション情報削除";
            buttonScsi.UseVisualStyleBackColor = true;
            buttonClose.DialogResult = DialogResult.Cancel;
            buttonClose.Location = new Point(340, 310);
            buttonClose.Name = "buttonClose";
            buttonClose.Size = new Size(160, 42);
            buttonClose.TabIndex = 7;
            buttonClose.Text = "閉じる";
            buttonClose.UseVisualStyleBackColor = true;
            AcceptButton = buttonMove;
            AutoScaleDimensions = new SizeF(10F, 25F);
            AutoScaleMode = AutoScaleMode.Font;
            CancelButton = buttonClose;
            ClientSize = new Size(520, 370);
            Controls.Add(labelPartitionNumber);
            Controls.Add(numericPartitionNumber);
            Controls.Add(buttonMove);
            Controls.Add(buttonRefresh);
            Controls.Add(labelPartitionSize);
            Controls.Add(numericPartitionSizeMb);
            Controls.Add(buttonCreate);
            Controls.Add(buttonRemove);
            Controls.Add(buttonScsi);
            Controls.Add(buttonClose);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            Name = "PartitionToolsForm";
            StartPosition = FormStartPosition.CenterParent;
            Text = "パーティション操作";
            ((System.ComponentModel.ISupportInitialize)numericPartitionNumber).EndInit();
            ((System.ComponentModel.ISupportInitialize)numericPartitionSizeMb).EndInit();
            ResumeLayout(false);
            PerformLayout();
        }

        private Label labelPartitionNumber;
        private NumericUpDown numericPartitionNumber;
        private Button buttonMove;
        private Button buttonRefresh;
        private Label labelPartitionSize;
        private NumericUpDown numericPartitionSizeMb;
        private Button buttonCreate;
        private Button buttonRemove;
        private Button buttonScsi;
        private Button buttonClose;
    }
}
