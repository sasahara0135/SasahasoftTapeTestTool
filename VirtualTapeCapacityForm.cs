namespace SasahasoftTapeTestTool
{
    public partial class VirtualTapeCapacityForm : Form
    {
        public VirtualTapeCapacityForm()
        {
            InitializeComponent();
        }

        public long CapacityBytes => checked((long)numericCapacityGiB.Value * 1024 * 1024 * 1024);
    }
}
