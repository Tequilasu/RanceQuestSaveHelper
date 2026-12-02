using System;
using System.IO;
using System.Text;

namespace RanceQuestSaveHelper
{
    internal static class GamePatch
    {
        private const string PreviousPatchHash = "63BEFF3BAD3E15345D9DF1B9D7D3C131A23BC11D9B28480F2196B76E50161646";
        private const string PreviousPatchHash2 = "2C736BDF3B9BE1A571C74AA60014BAE61C90D09B7BC5590B444A3D43DEA3AFA8";

        private static string Backup(InstallPaths paths) { return Path.Combine(paths.Directory, InstallPaths.OriginalName); }
        private static string Marker(InstallPaths paths) { return Path.Combine(paths.Directory, InstallPaths.MarkerName); }

        public static void Apply(InstallPaths paths, Stream delta)
        {
            byte[] current = File.ReadAllBytes(paths.Ain);
            string currentHash = AinDelta.Hash(current);
            string backupPath = Backup(paths);
            byte[] original = File.Exists(backupPath) ? File.ReadAllBytes(backupPath) : current;
            if (AinDelta.Hash(original) != AinDelta.OriginalHash)
                throw new IOException("这份 AIN 不是受支持的哈尼喵汉化 2.082 构建，或原版备份校验失败。");
            if (!CanReplace(paths, currentHash))
                throw new IOException("检测到其他补丁或脚本版本。请先恢复这份游戏对应的干净原版。");
            byte[] patched = AinDelta.Apply(original, delta);
            if (!File.Exists(backupPath)) AtomicWrite(backupPath, original);
            string patchHash = AinDelta.Hash(patched);
            if (currentHash != patchHash) AtomicWrite(paths.Ain, patched);
            AtomicWrite(Marker(paths), Encoding.UTF8.GetBytes(patchHash));
        }

        public static void Restore(InstallPaths paths)
        {
            Restore(paths, OriginalForRestore(paths));
        }

        public static void Restore(InstallPaths paths, byte[] original)
        {
            if (original != null) AtomicWrite(paths.Ain, original);
            if (original != null || File.Exists(Marker(paths)))
            {
                if (Directory.Exists(paths.LiveSave))
                {
                    File.Delete(Path.Combine(paths.LiveSave, "rqs-boot-normal.flag"));
                    File.Delete(Path.Combine(paths.LiveSave, "rqs-boot-interrupt.flag"));
                }
                File.Delete(Marker(paths));
            }
        }

        public static byte[] OriginalForRestore(InstallPaths paths)
        {
            string currentHash = File.Exists(paths.Ain) ? AinDelta.Hash(File.ReadAllBytes(paths.Ain)) : null;
            if (currentHash == AinDelta.OriginalHash) return null;
            if (!File.Exists(Backup(paths))) throw new IOException("找不到原版 AIN 备份。");
            byte[] original = File.ReadAllBytes(Backup(paths));
            if (AinDelta.Hash(original) != AinDelta.OriginalHash)
                throw new IOException("原版备份校验失败。");
            if (currentHash != null && !CanReplace(paths, currentHash))
                throw new IOException("游戏脚本和本助手的安装记录不匹配。");
            return original;
        }

        private static bool CanReplace(InstallPaths paths, string hash)
        {
            return hash == AinDelta.OriginalHash || hash == PreviousPatchHash || hash == PreviousPatchHash2 ||
                (File.Exists(Marker(paths)) && File.ReadAllText(Marker(paths)).Trim() == hash);
        }

        public static void AtomicWrite(string path, byte[] data)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    output.Write(data, 0, data.Length);
                    output.Flush(true);
                }
                if (File.Exists(path)) File.Replace(temp, path, null, true);
                else File.Move(temp, path);
            }
            finally { File.Delete(temp); }
        }
    }
}
