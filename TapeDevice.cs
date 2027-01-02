using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;
using TapeGetDriveParameters = SasahasoftTapeTestTool.Form1.TapeGetDriveParameters;
using TapeGetMediaParameters = SasahasoftTapeTestTool.Form1.TapeGetMediaParameters;
using TapeSetDriveParameters = SasahasoftTapeTestTool.Form1.TapeSetDriveParameters;
using ScsiPassThroughWithBuffers = SasahasoftTapeTestTool.Form1.ScsiPassThroughWithBuffers;

namespace SasahasoftTapeTestTool
{
    /// <summary>
    /// 物理テープと模擬テープに共通する操作窓口。
    /// 戻り値は Win32 エラーコード(成功時 0)。模擬テープで未対応の操作は <see cref="NotSupportedException"/> をスローする。
    /// </summary>
    internal interface ITapeDevice : IDisposable
    {
        /// <summary>模擬テープを使用している場合に true を返す。</summary>
        bool IsVirtual { get; }
        /// <summary>現在位置から最大 count バイトを読み取り、実際の読み取り数と Win32 エラーコードを返す。</summary>
        int Read(byte[] buffer, int count, out int bytesRead);
        /// <summary>現在位置へ count バイトを書き込み、実際の書き込み数と Win32 エラーコードを返す。</summary>
        int Write(byte[] buffer, int count, out int bytesWritten);
        /// <summary>Win32 の移動方式とパーティション、64 ビットの位置を指定してテープを移動する。</summary>
        uint SetPosition(uint method, uint partition, uint offsetLow, uint offsetHigh, CancellationToken cancellationToken = default);
        /// <summary>指定された位置種別のパーティションと 64 ビットのテープ位置を取得する。</summary>
        uint GetPosition(uint positionType, out uint partition, out uint offsetLow, out uint offsetHigh);
        /// <summary>指定された種類と個数のテープマークを現在位置に書き込む。</summary>
        uint WriteMark(uint markType, uint count);
        /// <summary>指定方式で媒体を消去し、キャンセル要求時も実際の完了結果を返す。中断要求自体のエラーはコールバックに通知する。</summary>
        uint Erase(uint eraseType, CancellationToken cancellationToken, Action<int> reportCancellationError);
        /// <summary>ドライブの現在の状態を Win32 エラーコードとして取得する。</summary>
        uint GetStatus();
        /// <summary>アンロードや張力調整などの媒体準備操作を行う。</summary>
        uint Prepare(uint operation);
        /// <summary>指定方式、個数、サイズで媒体のパーティションを再構成する。</summary>
        uint CreatePartition(uint method, uint count, uint size);
        /// <summary>ドライブの機能と設定を取得する。</summary>
        uint GetParameters(ref TapeGetDriveParameters parameters);
        /// <summary>媒体の容量、ブロックサイズ、パーティション情報を取得する。</summary>
        uint GetParameters(ref TapeGetMediaParameters parameters);
        /// <summary>ドライブの圧縮などの設定を変更する。</summary>
        uint SetParameters(ref TapeSetDriveParameters parameters);
        /// <summary>SCSI パススルー要求を送信し、応答を同じパケットに格納する。</summary>
        void SendScsiCommand(ref ScsiPassThroughWithBuffers packet);
    }

    /// <summary>Win32 テープ API による物理ドライブ。ハンドルを所有する。</summary>
    internal sealed class PhysicalTapeDevice : ITapeDevice
    {
        /// <summary>テープ媒体の容量やブロック設定を取得する操作種別。</summary>
        private const uint GetTapeMediaInformation = 0;
        /// <summary>テープドライブの機能や設定を取得する操作種別。</summary>
        private const uint GetTapeDriveInformation = 1;
        /// <summary>テープドライブの圧縮などの設定を変更する操作種別。</summary>
        private const uint SetTapeDriveInformation = 1;
        /// <summary>SCSI パススルー要求を DeviceIoControl に送る IOCTL コード。</summary>
        private const uint IoctlScsiPassThrough = 0x0004D004;

        /// <summary>所有している物理テープドライブの Win32 ファイルハンドル。</summary>
        private readonly SafeFileHandle _handle;

        /// <summary>物理テープハンドルを受け取り、その所有権を保持する。</summary>
        public PhysicalTapeDevice(SafeFileHandle handle) => _handle = handle;

