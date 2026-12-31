using System.ComponentModel;

namespace SasahasoftTapeTestTool
{
    public partial class PartitionToolsForm : Form
    {
        /// <summary>パーティション操作フォームを初期化する。</summary>
        public PartitionToolsForm()
        {
            InitializeComponent();
        }

        /// <summary>移動先として指定された 1 始まりのパーティション番号。</summary>
        public uint PartitionNumber => (uint)numericPartitionNumber.Value;

        /// <summary>作成する先頭パーティションのサイズ（MiB）。</summary>
        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public uint PartitionSizeMb
        {
            get => (uint)numericPartitionSizeMb.Value;
            set => numericPartitionSizeMb.Value = value;
        }
    }
}
