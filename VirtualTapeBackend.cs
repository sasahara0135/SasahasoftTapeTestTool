using System;
using System.Buffers.Binary;
using System.IO;
using System.Security.Cryptography;

namespace SasahasoftTapeTestTool
{
    internal interface IVirtualTape : IDisposable
    {
        /// <summary>次のレコードを読み取り、FileMark または終端はエラーコードで通知する。</summary>
        int Read(byte[] buffer, int count, out int bytesRead);
        /// <summary>現在位置へレコードを書き、以降の論理データを置き換える。</summary>
        int Write(byte[] buffer, int count, out int bytesWritten);
        /// <summary>媒体先頭へ位置を戻す。</summary>
        int Rewind();
        /// <summary>正数なら前方、負数なら後方に指定個数の FileMark を移動する。</summary>
        int SpaceFilemarks(long count, CancellationToken cancellationToken = default);
        /// <summary>現在のレコード境界を表す位置。</summary>
        long Position { get; }
        /// <summary>指定したレコード境界へ移動する。</summary>
        int Seek(long position);
        /// <summary>現在位置に FileMark を書き込む。</summary>
        int WriteFilemark();
        /// <summary>ペイロードに使用できる容量をバイト数で返す。</summary>
        long Capacity { get; }
        /// <summary>現在の論理媒体の未使用ペイロード容量を返す。</summary>
        long Remaining { get; }
        /// <summary>新規または既存の媒体を開いて現在の媒体と交換する。</summary>
        void Mount(string path, long capacity, bool createNew);
    }

    /// <summary>
    /// Append-only, single-writer medium with a persistent copy-on-write radix index.
    /// Capacity measures payload bytes only; overwritten log space is not reclaimed.
    /// Positions are ordinal boundaries, and overwriting invalidates the logical suffix.
    /// Remaining measures the entire current logical medium; an overwrite can reclaim its
    /// suffix's payload capacity. Reads consume one record or filemark, return 1104 at
    /// logical end, and do not consume an oversized record. Filemark spacing ends just
    /// after a forward mark or just before a backward mark; a failed spacing stops at
    /// the appropriate end. New and reopened media start at position zero. This type is
    /// not thread-safe. Index and payload corruption are detected when accessed, rather
    /// than by scanning the entire file on open.
    /// </summary>
    internal sealed class VirtualTapeBackend : IVirtualTape
    {
        /// <summary>模擬テープ操作で使用する成功・無効ハンドル・不正データ・不正引数の状態コード。</summary>
        private const int Success = 0, InvalidHandle = 6, InvalidData = 13, InvalidParameter = 87;
        /// <summary>模擬テープ操作で使用するバッファー不足・媒体終端・FileMark検出の状態コード。</summary>
        private const int InsufficientBuffer = 122, EndOfMedia = 1100, FilemarkDetected = 1101;
        /// <summary>模擬テープ操作で使用する先頭・データなし・I/O デバイスエラーの状態コード。</summary>
        private const int BeginningOfMedia = 1102, NoDataDetected = 1104, IoDevice = 1117;
        /// <summary>ヘッダー・ダイジェスト・コミット領域の固定バイト長。</summary>
        private const int HeaderSize = 32, DigestSize = 32, CommitSize = 80;
        /// <summary>索引エントリー、ノードデータ、ノード全体の固定バイト長。</summary>
        private const int EntryHeaderSize = 24, NodeDataSize = 16 + 256 * 8, NodeSize = NodeDataSize + DigestSize;
        /// <summary>媒体ヘッダーとヘッダーガードに使用する識別マジック。</summary>
        private const long HeaderMagic = 0x325041544D495653L, HeaderGuard = 0x325244484D495653L;
        /// <summary>索引エントリーと索引ノードに使用する識別マジック。</summary>
        private const long EntryMagic = 0x3252544E45495653L, NodeMagic = 0x3245444F4E495653L;
        /// <summary>コミット領域に使用する識別マジック。</summary>
        private const long CommitMagic = 0x3254494D4D4F4356L;
        /// <summary>模擬媒体を格納するファイルストリーム。</summary>
        private FileStream stream;
        /// <summary>模擬媒体の総容量。</summary>
        private long capacity;
        /// <summary>現在の索引ルート、レコード数、使用量、読み書き位置。</summary>
        private long root, count, used, position;
        /// <summary>媒体を破棄済みか、ファイルが障害状態になったか。</summary>
        private bool disposed, faulted;

