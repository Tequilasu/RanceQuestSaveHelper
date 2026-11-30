using System;
using System.IO;
using System.Linq;
using System.Text;

namespace RanceQuestSaveHelper
{
    internal static class GameEntry
    {
        public const string OriginalHash = "1C12D377C047DB68E7BBA60CEF639657F06E6237724703BBD36BD495F723AEFC";
        private const string ReceiptName = "RanceQuestSaveHelper.launcher";

        public static void Validate(InstallPaths paths)
        {
            string entryHash = File.Exists(paths.EntryExe) ? AinDelta.Hash(File.ReadAllBytes(paths.EntryExe)) : "";
            string receipt = Path.Combine(paths.Directory, ReceiptName);
            bool saved = File.Exists(paths.SavedEngine);
            if (saved && AinDelta.Hash(File.ReadAllBytes(paths.SavedEngine)) != OriginalHash)
                throw new IOException("原版程序的备份校验失败。");
            if (entryHash == OriginalHash) return;
            if (saved && File.Exists(receipt) && (entryHash.Length == 0 || File.ReadAllLines(receipt).Contains(entryHash))) return;
            throw new IOException("RanceQuest.exe 与受支持的原版程序或安装记录不匹配。");
        }

        public static void Install(InstallPaths paths, byte[] launcher)
        {
            Validate(paths);
            if (!File.Exists(paths.SavedEngine))
                GamePatch.AtomicWrite(paths.SavedEngine, File.ReadAllBytes(paths.EntryExe));

            string launcherHash = AinDelta.Hash(launcher);
            string receipt = Path.Combine(paths.Directory, ReceiptName);
            string previous = File.Exists(paths.EntryExe) ? AinDelta.Hash(File.ReadAllBytes(paths.EntryExe)) : OriginalHash;
            GamePatch.AtomicWrite(receipt, Encoding.ASCII.GetBytes(previous + "\n" + launcherHash));
            GamePatch.AtomicWrite(paths.EntryExe, launcher);
            GamePatch.AtomicWrite(receipt, Encoding.ASCII.GetBytes(launcherHash));
        }

        public static void Restore(InstallPaths paths)
        {
            Validate(paths);
            string receipt = Path.Combine(paths.Directory, ReceiptName);
            if (!File.Exists(receipt)) return;
            if (File.Exists(paths.SavedEngine))
            {
                GamePatch.AtomicWrite(paths.EntryExe, File.ReadAllBytes(paths.SavedEngine));
                File.Delete(paths.SavedEngine);
            }
            File.Delete(receipt);
        }
    }
}
