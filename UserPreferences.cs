using System.Text.Json;

namespace SasahasoftTapeTestTool
{
    /// <summary>次回起動時に復元するドライブ選択情報。</summary>
    internal sealed class UserPreferences
    {
        /// <summary>設定ファイルの形式バージョン。</summary>
        public required int Version { get; init; }
        /// <summary>模擬ドライブを選択しているかを示す。</summary>
        public required bool UseVirtualTape { get; init; }
        /// <summary>物理テープドライブの番号。</summary>
        public required int DriveIndex { get; init; }
        /// <summary>模擬媒体の選択に最後に使ったフォルダ。</summary>
        public required string? VirtualTapeDirectory { get; init; }
    }

    /// <summary>ユーザーごとのドライブ選択情報を保存する。</summary>
    internal sealed class UserPreferencesStore
    {
        /// <summary>ユーザー設定を保存する JSON ファイルのパス。</summary>
        private readonly string _path;

        /// <summary>設定ファイルの保存先を指定する。</summary>
        internal UserPreferencesStore(string path) => _path = path;

        /// <summary>現在のユーザーのローカル設定フォルダを使用する。</summary>
        internal static UserPreferencesStore CreateDefault() => new(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SasahasoftTapeTestTool", "preferences.json"));

        /// <summary>設定ファイルがない場合は null を返し、不正な設定は例外として通知する。</summary>
        internal UserPreferences? Load()
        {
            using var stream = OpenForRead();
            if (stream is null) return null;
            var preferences = JsonSerializer.Deserialize<UserPreferences>(stream)
                ?? throw new InvalidDataException("設定ファイルが空です。");
            if (preferences.Version != 1 || preferences.DriveIndex < 0 ||
                (preferences.VirtualTapeDirectory is not null &&
                 !Path.IsPathFullyQualified(preferences.VirtualTapeDirectory)))
                throw new InvalidDataException("設定ファイルの内容が不正か、未対応のバージョンです。");
            return preferences;
        }

        /// <summary>設定ファイルを開き、存在しない場合は null を返す。</summary>
        private FileStream? OpenForRead()
        {
            try { return new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read); }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
        }

        /// <summary>一時ファイルへの書き込みが完了してから設定ファイルを置き換える。</summary>
        internal void Save(UserPreferences preferences)
        {
            var directory = Path.GetDirectoryName(_path)
                ?? throw new InvalidOperationException("設定ファイルの保存先が不正です。");
            Directory.CreateDirectory(directory);
            var temporaryPath = Path.Combine(directory, $"preferences.{Guid.NewGuid():N}.tmp");
            try
            {
                using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    JsonSerializer.Serialize(stream, preferences);
                    stream.Flush(flushToDisk: true);
                }
                File.Move(temporaryPath, _path, overwrite: true);
            }
            finally
            {
                if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
            }
        }
    }
}
