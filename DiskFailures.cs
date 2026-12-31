using System.Formats.Tar;
using System.Security;

namespace SasahasoftTapeTestTool
{
    internal static class DiskFailures
    {
        internal sealed record DiskFailure(DateTime Time, string Operation, string Path, string ExceptionType, string Reason, bool Skipped);

        /// <summary>スキップ対象となるアクセス拒否の例外かを判定する。</summary>
        internal static bool IsAccessDenied(Exception exception)
            => exception is UnauthorizedAccessException or SecurityException;

        /// <summary>アクセス拒否の一部を報告してスキップしながら、必要に応じて ACL 付き PAX アーカイブを生成する。</summary>
        internal static void CreateArchiveWithAccessSkipping(string sourceDirectory, Stream output, Action<string, Exception, bool> report, CancellationToken token, bool includeAcl = false)
        {
            var fullPath = Path.GetFullPath(sourceDirectory);
            var rootName = Path.GetFileName(Path.TrimEndingDirectorySeparator(fullPath));
            if (string.IsNullOrEmpty(rootName))
            {
                var root = fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                var lastSeparator = root.LastIndexOfAny([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]);
                rootName = root[(lastSeparator + 1)..].TrimEnd(':');
                if (string.IsNullOrEmpty(rootName))
                {
                    throw new IOException($"保存元のアーカイブ名を決定できません: {fullPath}");
                }
            }

            if (includeAcl)
            {
                try
                {
                    if ((File.GetAttributes(fullPath) & FileAttributes.ReparsePoint) != 0)
                        throw new IOException($"ACL 対応ではリンクや再解析ポイントを保存できません: {fullPath}");
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
                {
                    report(fullPath, ex, false);
                    throw;
                }
            }

            using var guardedOutput = new ArchiveOutputStream(output);
            using var writer = new TarWriter(guardedOutput, TarEntryFormat.Pax, leaveOpen: true);
            AddDirectory(fullPath, rootName, isRoot: true);

            void AddDirectory(string path, string name, bool isRoot)
            {
                token.ThrowIfCancellationRequested();
                string[] entries;
                try
                {
                    entries = Directory.GetFileSystemEntries(path);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
                {
                    var skip = !isRoot && IsAccessDenied(ex);
                    report(path, ex, skip);
                    if (skip) return;
                    throw;
                }

                try
                {
                    if (includeAcl)
                    {
                        var entry = new PaxTarEntry(TarEntryType.Directory, name, NtfsAclMetadata.Capture(path, isDirectory: true))
                        {
                            ModificationTime = Directory.GetLastWriteTimeUtc(path)
                        };
                        writer.WriteEntry(entry);
                    }
                    else
                    {
                        writer.WriteEntry(path, name);
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
                {
                    report(path, ex, false);
                    throw;
                }

                foreach (var child in entries)
                {
                    token.ThrowIfCancellationRequested();
                    var childName = name + "/" + Path.GetFileName(child);
                    FileAttributes attributes;
                    try
                    {
                        attributes = File.GetAttributes(child);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
                    {
                        var skip = IsAccessDenied(ex);
                        report(child, ex, skip);
                        if (skip) continue;
                        throw;
                    }

                    if ((attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        try
                        {
                            if (includeAcl)
                                throw new IOException($"ACL 対応ではリンクや再解析ポイントを保存できません: {child}");
                            writer.WriteEntry(child, childName);
                        }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
                        {
                            report(child, ex, false);
                            throw;
                        }
                    }
                    else if ((attributes & FileAttributes.Directory) != 0)
                    {
                        AddDirectory(child, childName, isRoot: false);
                    }
                    else
                    {
                        FileStream file;
                        try
                        {
                            file = new FileStream(child, FileMode.Open, FileAccess.Read, FileShare.Read);
                        }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
                        {
                            var skip = IsAccessDenied(ex);
                            report(child, ex, skip);
                            if (skip) continue;
                            throw;
                        }

                        using (file)
                        using (var input = new ReportedReadStream(file, child, report))
                        {
                            PaxTarEntry entry;
                            try
                            {
                                entry = includeAcl
                                    ? new PaxTarEntry(TarEntryType.RegularFile, childName, NtfsAclMetadata.Capture(child, isDirectory: false))
                                    : new PaxTarEntry(TarEntryType.RegularFile, childName);
                            }
                            catch (IOException ex)
                            {
                                report(child, ex, false);
                                throw;
                            }
                            entry.DataStream = input;
                            entry.ModificationTime = File.GetLastWriteTimeUtc(child);
                            writer.WriteEntry(entry);
                        }
                    }
                }
            }
        }

        private sealed class ArchiveOutputException(Exception inner) : Exception($"アーカイブ出力に失敗しました: {inner.Message}", inner);

        private sealed class ArchiveOutputStream(Stream output) : Stream
        {
            /// <inheritdoc />
            public override bool CanRead => false;
            /// <inheritdoc />
            public override bool CanSeek => false;
            /// <inheritdoc />
            public override bool CanWrite => true;
            /// <inheritdoc />
            public override long Length => throw new NotSupportedException();
            /// <inheritdoc />
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            /// <inheritdoc />
            public override void Flush()
            {
                try { output.Flush(); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException) { throw new ArchiveOutputException(ex); }
            }
            /// <inheritdoc />
            public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
            /// <inheritdoc />
            public override void Write(ReadOnlySpan<byte> buffer)
            {
                try { output.Write(buffer); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException) { throw new ArchiveOutputException(ex); }
            }
            /// <inheritdoc />
            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            /// <inheritdoc />
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            /// <inheritdoc />
            public override void SetLength(long value) => throw new NotSupportedException();
        }

        internal class ReportedReadStream(Stream inner, string path, Action<string, Exception, bool> report) : Stream
        {
            /// <inheritdoc />
            public override bool CanRead => inner.CanRead;
            /// <inheritdoc />
            public override bool CanSeek => inner.CanSeek;
            /// <inheritdoc />
            public override bool CanWrite => false;
            /// <summary>読取元の処理を実行し、ディスク障害を報告して再送出する。</summary>
            private T Track<T>(Func<T> operation)
            {
                try { return operation(); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
                {
                    report(path, ex, false);
                    throw;
                }
            }
            /// <inheritdoc />
            public override long Length => Track(() => inner.Length);
            /// <inheritdoc />
            public override long Position { get => Track(() => inner.Position); set => Track(() => inner.Position = value); }
            /// <inheritdoc />
            public override void Flush() => inner.Flush();
            /// <inheritdoc />
            public override long Seek(long offset, SeekOrigin origin) => Track(() => inner.Seek(offset, origin));
            /// <inheritdoc />
            public override void SetLength(long value) => throw new NotSupportedException();
            /// <inheritdoc />
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            /// <inheritdoc />
            public override int Read(byte[] buffer, int offset, int count)
            {
                try { return inner.Read(buffer, offset, count); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
                {
                    report(path, ex, false);
                    throw;
                }
            }
            /// <inheritdoc />
            public override int Read(Span<byte> buffer)
            {
                try { return inner.Read(buffer); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
                {
                    report(path, ex, false);
                    throw;
                }
            }
        }
    }
}
