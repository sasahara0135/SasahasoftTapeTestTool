using System.Formats.Tar;
using System.Security;
using System.Security.AccessControl;

namespace SasahasoftTapeTestTool
{
    internal static class NtfsAclMetadata
    {
        /// <summary>DACL を格納する PAX 属性名。</summary>
        internal const string AttributeName = "Sasahasoft.ntfs.dacl.v1";
        /// <summary>Base64 とヘッダーを含める保存可能な DACL の最大文字数。</summary>
        private const int MaximumEncodedLength = 100_000;

        /// <summary>ファイルまたはフォルダの DACL を PAX 属性として格納できる形式にする。</summary>
        internal static KeyValuePair<string, string>[] Capture(string path, bool isDirectory)
        {
            try
            {
                FileSystemSecurity security = isDirectory
                    ? new DirectoryInfo(path).GetAccessControl(AccessControlSections.Access)
                    : new FileInfo(path).GetAccessControl(AccessControlSections.Access);
                return [new(AttributeName, Convert.ToBase64String(security.GetSecurityDescriptorBinaryForm()))];
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or NotSupportedException)
            {
                throw new IOException($"ACL の取得に失敗しました: {path}", ex);
            }
        }

        /// <summary>PAX 属性から DACL を読み出し、欠落や不正なセキュリティ記述子を拒否する。</summary>
        internal static string Read(TarEntry entry, string path)
        {
            if (entry is not PaxTarEntry pax || !pax.ExtendedAttributes.TryGetValue(AttributeName, out var value))
                throw new IOException($"ACL 情報がないため復元できません。ACL 対応を無効にして再試行してください: {path}");
            if (value.Length == 0 || value.Length > MaximumEncodedLength)
                throw new IOException($"ACL 情報の長さが不正です: {path}");
            try
            {
                var descriptor = new RawSecurityDescriptor(Convert.FromBase64String(value), 0);
                if ((descriptor.ControlFlags & ControlFlags.DiscretionaryAclPresent) == 0)
                    throw new IOException($"ACL 情報に DACL がありません: {path}");
            }
            catch (Exception ex) when (ex is FormatException or ArgumentException or IndexOutOfRangeException or OverflowException)
            {
                throw new IOException($"ACL 情報が不正です: {path}", ex);
            }
            return value;
        }

        /// <summary>保存された DACL を復元先に適用し、所有者や監査設定は変更しない。</summary>
        internal static void Apply(string path, bool isDirectory, string encoded)
        {
            try
            {
                var bytes = Convert.FromBase64String(encoded);
                FileSystemSecurity security = isDirectory ? new DirectorySecurity() : new FileSecurity();
                security.SetSecurityDescriptorBinaryForm(bytes, AccessControlSections.Access);
                if (security is DirectorySecurity directory)
                    new DirectoryInfo(path).SetAccessControl(directory);
                else
                    new FileInfo(path).SetAccessControl((FileSecurity)security);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or ArgumentException or FormatException or InvalidOperationException or NotSupportedException)
            {
                throw new IOException($"ACL の復元に失敗しました: {path}", ex);
            }
        }

        /// <summary>継承の反映後に実際の DACL と保存時の DACL を比較する。</summary>
        internal static void Verify(string path, bool isDirectory, string encoded)
        {
            try
            {
                var expected = new RawSecurityDescriptor(Convert.FromBase64String(encoded), 0)
                    .GetSddlForm(AccessControlSections.Access);
                FileSystemSecurity actual = isDirectory
                    ? new DirectoryInfo(path).GetAccessControl(AccessControlSections.Access)
                    : new FileInfo(path).GetAccessControl(AccessControlSections.Access);
                if (!string.Equals(expected, actual.GetSecurityDescriptorSddlForm(AccessControlSections.Access), StringComparison.Ordinal))
                    throw new IOException($"復元後の ACL が保存時と一致しません。復元先の親フォルダからの継承などを確認してください: {path}");
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or ArgumentException or FormatException or InvalidOperationException or NotSupportedException)
            {
                throw new IOException($"復元後の ACL を検証できません: {path}", ex);
            }
        }
    }
}
