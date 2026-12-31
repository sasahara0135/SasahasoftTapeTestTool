namespace SasahasoftTapeTestTool
{
    partial class VirtualTapeCapacityForm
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
            labelCapacity = new Label();
            numericCapacityGiB = new NumericUpDown();
            buttonCreate = new Button();
            buttonCancel = new Button();
            ((System.ComponentModel.ISupportInitialize)numericCapacityGiB).BeginInit();
            SuspendLayout();
            labelCapacity.AutoSize = true;
            labelCapacity.Location = new Point(15, 20);
            labelCapacity.Name = "labelCapacity";
            labelCapacity.Text = "媒体の最大容量 (GiB):";
            numericCapacityGiB.Location = new Point(220, 18);
            numericCapacityGiB.Maximum = 1048576;
            numericCapacityGiB.Minimum = 1;
            numericCapacityGiB.Name = "numericCapacityGiB";
            numericCapacityGiB.Size = new Size(140, 31);
            numericCapacityGiB.TabIndex = 0;
            numericCapacityGiB.Value = 8;
            buttonCreate.DialogResult = DialogResult.OK;
            buttonCreate.Location = new Point(100, 85);
            buttonCreate.Name = "buttonCreate";
            buttonCreate.Size = new Size(90, 40);
            buttonCreate.TabIndex = 1;
            buttonCreate.Text = "作成";
            buttonCreate.UseVisualStyleBackColor = true;
            buttonCancel.DialogResult = DialogResult.Cancel;
            buttonCancel.Location = new Point(205, 85);
            buttonCancel.Name = "buttonCancel";
            buttonCancel.Size = new Size(120, 40);
            buttonCancel.TabIndex = 2;
            buttonCancel.Text = "キャンセル";
            buttonCancel.UseVisualStyleBackColor = true;
            AcceptButton = buttonCreate;
            AutoScaleDimensions = new SizeF(10F, 25F);
            AutoScaleMode = AutoScaleMode.Font;
            CancelButton = buttonCancel;
            ClientSize = new Size(400, 150);
            Controls.Add(labelCapacity);
            Controls.Add(numericCapacityGiB);
            Controls.Add(buttonCreate);
            Controls.Add(buttonCancel);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            Name = "VirtualTapeCapacityForm";
            StartPosition = FormStartPosition.CenterParent;
            Text = "模擬媒体の容量";
            ((System.ComponentModel.ISupportInitialize)numericCapacityGiB).EndInit();
            ResumeLayout(false);
            PerformLayout();
        }

        private Label labelCapacity;
        private NumericUpDown numericCapacityGiB;
        private Button buttonCreate;
        private Button buttonCancel;
    }
}
