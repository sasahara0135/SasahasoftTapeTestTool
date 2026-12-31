using System.ComponentModel;
using System.Formats.Tar;
using System.Runtime.InteropServices;
using System.Security;

namespace SasahasoftTapeTestTool
{
    internal static class ArchiveExtraction
    {
        /// <summary>
        /// tarをエントリ単位でストリーミング展開する(既存ファイルは上書き)。
        /// エントリの展開先のアクセス拒否(<see cref="UnauthorizedAccessException"/> / <see cref="SecurityException"/>)だけを
        /// 通知してスキップする。展開先の <see cref="IOException"/> と展開先フォルダ自体の作成失敗は通知後に再送出し、
        /// 読取元の失敗は通知せず <see cref="ArchiveReadException"/> として送出する。
        /// 展開先より下の既存のシンボリックリンク/ジャンクションを経由した書き込みは拒否する。
        /// </summary>
        /// <param name="archiveStream">非圧縮tarのストリーム。呼び出し元が破棄する。</param>
        /// <param name="destinationDirectoryPath">展開先フォルダ。存在しない場合は作成する。</param>
        /// <param name="reportFailure">展開先フルパス、例外、スキップして継続するか(false の場合は直後に例外を送出)を受け取る。</param>
        /// <param name="cancellationToken">キャンセル通知。</param>
        internal static void ExtractArchiveEntries(
            Stream archiveStream,
            string destinationDirectoryPath,
            Action<string, Exception, bool> reportFailure,
            CancellationToken cancellationToken,
            bool restoreAcl = false)
        {
            ArgumentNullException.ThrowIfNull(archiveStream);
            ArgumentNullException.ThrowIfNull(reportFailure);
            cancellationToken.ThrowIfCancellationRequested();

            var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(destinationDirectoryPath));
            try
            {
                Directory.CreateDirectory(root);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
            {
                reportFailure(root, ex, false);
                throw;
            }

            var deniedPaths = new Dictionary<string, Exception>(StringComparer.OrdinalIgnoreCase);
            var directoryTimes = new Dictionary<string, DateTimeOffset>(StringComparer.OrdinalIgnoreCase);
            var directoryAcls = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var appliedAcls = new Dictionary<string, (bool IsDirectory, string Acl)>(StringComparer.OrdinalIgnoreCase);
            using var reader = new TarReader(new ArchiveSourceStream(archiveStream, cancellationToken), leaveOpen: true);
            while (reader.GetNextEntry(copyData: false) is { } entry)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (entry.EntryType == TarEntryType.GlobalExtendedAttributes)
                {
                    continue;
                }

                var path = ResolveEntryPath(root, root, SanitizeEntryName(entry.Name));
                var isDirectory = entry.EntryType is TarEntryType.Directory;
                if (string.Equals(path, root, StringComparison.OrdinalIgnoreCase))
                {
                    if (isDirectory && !restoreAcl)
                    {
                        continue;
                    }

                    throw new IOException($"tarエントリが展開先フォルダ自体を指しています: {entry.Name}");
                }

                try
                {
                    // リンクエントリは既存の末尾リンク自体を置き換えるだけなので、末尾を辿らない。
                    EnsureNoLinkInPath(root, path, includeLast: entry.EntryType is not (TarEntryType.SymbolicLink or TarEntryType.HardLink));
                    if (restoreAcl && entry.EntryType is not (TarEntryType.Directory or TarEntryType.RegularFile or TarEntryType.V7RegularFile))
                        throw new IOException($"ACL 対応ではこの種類のエントリを復元できません: {entry.Name}");
                    var acl = restoreAcl ? NtfsAclMetadata.Read(entry, path) : null;
                    if (isDirectory)
                    {
                        Directory.CreateDirectory(path);
                        directoryTimes[path] = entry.ModificationTime;
                        if (acl is not null)
                        {
                            directoryAcls[path] = acl;
                            appliedAcls[path] = (true, acl);
                        }
                        continue;
                    }

                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    switch (entry.EntryType)
                    {
                        case TarEntryType.SymbolicLink:
                            EnsureLinkTargetStaysInside(root, path, entry.LinkName);
                            DeleteExistingFile(path);
                            File.CreateSymbolicLink(path, entry.LinkName);
                            break;

                        case TarEntryType.HardLink:
                            var target = ResolveEntryPath(root, root, SanitizeEntryName(entry.LinkName));
                            // 上書きを拒否された古いファイルへリンクしないよう、リンク側も失敗扱いにする。
                            if (deniedPaths.TryGetValue(target, out var targetFailure))
                            {
                                throw new UnauthorizedAccessException($"ハードリンクのリンク先を展開できなかったため作成しません: {path}", targetFailure);
                            }

                            // リンクそのものへのハードリンクは、相対リンク先が展開先外へずれるため拒否する。
                            EnsureNoLinkInPath(root, target, includeLast: true);
                            if (!File.Exists(target) || string.Equals(path, target, StringComparison.OrdinalIgnoreCase))
                            {
                                throw new IOException($"ハードリンクのリンク先が不正です: {entry.Name} -> {entry.LinkName}");
                            }

                            DeleteExistingFile(path);
                            CreateArchiveHardLink(path, target);
                            break;

                        default:
                            entry.ExtractToFile(path, overwrite: true);
                            if (acl is not null)
                            {
                                NtfsAclMetadata.Apply(path, isDirectory: false, acl);
                                appliedAcls[path] = (false, acl);
                            }
                            break;
                    }
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException)
                {
                    deniedPaths[path] = ex;
                    reportFailure(path, ex, true);
                }
                catch (IOException ex)
                {
                    reportFailure(path, ex, false);
                    throw;
                }
            }

