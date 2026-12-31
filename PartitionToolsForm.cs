using System.ComponentModel;

namespace SasahasoftTapeTestTool
{
    public partial class PartitionToolsForm : Form
    {
        public PartitionToolsForm()
        {
            InitializeComponent();
        }

        public uint PartitionNumber => (uint)numericPartitionNumber.Value;

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public uint PartitionSizeMb
        {
            get => (uint)numericPartitionSizeMb.Value;
            set => numericPartitionSizeMb.Value = value;
        }
    }
}