        /// <inheritdoc />
        public bool IsVirtual => false;

        /// <inheritdoc />
        public int Read(byte[] buffer, int count, out int bytesRead)
        {
            var ok = ReadFile(_handle, buffer, (uint)count, out var read, nint.Zero);
            var error = ok ? 0 : Marshal.GetLastWin32Error();
            bytesRead = checked((int)read);
            return error;
        }

        /// <inheritdoc />
        public int Write(byte[] buffer, int count, out int bytesWritten)
        {
            var ok = WriteFile(_handle, buffer, (uint)count, out var written, nint.Zero);
            var error = ok ? 0 : Marshal.GetLastWin32Error();
            bytesWritten = checked((int)written);
            return error;
        }

        /// <inheritdoc />
        public uint SetPosition(uint method, uint partition, uint offsetLow, uint offsetHigh, CancellationToken cancellationToken = default)
        {
            if (!cancellationToken.CanBeCanceled)
                return SetTapePosition(_handle, method, partition, offsetLow, offsetHigh, false);

            return CancellableTapePosition.Run(
                () => SetTapePosition(_handle, method, partition, offsetLow, offsetHigh, false), cancellationToken);
        }

        /// <inheritdoc />
        public uint GetPosition(uint positionType, out uint partition, out uint offsetLow, out uint offsetHigh)
            => GetTapePosition(_handle, positionType, out partition, out offsetLow, out offsetHigh);

        /// <inheritdoc />
        public uint WriteMark(uint markType, uint count) => WriteTapemark(_handle, markType, count, false);

        /// <inheritdoc />
        public uint Erase(uint eraseType, CancellationToken cancellationToken, Action<int> reportCancellationError)
        {
            if (!cancellationToken.CanBeCanceled)
                return EraseTape(_handle, eraseType, false);
            return CancellableTapePosition.Run(() => EraseTape(_handle, eraseType, false), cancellationToken,
                "テープ消去", keepSuccessfulResult: true, reportCancellationError);
        }

        /// <inheritdoc />
        public uint GetStatus() => GetTapeStatus(_handle);

        /// <inheritdoc />
        public uint Prepare(uint operation) => PrepareTape(_handle, operation, false);

        /// <inheritdoc />
        public uint CreatePartition(uint method, uint count, uint size) => CreateTapePartition(_handle, method, count, size);

        /// <inheritdoc />
        public uint GetParameters(ref TapeGetDriveParameters parameters)
        {
            var size = (uint)Marshal.SizeOf<TapeGetDriveParameters>();
            return GetTapeParameters(_handle, GetTapeDriveInformation, ref size, ref parameters);
        }

        /// <inheritdoc />
        public uint GetParameters(ref TapeGetMediaParameters parameters)
        {
            var size = (uint)Marshal.SizeOf<TapeGetMediaParameters>();
            return GetTapeParameters(_handle, GetTapeMediaInformation, ref size, ref parameters);
        }

        /// <inheritdoc />
        public uint SetParameters(ref TapeSetDriveParameters parameters)
            => SetTapeParameters(_handle, SetTapeDriveInformation, ref parameters);

        /// <inheritdoc />
        public void SendScsiCommand(ref ScsiPassThroughWithBuffers packet)
        {
            var packetSize = (uint)Marshal.SizeOf<ScsiPassThroughWithBuffers>();
            var result = DeviceIoControl(
                _handle,
                IoctlScsiPassThrough,
                ref packet,
                packetSize,
                ref packet,
                packetSize,
                out _,
                nint.Zero);

            EnsureWin32Success(result, "SCSI MODE SELECT に失敗しました。");
        }

        /// <summary>デバイスからデータを読み込む Win32 API。</summary>
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ReadFile(
            SafeFileHandle hFile,
            byte[] lpBuffer,
            uint nNumberOfBytesToRead,
            out uint lpNumberOfBytesRead,
            nint lpOverlapped);

        /// <summary>デバイスへデータを書き込む Win32 API。</summary>
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool WriteFile(
            SafeFileHandle hFile,
            byte[] lpBuffer,
            uint nNumberOfBytesToWrite,
            out uint lpNumberOfBytesWritten,
            nint lpOverlapped);

