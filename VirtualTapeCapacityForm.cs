namespace SasahasoftTapeTestTool
{
    public partial class VirtualTapeCapacityForm : Form
    {
        /// <summary>模擬媒体の容量入力フォームを初期化する。</summary>
        public VirtualTapeCapacityForm()
        {
            InitializeComponent();
        }

        /// <summary>指定された模擬媒体容量をバイト単位で返す。</summary>
        public long CapacityBytes => checked((long)numericCapacityGiB.Value * 1024 * 1024 * 1024);
    }
}
