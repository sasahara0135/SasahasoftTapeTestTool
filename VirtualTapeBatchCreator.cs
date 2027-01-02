using System.Globalization;

namespace SasahasoftTapeTestTool
{
    /// <summary>既存の媒体形式を使って連番の空媒体を作成する。</summary>
    internal static class VirtualTapeBatchCreator
    {
        /// <summary>一括作成で許可する模擬媒体ファイルの最大数。</summary>
        internal const int MaximumCount = 10000;

        internal static string[] GetPaths(string directory, string prefix, int count)
        {
            if (string.IsNullOrWhiteSpace(directory) || !Path.IsPathFullyQualified(directory))
                throw new ArgumentException("保存フォルダを指定してください。");
            if (!Directory.Exists(directory))
                throw new DirectoryNotFoundException("保存フォルダが存在しません。");
            if (string.IsNullOrWhiteSpace(prefix) || prefix.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                prefix.EndsWith(' ') || prefix.EndsWith('.'))
                throw new ArgumentException("ファイル名に使用できるプリフィックスを入力してください。");
            if (count < 1 || count > MaximumCount)
                throw new ArgumentOutOfRangeException(nameof(count));

            var digits = Math.Max(3, count.ToString(CultureInfo.InvariantCulture).Length);
            var paths = new string[count];
            for (var i = 0; i < count; i++)
                paths[i] = Path.Combine(directory, prefix + (i + 1).ToString("D" + digits, CultureInfo.InvariantCulture) + ".sttape");
            return paths;
        }

        internal static int Create(string[] paths, long capacity, CancellationToken token, Action<int> progress)
        {
            if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity));
            foreach (var path in paths)
            {
                token.ThrowIfCancellationRequested();
                if (File.Exists(path) || Directory.Exists(path))
                    throw new IOException($"既に存在するため作成できません: {path}");
            }

            var completed = 0;
            foreach (var path in paths)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    using var tape = new VirtualTapeBackend(path, capacity, createNew: true);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
                {
                    throw new IOException($"{completed} 本作成後に失敗しました: {path}\n作成途中のファイルが残っている場合があります。", ex);
                }
                completed++;
                progress(completed);
            }
            return completed;
        }
    }
}