        /// <summary>テープの位置を設定する Win32 API。</summary>
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint SetTapePosition(
            SafeFileHandle hDevice,
            uint dwPositionMethod,
            uint dwPartition,
            uint dwOffsetLow,
            uint dwOffsetHigh,
            bool bImmediate);

        /// <summary>テープの現在位置を取得する Win32 API。</summary>
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint GetTapePosition(
            SafeFileHandle hDevice,
            uint dwPositionType,
            out uint lpdwPartition,
            out uint lpdwOffsetLow,
            out uint lpdwOffsetHigh);

        /// <summary>テープマークを書き込む Win32 API。</summary>
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint WriteTapemark(
            SafeFileHandle hDevice,
            uint dwTapemarkType,
            uint dwTapemarkCount,
            bool bImmediate);

        /// <summary>テープ媒体を消去する Win32 API。</summary>
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint EraseTape(
            SafeFileHandle hDevice,
            uint dwEraseType,
            bool bImmediate);

        /// <summary>テープドライブの状態を取得する Win32 API。</summary>
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint GetTapeStatus(SafeFileHandle hDevice);

        /// <summary>媒体のアンロードや張力調整を行う Win32 API。</summary>
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint PrepareTape(SafeFileHandle hDevice, uint dwOperation, bool bImmediate);

        /// <summary>テープのパーティションを再構成する Win32 API。</summary>
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint CreateTapePartition(
            SafeFileHandle hDevice,
            uint dwPartitionMethod,
            uint dwCount,
            uint dwSize);

        /// <summary>ドライブ情報を取得する Win32 API。</summary>
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint GetTapeParameters(
            SafeFileHandle hDevice,
            uint dwOperation,
            ref uint lpdwSize,
            ref TapeGetDriveParameters lpTapeInformation);

        /// <summary>媒体情報を取得する Win32 API。</summary>
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint GetTapeParameters(
            SafeFileHandle hDevice,
            uint dwOperation,
            ref uint lpdwSize,
            ref TapeGetMediaParameters lpTapeInformation);

        /// <summary>ドライブ設定を変更する Win32 API。</summary>
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint SetTapeParameters(
            SafeFileHandle hDevice,
            uint dwOperation,
            ref TapeSetDriveParameters lpTapeInformation);

        /// <summary>SCSI パススルー要求を送信する Win32 API。</summary>
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(
            SafeFileHandle hDevice,
            uint dwIoControlCode,
            ref ScsiPassThroughWithBuffers lpInBuffer,
            uint nInBufferSize,
            ref ScsiPassThroughWithBuffers lpOutBuffer,
            uint nOutBufferSize,
            out uint lpBytesReturned,
            nint lpOverlapped);

        /// <summary>Win32 API の失敗時にエラーコードと説明を含む例外を送出する。</summary>
        private static void EnsureWin32Success(bool result, string operationName)
        {
            if (!result)
            {
                int errorCode = Marshal.GetLastWin32Error();
                var message = new System.ComponentModel.Win32Exception(errorCode).Message;
                throw new IOException($"{operationName} Win32Error={errorCode} (0x{errorCode:X8}) {message}");
            }
        }

        /// <summary>所有している物理デバイスのハンドルを閉じる。</summary>
        public void Dispose() => _handle.Dispose();
    }

    /// <summary>
    /// 模擬テープを操作窓口に適合させる。媒体は操作をまたいで位置を保持するため、ここでは破棄しない。
    /// </summary>
    internal sealed class VirtualTapeDevice : ITapeDevice
    {
        /// <summary>テープ先頭への巻き戻しを示す移動方式。</summary>
        private const uint TapeRewind = 0;
        /// <summary>テープの絶対ブロック位置へ移動する移動方式。</summary>
        private const uint TapeAbsoluteBlock = 1;
        /// <summary>テープの論理ブロック位置へ移動する移動方式。</summary>
        private const uint TapeLogicalBlock = 2;
        /// <summary>FileMark を基準にテープ位置を移動する移動方式。</summary>
        private const uint TapeSpaceFilemarks = 6;
        /// <summary>書き込むテープマークの種別として FileMark を示す定数。</summary>
        private const uint TapeFilemarks = 1;
        /// <summary>ドライブ機能情報の容量機能ビット。</summary>
        private const uint TapeDriveCapacity = 0x00000100;
        /// <summary>ドライブ機能情報の残量取得機能ビット。</summary>
        private const uint TapeDriveRemaining = 0x00000200;

