using System.Formats.Tar;
using System.Security;

namespace SasahasoftTapeTestTool
{
    public partial class Form1
    {
        private sealed record DiskFailure(DateTime Time, string Operation, string Path, string ExceptionType, string Reason, bool Skipped);
        private readonly List<DiskFailure> _diskFailures = new();

        private static bool IsAccessDenied(Exception exception)
            => exception is UnauthorizedAccessException or SecurityException;

        private void RecordDiskFailure(string operation, string path, Exception exception, bool skipped)
        {
            if (InvokeRequired)
            {
                Invoke(new Action(() => RecordDiskFailure(operation, path, exception, skipped)));
                return;
            }

            var failure = new DiskFailure(DateTime.Now, operation, path, exception.GetType().FullName ?? exception.GetType().Name, exception.Message, skipped);
            _diskFailures.Add(failure);
            if (skipped && _ioStatusSnapshot is not null) _ioStatusSnapshot.HasSkippedFiles = true;
            textBoxDiskFailures.AppendText($"[{failure.Time:yyyy-MM-dd HH:mm:ss}] {failure.Operation} {(failure.Skipped ? "スキップ" : "失敗")}: {failure.Path}{Environment.NewLine}{failure.ExceptionType}: {failure.Reason}{Environment.NewLine}");
        }

        private static void CreateArchiveWithAccessSkipping(string sourceDirectory, Stream output, Action<string, Exception, bool> report, CancellationToken token)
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
                    writer.WriteEntry(path, name);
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
                        try { writer.WriteEntry(child, childName); }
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
                            var entry = new PaxTarEntry(TarEntryType.RegularFile, childName)
                            {
                                DataStream = input,
                                ModificationTime = File.GetLastWriteTimeUtc(child)
                            };
                            writer.WriteEntry(entry);
                        }
                    }
                }
            }
        }

        private sealed class ArchiveOutputException(Exception inner) : Exception($"アーカイブ出力に失敗しました: {inner.Message}", inner);

        private sealed class ArchiveOutputStream(Stream output) : Stream
        {
            public override bool CanRead => false;
            public override bool CanSeek => false;
            public override bool CanWrite => true;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush()
            {
                try { output.Flush(); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException) { throw new ArchiveOutputException(ex); }
            }
            public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
            public override void Write(ReadOnlySpan<byte> buffer)
            {
                try { output.Write(buffer); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException) { throw new ArchiveOutputException(ex); }
            }
            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
        }

        private sealed class ReportedReadStream(Stream inner, string path, Action<string, Exception, bool> report) : Stream
        {
            public override bool CanRead => inner.CanRead;
            public override bool CanSeek => inner.CanSeek;
            public override bool CanWrite => false;
            private T Track<T>(Func<T> operation)
            {
                try { return operation(); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
                {
                    report(path, ex, false);
                    throw;
                }
            }
            public override long Length => Track(() => inner.Length);
            public override long Position { get => Track(() => inner.Position); set => Track(() => inner.Position = value); }
            public override void Flush() => inner.Flush();
            public override long Seek(long offset, SeekOrigin origin) => Track(() => inner.Seek(offset, origin));
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override int Read(byte[] buffer, int offset, int count)
            {
                try { return inner.Read(buffer, offset, count); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
                {
                    report(path, ex, false);
                    throw;
                }
            }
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