        private readonly struct Entry
        {
            /// <summary>レコードの格納位置、長さ、累計使用量を保持する。</summary>
            public Entry(long offset, int length, long usedAfter)
            { Offset = offset; Length = length; UsedAfter = usedAfter; }
            /// <summary>媒体ファイル内のレコード開始位置。</summary>
            public long Offset { get; }
            /// <summary>ペイロード長。FileMark は負値。</summary>
            public int Length { get; }
            /// <summary>このレコードまでに使用されたペイロード容量。</summary>
            public long UsedAfter { get; }
        }

        /// <summary>
        /// Creation requires a nonexistent regular file path and positive capacity. When
        /// opening, zero selects the stored capacity; a positive value must match it.
        /// Invalid headers or incomplete commits throw InvalidDataException.
        /// No recovery, initialization, or physical-device access is attempted.
        /// </summary>
        public VirtualTapeBackend(string path, long capacity, bool createNew)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("A medium path is required.", nameof(path));
            if (capacity < 0 || (createNew && capacity == 0)) throw new ArgumentOutOfRangeException(nameof(capacity));
            string fullPath = Path.GetFullPath(path);
            ValidatePath(fullPath);
            this.capacity = capacity;
            stream = new FileStream(fullPath, createNew ? FileMode.CreateNew : FileMode.Open,
                FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.None);
            try
            {
                if (createNew) { WriteHeader(); WriteCommit(0, 0, 0); stream.Flush(true); }
                else LoadMedium();
            }
            catch { stream.Dispose(); throw; }
        }

        /// <inheritdoc />
        public long Capacity { get { ThrowIfUnavailable(); return capacity; } }
        /// <inheritdoc />
        public long Position { get { ThrowIfUnavailable(); return position; } }
        /// <inheritdoc />
        public long Remaining { get { ThrowIfUnavailable(); return capacity - used; } }

        /// <summary>Open the replacement first; on failure the mounted medium is unchanged.</summary>
        public void Mount(string path, long capacity, bool createNew)
        {
            ThrowIfUnavailable();
            var replacement = new VirtualTapeBackend(path, capacity, createNew);
            FileStream previous = stream;
            stream = replacement.stream;
            this.capacity = replacement.capacity;
            root = replacement.root;
            count = replacement.count;
            used = replacement.used;
            position = 0;
            replacement.disposed = true; // Stream ownership has been transferred.
            previous.Dispose();
        }

        /// <inheritdoc />
        public int Read(byte[] buffer, int count, out int bytesRead)
        {
            bytesRead = 0;
            int status = Availability();
            if (status != Success) return status;
            if (buffer == null || count < 0 || count > buffer.Length) return InvalidParameter;
            if (position == this.count) return NoDataDetected;
            try
            {
                Entry entry = GetEntry(position);
                if (entry.Length < 0) { position++; return FilemarkDetected; }
                if (count < entry.Length) return InsufficientBuffer;
                Span<byte> header = stackalloc byte[EntryHeaderSize];
                stream.Position = entry.Offset;
                stream.ReadExactly(header);
                stream.Position += DigestSize;
                stream.ReadExactly(buffer.AsSpan(0, entry.Length));
                Span<byte> stored = stackalloc byte[DigestSize];
                stream.ReadExactly(stored);
                using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                hash.AppendData(header);
                hash.AppendData(buffer.AsSpan(0, entry.Length));
                Span<byte> digest = stackalloc byte[DigestSize];
                hash.GetHashAndReset(digest);
                if (!CryptographicOperations.FixedTimeEquals(digest, stored)) throw new InvalidDataException("Corrupt record.");
                position++;
                bytesRead = entry.Length;
                return Success;
            }
            catch (InvalidDataException) { faulted = true; return InvalidData; }
            catch (IOException) { faulted = true; return IoDevice; }
            catch (UnauthorizedAccessException) { faulted = true; return IoDevice; }
        }

        /// <inheritdoc />
        public int Write(byte[] buffer, int count, out int bytesWritten)
        {
            bytesWritten = 0;
            int status = Availability();
            if (status != Success) return status;
            if (buffer == null || count < 0 || count > buffer.Length) return InvalidParameter;
            status = Append(buffer, count);
            if (status == Success) bytesWritten = count;
            return status;
        }