            // 配下の作成で更新日時が変わるため、ディレクトリの日時は最後に深い順で設定する。
            foreach (var (path, time) in directoryTimes.OrderByDescending(item => item.Key.Length))
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    EnsureNoLinkInPath(root, path, includeLast: true);
                    Directory.SetLastWriteTime(path, time.LocalDateTime);
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException)
                {
                    reportFailure(path, ex, true);
                }
                catch (IOException ex)
                {
                    reportFailure(path, ex, false);
                    throw;
                }
            }
            foreach (var (path, acl) in directoryAcls.OrderByDescending(item => item.Key.Length))
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    EnsureNoLinkInPath(root, path, includeLast: true);
                    NtfsAclMetadata.Apply(path, isDirectory: true, acl);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
                {
                    reportFailure(path, ex, false);
                    throw;
                }
            }

            foreach (var (path, acl) in appliedAcls)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    EnsureNoLinkInPath(root, path, includeLast: true);
                    NtfsAclMetadata.Verify(path, acl.IsDirectory, acl.Acl);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
                {
                    reportFailure(path, ex, false);
                    throw;
                }
            }
        }

        /// <summary>Windowsで使えない文字を、標準のtar展開と同様に '_' へ置換する。</summary>
        private static string SanitizeEntryName(string name)
        {
            if (string.IsNullOrEmpty(name) || Path.IsPathRooted(name))
            {
                throw new IOException($"tarエントリのパスが空か、絶対パスです: {name}");
            }

            return string.Create(name.Length, name, static (destination, source) =>
            {
                for (var i = 0; i < source.Length; i++)
                {
                    destination[i] = source[i] < ' ' || "\"*:<>?|".Contains(source[i]) ? '_' : source[i];
                }
            });
        }

        /// <summary>エントリ名を展開先の絶対パスに変換し、範囲外や不正なパス要素を拒否する。</summary>
        private static string ResolveEntryPath(string root, string baseDirectory, string relativePath)
        {
            // Windowsが末尾の '.' や空白を除去して別のパスになる名前は拒否する。
            if (relativePath.Split('/', '\\').Any(part => part is not ("." or "..") && (part.EndsWith('.') || part.EndsWith(' '))))
            {
                throw new IOException($"tarエントリに使用できないパス要素があります: {relativePath}");
            }

            var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Join(baseDirectory, relativePath)));
            EnsureInsideRoot(root, path);
            return path;
        }

        /// <summary>指定パスが展開先ルート自身またはその配下にあることを確認する。</summary>
        private static void EnsureInsideRoot(string root, string path)
        {
            var prefix = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
            if (!string.Equals(path, root, StringComparison.OrdinalIgnoreCase) && !path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                throw new IOException($"tarエントリが展開先フォルダの外を指しています: {path}");
            }
        }

        /// <summary>展開先までの経路に既存のリンクが含まれていないことを確認する。</summary>
        private static void EnsureNoLinkInPath(string root, string path, bool includeLast)
        {
            var current = includeLast ? path : Path.GetDirectoryName(path);
            while (current is not null && current.Length > root.Length)
            {
                if (new FileInfo(current).LinkTarget is not null)
                {
                    throw new IOException($"展開先内のリンクを経由する展開は安全のため中止しました: {current}");
                }

                current = Path.GetDirectoryName(current);
            }
        }

        /// <summary>シンボリックリンクの参照先が安全な形式で展開先内を指すか検証する。</summary>
        private static void ValidateSymbolicLinkTarget(string root, string linkPath, string target)
        {
            var isAbsolute = Path.IsPathFullyQualified(target);
            var parts = target.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
            // 名前の後の ".." は、途中のリンクによって字面と異なる場所へ解決され得る。
            var relativeParts = parts.SkipWhile(part => !isAbsolute && part is "." or "..");
            if (string.IsNullOrEmpty(target) || (!isAbsolute && Path.IsPathRooted(target)) || relativeParts.Contains(".."))
            {
                throw new IOException($"安全でないシンボリックリンクです: {linkPath} -> {target}");
            }

            if (isAbsolute)
            {
                EnsureInsideRoot(root, Path.GetFullPath(target));
            }
            else
            {
                _ = ResolveEntryPath(root, Path.GetDirectoryName(linkPath)!, target);
            }
        }

        /// <summary>リンク先の経路にある既存リンクを順に辿り、展開先の外へ出ないことを確認する。</summary>
        private static void EnsureLinkTargetStaysInside(string root, string linkPath, string target)
        {
            ValidateSymbolicLinkTarget(root, linkPath, target);
            var path = Path.GetFullPath(target, Path.GetDirectoryName(linkPath)!);
            for (var hops = 0; hops < 40; hops++)
            {
                var relative = Path.GetRelativePath(root, path);
                if (relative == ".")
                {
                    return;
                }

                var parts = relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
                var current = root;
                var followed = false;
                for (var i = 0; i < parts.Length && !followed; i++)
                {
                    current = Path.Join(current, parts[i]);
                    if (new FileInfo(current).LinkTarget is not { } next)
                    {
                        continue;
                    }

                    // ボリュームのマウントポイントは相対パスに見えるため、明示的に拒否する。
                    if (next.StartsWith("Volume{", StringComparison.OrdinalIgnoreCase))
                    {
                        throw new IOException($"安全でないマウントポイントです: {current}");
                    }

                    ValidateSymbolicLinkTarget(root, current, next);
                    path = Path.GetFullPath(next, Path.GetDirectoryName(current)!);
                    path = Path.Join([path, .. parts[(i + 1)..]]);
                    followed = true;
                }

                if (!followed)
                {
                    return;
                }
            }

            throw new IOException($"シンボリックリンクが循環しているか深すぎます: {linkPath} -> {target}");
        }

        /// <summary>リンク作成の妨げになる既存ファイルまたはリンクを削除する。</summary>
        private static void DeleteExistingFile(string path)
        {
            // File.Deleteはディレクトリに対してアクセス拒否を返すため、種類の不一致は先に区別する。
            if (Directory.Exists(path))
            {
                throw new IOException($"同名のディレクトリがあるため展開できません: {path}");
            }

            File.Delete(path);
        }

        /// <summary>復元先にハードリンクを作成し、OS のエラーを通知する。</summary>
        private static void CreateArchiveHardLink(string path, string target)
        {
            static string Extended(string value) => value.Length < 260 || value.StartsWith(@"\\?\", StringComparison.Ordinal)
                ? value
                : value.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + value[2..] : @"\\?\" + value;

            if (!CreateHardLinkNative(Extended(path), Extended(target), nint.Zero))
            {
                var error = Marshal.GetLastWin32Error();
                var cause = new Win32Exception(error);
                const int errorAccessDenied = 5;
                if (error == errorAccessDenied)
                {
                    throw new UnauthorizedAccessException($"ハードリンクを作成できません: {path}", cause);
                }

                throw new IOException($"ハードリンクを作成できません: {path} ({cause.Message})", cause);
            }
        }

        /// <summary>Windows 上にハードリンクを作成する Win32 API。</summary>
        [DllImport("kernel32.dll", EntryPoint = "CreateHardLinkW", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CreateHardLinkNative(string fileName, string existingFileName, nint securityAttributes);

        /// <summary>アーカイブの読取元(テープ/一時ファイル)の失敗。展開先の失敗と区別するため IOException を継承しない。</summary>
        private sealed class ArchiveReadException(Exception innerException)
            : Exception($"アーカイブの読み込みに失敗しました。{innerException.Message}", innerException);

        /// <summary>読取元の例外が、展開先の失敗として扱われないようにする。</summary>
        private sealed class ArchiveSourceStream(Stream source, CancellationToken cancellationToken) : Stream
        {
            /// <inheritdoc />
            public override bool CanRead => true;
            /// <inheritdoc />
            public override bool CanSeek => false;
            /// <inheritdoc />
            public override bool CanWrite => false;
            /// <inheritdoc />
            public override long Length => throw new NotSupportedException();
            /// <inheritdoc />
            public override long Position
            {
                get => throw new NotSupportedException();
                set => throw new NotSupportedException();
            }

            /// <inheritdoc />
            public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

            /// <inheritdoc />
            public override int Read(Span<byte> buffer)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    return source.Read(buffer);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
                {
                    throw new ArchiveReadException(ex);
                }
            }

            /// <inheritdoc />
            public override void Flush() => throw new NotSupportedException();
            /// <inheritdoc />
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            /// <inheritdoc />
            public override void SetLength(long value) => throw new NotSupportedException();
            /// <inheritdoc />
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }
    }
}
