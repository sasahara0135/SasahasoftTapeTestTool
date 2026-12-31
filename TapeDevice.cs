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
        bool IsVirtual { get; }
        int Read(byte[] buffer, int count, out int bytesRead);
        int Write(byte[] buffer, int count, out int bytesWritten);
        uint SetPosition(uint method, uint partition, uint offsetLow, uint offsetHigh);
        uint GetPosition(uint positionType, out uint partition, out uint offsetLow, out uint offsetHigh);
        uint WriteMark(uint markType, uint count);
        uint Erase(uint eraseType);
        uint GetStatus();
        uint Prepare(uint operation);
        uint CreatePartition(uint method, uint count, uint size);
        uint GetParameters(ref TapeGetDriveParameters parameters);
        uint GetParameters(ref TapeGetMediaParameters parameters);
        uint SetParameters(ref TapeSetDriveParameters parameters);
        void SendScsiCommand(ref ScsiPassThroughWithBuffers packet);
    }

    /// <summary>Win32 テープ API による物理ドライブ。ハンドルを所有する。</summary>
    internal sealed class PhysicalTapeDevice : ITapeDevice
    {
        private const uint GetTapeMediaInformation = 0;
        private const uint GetTapeDriveInformation = 1;
        private const uint SetTapeDriveInformation = 1;
        private const uint IoctlScsiPassThrough = 0x0004D004;

        private readonly SafeFileHandle _handle;

        public PhysicalTapeDevice(SafeFileHandle handle) => _handle = handle;

        public bool IsVirtual => false;

        public int Read(byte[] buffer, int count, out int bytesRead)
        {
            var ok = ReadFile(_handle, buffer, (uint)count, out var read, nint.Zero);
            var error = ok ? 0 : Marshal.GetLastWin32Error();
            bytesRead = checked((int)read);
            return error;
        }

        public int Write(byte[] buffer, int count, out int bytesWritten)
        {
            var ok = WriteFile(_handle, buffer, (uint)count, out var written, nint.Zero);
            var error = ok ? 0 : Marshal.GetLastWin32Error();
            bytesWritten = checked((int)written);
            return error;
        }

        public uint SetPosition(uint method, uint partition, uint offsetLow, uint offsetHigh)
            => SetTapePosition(_handle, method, partition, offsetLow, offsetHigh, false);

        public uint GetPosition(uint positionType, out uint partition, out uint offsetLow, out uint offsetHigh)
            => GetTapePosition(_handle, positionType, out partition, out offsetLow, out offsetHigh);

        public uint WriteMark(uint markType, uint count) => WriteTapemark(_handle, markType, count, false);

        public uint Erase(uint eraseType) => EraseTape(_handle, eraseType, false);

        public uint GetStatus() => GetTapeStatus(_handle);

        public uint Prepare(uint operation) => PrepareTape(_handle, operation, false);

        public uint CreatePartition(uint method, uint count, uint size) => CreateTapePartition(_handle, method, count, size);

        public uint GetParameters(ref TapeGetDriveParameters parameters)
        {
            var size = (uint)Marshal.SizeOf<TapeGetDriveParameters>();
            return GetTapeParameters(_handle, GetTapeDriveInformation, ref size, ref parameters);
        }

        public uint GetParameters(ref TapeGetMediaParameters parameters)
        {
            var size = (uint)Marshal.SizeOf<TapeGetMediaParameters>();
            return GetTapeParameters(_handle, GetTapeMediaInformation, ref size, ref parameters);
        }

        public uint SetParameters(ref TapeSetDriveParameters parameters)
            => SetTapeParameters(_handle, SetTapeDriveInformation, ref parameters);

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

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ReadFile(
            SafeFileHandle hFile,
            byte[] lpBuffer,
            uint nNumberOfBytesToRead,
            out uint lpNumberOfBytesRead,
            nint lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool WriteFile(
            SafeFileHandle hFile,
            byte[] lpBuffer,
            uint nNumberOfBytesToWrite,
            out uint lpNumberOfBytesWritten,
            nint lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint SetTapePosition(
            SafeFileHandle hDevice,
            uint dwPositionMethod,
            uint dwPartition,
            uint dwOffsetLow,
            uint dwOffsetHigh,
            bool bImmediate);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint GetTapePosition(
            SafeFileHandle hDevice,
            uint dwPositionType,
            out uint lpdwPartition,
            out uint lpdwOffsetLow,
            out uint lpdwOffsetHigh);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint WriteTapemark(
            SafeFileHandle hDevice,
            uint dwTapemarkType,
            uint dwTapemarkCount,
            bool bImmediate);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint EraseTape(
            SafeFileHandle hDevice,
            uint dwEraseType,
            bool bImmediate);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint GetTapeStatus(SafeFileHandle hDevice);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint PrepareTape(SafeFileHandle hDevice, uint dwOperation, bool bImmediate);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint CreateTapePartition(
            SafeFileHandle hDevice,
            uint dwPartitionMethod,
            uint dwCount,
            uint dwSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint GetTapeParameters(
            SafeFileHandle hDevice,
            uint dwOperation,
            ref uint lpdwSize,
            ref TapeGetDriveParameters lpTapeInformation);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint GetTapeParameters(
            SafeFileHandle hDevice,
            uint dwOperation,
            ref uint lpdwSize,
            ref TapeGetMediaParameters lpTapeInformation);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint SetTapeParameters(
            SafeFileHandle hDevice,
            uint dwOperation,
            ref TapeSetDriveParameters lpTapeInformation);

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

        private static void EnsureWin32Success(bool result, string operationName)
        {
            if (!result)
            {
                int errorCode = Marshal.GetLastWin32Error();
                var message = new System.ComponentModel.Win32Exception(errorCode).Message;
                throw new IOException($"{operationName} Win32Error={errorCode} (0x{errorCode:X8}) {message}");
            }
        }

        public void Dispose() => _handle.Dispose();
    }

    /// <summary>
    /// 模擬テープを操作窓口に適合させる。媒体は操作をまたいで位置を保持するため、ここでは破棄しない。
    /// </summary>
    internal sealed class VirtualTapeDevice : ITapeDevice
    {
        private const uint TapeRewind = 0;
        private const uint TapeAbsoluteBlock = 1;
        private const uint TapeLogicalBlock = 2;
        private const uint TapeSpaceFilemarks = 6;
        private const uint TapeFilemarks = 1;
        private const uint TapeDriveCapacity = 0x00000100;
        private const uint TapeDriveRemaining = 0x00000200;

        private readonly IVirtualTape _tape;

        public VirtualTapeDevice(IVirtualTape tape) => _tape = tape;

        public bool IsVirtual => true;

        public int Read(byte[] buffer, int count, out int bytesRead) => _tape.Read(buffer, count, out bytesRead);

        public int Write(byte[] buffer, int count, out int bytesWritten) => _tape.Write(buffer, count, out bytesWritten);

        public uint SetPosition(uint method, uint partition, uint offsetLow, uint offsetHigh)
        {
            if (partition != 0)
            {
                throw new NotSupportedException("模擬テープはパーティション操作に対応していません。");
            }

            var offset = unchecked((long)(((ulong)offsetHigh << 32) | offsetLow));
            return method switch
            {
                TapeRewind => (uint)_tape.Rewind(),
                TapeSpaceFilemarks => (uint)_tape.SpaceFilemarks(offset),
                TapeAbsoluteBlock or TapeLogicalBlock => (uint)_tape.Seek(offset),
                _ => throw new NotSupportedException($"模擬テープは指定の移動方法に対応していません。Method={method}")
            };
        }

        public uint GetPosition(uint positionType, out uint partition, out uint offsetLow, out uint offsetHigh)
        {
            var position = _tape.Position;
            partition = 0;
            offsetLow = unchecked((uint)position);
            offsetHigh = (uint)(position >> 32);
            return 0;
        }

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

        public uint GetStatus()
        {
            _ = _tape.Position;
            return 0;
        }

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

        public uint Erase(uint eraseType) => throw Unsupported("テープ消去");

        public uint Prepare(uint operation) => throw Unsupported("イジェクト・リテンション");

        public uint CreatePartition(uint method, uint count, uint size) => throw Unsupported("パーティション操作");

        public uint SetParameters(ref TapeSetDriveParameters parameters) => throw Unsupported("ドライブ設定の変更");

        public void SendScsiCommand(ref ScsiPassThroughWithBuffers packet) => throw Unsupported("SCSIコマンド");

        public void Dispose()
        {
        }

        private static NotSupportedException Unsupported(string operationName)
            => new($"模擬テープは{operationName}に対応していません。");
    }

    }