        /// <inheritdoc />
        public int WriteFilemark() { int s = Availability(); return s == Success ? Append(null, -1) : s; }
        /// <inheritdoc />
        public int Rewind() { int s = Availability(); if (s == Success) position = 0; return s; }
        /// <inheritdoc />
        public int Seek(long position)
        {
            int s = Availability();
            if (s != Success) return s;
            if (position < 0 || position > count) return InvalidParameter;
            this.position = position;
            return Success;
        }
        /// <inheritdoc />
        public int SpaceFilemarks(long marks, CancellationToken cancellationToken = default)
        {
            int s = Availability();
            if (s != Success) return s;
            try
            {
                while (marks > 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (position == count) return NoDataDetected;
                    if (GetEntry(position++).Length < 0) marks--;
                }
                while (marks < 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (position == 0) return BeginningOfMedia;
                    if (GetEntry(--position).Length < 0) marks++;
                }
                return Success;
            }
            catch (InvalidDataException) { faulted = true; return InvalidData; }
            catch (IOException) { faulted = true; return IoDevice; }
            catch (UnauthorizedAccessException) { faulted = true; return IoDevice; }
        }
        /// <summary>媒体ファイルを閉じる。複数回呼び出しても安全。</summary>
        public void Dispose() { if (!disposed) { disposed = true; stream.Dispose(); } }

        /// <summary>新レコードと更新後の索引・コミットを追記して永続化する。</summary>
        private int Append(byte[]? buffer, int length)
        {
            if (position >= int.MaxValue) return IoDevice;
            try
            {
                long prefixUsed = position == 0 ? 0 : GetEntry(position - 1).UsedAfter;
                int payloadLength = Math.Max(0, length);
                if (payloadLength > capacity - prefixUsed) return EndOfMedia;
                long newUsed = prefixUsed + payloadLength;
                Span<byte> header = stackalloc byte[EntryHeaderSize];
                BinaryPrimitives.WriteInt64LittleEndian(header, EntryMagic);
                BinaryPrimitives.WriteInt64LittleEndian(header.Slice(8), length);
                BinaryPrimitives.WriteInt64LittleEndian(header.Slice(16), newUsed);
                using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                hash.AppendData(header);
                if (length >= 0) hash.AppendData(buffer!.AsSpan(0, length));
                Span<byte> digest = stackalloc byte[DigestSize];
                hash.GetHashAndReset(digest);
                Span<byte> headerDigest = stackalloc byte[DigestSize];
                SHA256.HashData(header, headerDigest);
                stream.Position = stream.Length;
                long entryOffset = stream.Position;
                stream.Write(header);
                stream.Write(headerDigest);
                if (length >= 0) stream.Write(buffer!, 0, length);
                stream.Write(digest);
                long newRoot = UpdateNode(root, 3, (int)position, entryOffset);
                WriteCommit(newRoot, position + 1, newUsed);
                stream.Flush(true);
                root = newRoot;
                count = ++position;
                used = newUsed;
                return Success;
            }
            catch (InvalidDataException) { faulted = true; return InvalidData; }
            catch (IOException) { faulted = true; return IoDevice; }
            catch (UnauthorizedAccessException) { faulted = true; return IoDevice; }
            catch (OverflowException) { faulted = true; return IoDevice; }
        }

        /// <summary>レコード索引の経路をコピーして更新し、新しいノード位置を返す。</summary>
        private long UpdateNode(long oldOffset, int level, int index, long entryOffset)
        {
            byte[] node = new byte[NodeSize];
            if (oldOffset != 0) ReadNode(oldOffset, level, node);
            else
            {
                BinaryPrimitives.WriteInt64LittleEndian(node, NodeMagic);
                BinaryPrimitives.WriteInt64LittleEndian(node.AsSpan(8), level);
            }
            int slot = (index >> (level * 8)) & 255;
            int slotOffset = 16 + slot * 8;
            long child = BinaryPrimitives.ReadInt64LittleEndian(node.AsSpan(slotOffset));
            long replacement = level == 0 ? entryOffset : UpdateNode(child, level - 1, index, entryOffset);
            BinaryPrimitives.WriteInt64LittleEndian(node.AsSpan(slotOffset), replacement);
            SHA256.HashData(node.AsSpan(0, NodeDataSize), node.AsSpan(NodeDataSize, DigestSize));
            stream.Position = stream.Length;
            long offset = stream.Position;
            stream.Write(node);
            return offset;
        }