        /// <summary>操作対象となる模擬テープ媒体への参照。所有権は移さない。</summary>
        private readonly IVirtualTape _tape;

        /// <summary>所有権を移さず、模擬媒体を共通デバイス操作に接続する。</summary>
        public VirtualTapeDevice(IVirtualTape tape) => _tape = tape;

        /// <inheritdoc />
        public bool IsVirtual => true;

        /// <inheritdoc />
        public int Read(byte[] buffer, int count, out int bytesRead) => _tape.Read(buffer, count, out bytesRead);

        /// <inheritdoc />
        public int Write(byte[] buffer, int count, out int bytesWritten) => _tape.Write(buffer, count, out bytesWritten);

        /// <inheritdoc />
        public uint SetPosition(uint method, uint partition, uint offsetLow, uint offsetHigh, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (partition != 0)
            {
                throw new NotSupportedException("模擬テープはパーティション操作に対応していません。");
            }

            var offset = unchecked((long)(((ulong)offsetHigh << 32) | offsetLow));
            return method switch
            {
                TapeRewind => (uint)_tape.Rewind(),
                TapeSpaceFilemarks => (uint)_tape.SpaceFilemarks(offset, cancellationToken),
                TapeAbsoluteBlock or TapeLogicalBlock => (uint)_tape.Seek(offset),
                _ => throw new NotSupportedException($"模擬テープは指定の移動方法に対応していません。Method={method}")
            };
        }

        /// <inheritdoc />
        public uint GetPosition(uint positionType, out uint partition, out uint offsetLow, out uint offsetHigh)
        {
            var position = _tape.Position;
            partition = 0;
            offsetLow = unchecked((uint)position);
            offsetHigh = (uint)(position >> 32);
            return 0;
        }

        /// <inheritdoc />
        public uint WriteMark(uint markType, uint count)
        {
            if (markType != TapeFilemarks)
            {
                throw new NotSupportedException("模擬テープはFileMark以外のテープマークに対応していません。");
            }

            for (uint i = 0; i < count; i++)
            {
                var error = _tape.WriteFilemark();
                if (error != 0)
                {
                    return (uint)error;
                }
            }

            return 0;
        }

        /// <inheritdoc />
        public uint GetStatus()
        {
            _ = _tape.Position;
            return 0;
        }

        /// <inheritdoc />
        public uint GetParameters(ref TapeGetDriveParameters parameters)
        {
            _ = _tape.Position;
            parameters = new TapeGetDriveParameters
            {
                DefaultBlockSize = 64 * 1024,
                MinimumBlockSize = 1,
                MaximumBlockSize = int.MaxValue,
                MaximumPartitionCount = 1,
                FeaturesLow = TapeDriveCapacity | TapeDriveRemaining
            };
            return 0;
        }

        /// <inheritdoc />
        public uint GetParameters(ref TapeGetMediaParameters parameters)
        {
            parameters = new TapeGetMediaParameters
            {
                Capacity = _tape.Capacity,
                Remaining = _tape.Remaining,
                BlockSize = 0,
                PartitionCount = 1
            };
            return 0;
        }

        /// <inheritdoc />
        public uint Erase(uint eraseType, CancellationToken cancellationToken, Action<int> reportCancellationError) => throw Unsupported("テープ消去");

        /// <inheritdoc />
        public uint Prepare(uint operation) => throw Unsupported("イジェクト・リテンション");

        /// <inheritdoc />
        public uint CreatePartition(uint method, uint count, uint size) => throw Unsupported("パーティション操作");

        /// <inheritdoc />
        public uint SetParameters(ref TapeSetDriveParameters parameters) => throw Unsupported("ドライブ設定の変更");

        /// <inheritdoc />
        public void SendScsiCommand(ref ScsiPassThroughWithBuffers packet) => throw Unsupported("SCSIコマンド");

        /// <summary>媒体の寿命は所有側が管理するため、ここでは閉じない。</summary>
        public void Dispose()
        {
        }

        /// <summary>模擬媒体で未対応の操作を示す例外を生成する。</summary>
        private static NotSupportedException Unsupported(string operationName)
            => new($"模擬テープは{operationName}に対応していません。");
    }

    }