        /// <summary>索引を辿り、指定レコードのヘッダーと格納範囲を検証する。</summary>
        private Entry GetEntry(long index)
        {
            if (index < 0 || index >= count) throw new InvalidDataException("Invalid record index.");
            long offset = root;
            byte[] node = new byte[NodeSize];
            for (int level = 3; level >= 0; level--)
            {
                ReadNode(offset, level, node);
                int slot = (int)((index >> (level * 8)) & 255);
                offset = BinaryPrimitives.ReadInt64LittleEndian(node.AsSpan(16 + slot * 8));
            }
            CheckRange(offset, EntryHeaderSize + 2 * DigestSize);
            stream.Position = offset;
            Span<byte> header = stackalloc byte[EntryHeaderSize];
            stream.ReadExactly(header);
            Span<byte> stored = stackalloc byte[DigestSize];
            Span<byte> digest = stackalloc byte[DigestSize];
            stream.ReadExactly(stored);
            SHA256.HashData(header, digest);
            long length = BinaryPrimitives.ReadInt64LittleEndian(header.Slice(8));
            long usedAfter = BinaryPrimitives.ReadInt64LittleEndian(header.Slice(16));
            if (BinaryPrimitives.ReadInt64LittleEndian(header) != EntryMagic || length < -1 || length > int.MaxValue ||
                usedAfter < Math.Max(0, length) || usedAfter > capacity ||
                !CryptographicOperations.FixedTimeEquals(digest, stored))
                throw new InvalidDataException("Invalid record header.");
            CheckRange(offset, EntryHeaderSize + Math.Max(0, length) + 2 * DigestSize);
            if (length == -1)
            {
                stream.ReadExactly(stored);
                if (!CryptographicOperations.FixedTimeEquals(digest, stored)) throw new InvalidDataException("Corrupt filemark.");
            }
            return new Entry(offset, (int)length, usedAfter);
        }

        /// <summary>索引ノードを読み、レベルとチェックサムを検証する。</summary>
        private void ReadNode(long offset, int level, byte[] node)
        {
            CheckRange(offset, NodeSize);
            stream.Position = offset;
            stream.ReadExactly(node);
            Span<byte> digest = stackalloc byte[DigestSize];
            SHA256.HashData(node.AsSpan(0, NodeDataSize), digest);
            if (BinaryPrimitives.ReadInt64LittleEndian(node) != NodeMagic ||
                BinaryPrimitives.ReadInt64LittleEndian(node.AsSpan(8)) != level ||
                !CryptographicOperations.FixedTimeEquals(digest, node.AsSpan(NodeDataSize, DigestSize)))
                throw new InvalidDataException("Corrupt virtual tape index.");
        }

        /// <summary>デバイス名や再解析ポイントを除外し、ローカル媒体ファイルのパスを検証する。</summary>
        private static void ValidatePath(string fullPath)
        {
            // Only ordinary local drive-letter paths are supported. In particular, do not
            // pass device namespaces, DOS device names, or alternate streams to FileStream.
            if (fullPath.Length < 4 || !char.IsAsciiLetter(fullPath[0]) ||
                fullPath[1] != ':' || fullPath[2] != '\\' || fullPath.IndexOf(':', 2) >= 0)
                throw new ArgumentException("A local regular file path is required.", nameof(fullPath));
            string[] components = fullPath.Substring(3).Split('\\');
            foreach (string component in components)
            {
                string name = component.Split('.')[0].TrimEnd(' ');
                if (name.Equals("CON", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("PRN", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("AUX", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("NUL", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("CONIN$", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("CONOUT$", StringComparison.OrdinalIgnoreCase) ||
                    (name.Length == 4 && (name.StartsWith("COM", StringComparison.OrdinalIgnoreCase) ||
                                          name.StartsWith("LPT", StringComparison.OrdinalIgnoreCase)) &&
                     (name[3] >= '1' && name[3] <= '9' || name[3] == '\u00B9' || name[3] == '\u00B2' || name[3] == '\u00B3')))
                    throw new ArgumentException("Device names are not valid medium paths.", nameof(fullPath));
            }
            string? parent = Path.GetDirectoryName(fullPath);
            while (parent != null)
            {
                if ((File.GetAttributes(parent) & FileAttributes.ReparsePoint) != 0)
                    throw new ArgumentException("Reparse points are not valid medium paths.", nameof(fullPath));
                parent = Path.GetDirectoryName(parent);
            }
            if (File.Exists(fullPath) &&
                (File.GetAttributes(fullPath) & (FileAttributes.Directory | FileAttributes.ReparsePoint | FileAttributes.Device)) != 0)
                throw new ArgumentException("A regular file is required.", nameof(fullPath));
        }
        /// <summary>媒体ファイル内の参照範囲がヘッダー以降に収まるか検証する。</summary>
        private void CheckRange(long offset, long size)
        {
            if (offset < HeaderSize || size < 0 || offset > stream.Length || size > stream.Length - offset)
                throw new InvalidDataException("Invalid virtual tape offset.");
        }
        /// <summary>新規媒体の識別子、バージョン、容量を書き込む。</summary>
        private void WriteHeader()
        {
            Span<byte> header = stackalloc byte[HeaderSize];
            header.Clear();
            BinaryPrimitives.WriteInt64LittleEndian(header, HeaderMagic);
            BinaryPrimitives.WriteInt32LittleEndian(header.Slice(8), 1);
            BinaryPrimitives.WriteInt64LittleEndian(header.Slice(16), capacity);
            BinaryPrimitives.WriteInt64LittleEndian(header.Slice(24), HeaderGuard);
            stream.Write(header);
        }
        /// <summary>新しい索引状態とチェックサムをコミットレコードに書き込む。</summary>
        private void WriteCommit(long newRoot, long newCount, long newUsed)
        {
            Span<byte> commit = stackalloc byte[CommitSize];
            commit.Clear();
            BinaryPrimitives.WriteInt64LittleEndian(commit, CommitMagic);
            BinaryPrimitives.WriteInt64LittleEndian(commit.Slice(8), newRoot);
            BinaryPrimitives.WriteInt64LittleEndian(commit.Slice(16), newCount);
            BinaryPrimitives.WriteInt64LittleEndian(commit.Slice(24), newUsed);
            BinaryPrimitives.WriteInt64LittleEndian(commit.Slice(32), checked(stream.Position + CommitSize));
            BinaryPrimitives.WriteInt64LittleEndian(commit.Slice(40), capacity);
            SHA256.HashData(commit.Slice(0, 48), commit.Slice(48, DigestSize));
            stream.Write(commit);
        }
        /// <summary>既存媒体のヘッダーと最終コミットを検証し、索引状態を読み込む。</summary>
        private void LoadMedium()
        {
            if (stream.Length < HeaderSize + CommitSize) throw new InvalidDataException("Incomplete virtual tape.");
            Span<byte> header = stackalloc byte[HeaderSize];
            stream.ReadExactly(header);
            long storedCapacity = BinaryPrimitives.ReadInt64LittleEndian(header.Slice(16));
            if (BinaryPrimitives.ReadInt64LittleEndian(header) != HeaderMagic ||
                BinaryPrimitives.ReadInt32LittleEndian(header.Slice(8)) != 1 ||
                BinaryPrimitives.ReadInt32LittleEndian(header.Slice(12)) != 0 ||
                storedCapacity < 0 || (capacity != 0 && storedCapacity != capacity) ||
                BinaryPrimitives.ReadInt64LittleEndian(header.Slice(24)) != HeaderGuard)
                throw new InvalidDataException("Invalid medium header or capacity mismatch.");
            capacity = storedCapacity;
            Span<byte> commit = stackalloc byte[CommitSize];
            stream.Position = stream.Length - CommitSize;
            stream.ReadExactly(commit);
            Span<byte> digest = stackalloc byte[DigestSize];
            SHA256.HashData(commit.Slice(0, 48), digest);
            root = BinaryPrimitives.ReadInt64LittleEndian(commit.Slice(8));
            count = BinaryPrimitives.ReadInt64LittleEndian(commit.Slice(16));
            used = BinaryPrimitives.ReadInt64LittleEndian(commit.Slice(24));
            if (BinaryPrimitives.ReadInt64LittleEndian(commit) != CommitMagic ||
                BinaryPrimitives.ReadInt64LittleEndian(commit.Slice(32)) != stream.Length ||
                BinaryPrimitives.ReadInt64LittleEndian(commit.Slice(40)) != capacity ||
                !CryptographicOperations.FixedTimeEquals(digest, commit.Slice(48)) ||
                count < 0 || count > int.MaxValue || used < 0 || used > capacity ||
                (count == 0 ? root != 0 || used != 0 : root == 0))
                throw new InvalidDataException("Corrupt or interrupted virtual tape commit.");
            if (count != 0 && GetEntry(count - 1).UsedAfter != used)
                throw new InvalidDataException("Inconsistent virtual tape index.");
        }
        /// <summary>破棄済みまたは故障状態を Win32 エラーコードに変換する。</summary>
        private int Availability() => disposed ? InvalidHandle : faulted ? IoDevice : Success;
        /// <summary>媒体が破棄済みまたは故障状態なら例外を送出する。</summary>
        private void ThrowIfUnavailable()
        {
            if (disposed) throw new ObjectDisposedException(nameof(VirtualTapeBackend));
            if (faulted) throw new IOException("The virtual tape is in a failed state.");
        }
    }
}