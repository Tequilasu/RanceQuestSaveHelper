using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace RanceQuestSaveHelper
{
    internal sealed class InstallPaths
    {
        public const string ExeName = "RanceQuest.exe";
        public const string EngineName = "RanceQuest-original.exe";
        public const string HelperExeName = "RanceQuestSaveHelper.exe";
        public const string MarkerName = "RanceQuestSaveHelper.native";
        public const string LauncherReceipt = "RanceQuestSaveHelper.launcher";
        public const string OriginalName = "RanceQuestSaveHelper-original.ain.bak";
        public const string ShortcutName = "兰斯8 存读档助手.lnk";
        public const string StopEvent = @"Local\RanceQuestSaveHelper.Stop";
        public static readonly string HelperDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RanceQuestSaveHelper");
        public static readonly string Config = Path.Combine(HelperDirectory, "game-path.txt");
        public static readonly string HiddenSession = Path.Combine(HelperDirectory, "hidden-game-session.txt");
        public static readonly string HiddenPermanently = Path.Combine(HelperDirectory, "overlay-hidden.flag");

        public readonly string Directory;
        public readonly string EntryExe;
        public readonly string SavedEngine;
        public string GameExe { get { return File.Exists(SavedEngine) ? SavedEngine : EntryExe; } }
        public readonly string Ain;
        public readonly string LiveSave;

        public InstallPaths(string directory)
        {
            string absolute = Path.GetFullPath(directory);
            Directory = absolute.Length == Path.GetPathRoot(absolute).Length ? absolute :
                absolute.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            EntryExe = Path.Combine(Directory, ExeName);
            SavedEngine = Path.Combine(Directory, EngineName);
            string ini = Path.Combine(Directory, "AliceStart.ini");
            if (!File.Exists(GameExe) || !File.Exists(ini))
                throw new IOException("请选择包含 RanceQuest.exe 和 AliceStart.ini 的游戏根目录。");

            string config = File.ReadAllText(ini, Encoding.GetEncoding(936));
            string code = ReadName(config, "CodeName");
            if (!String.Equals(Path.GetExtension(code), ".ain", StringComparison.OrdinalIgnoreCase))
                throw new IOException("AliceStart.ini 未指向有效的游戏脚本。");
            Ain = Path.Combine(Directory, code);
            string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            LiveSave = Path.Combine(documents, "AliceSoft", ReadName(config, "GameName"), ReadName(config, "SaveFolder"));
        }

        private static string ReadName(string config, string key)
        {
            var match = Regex.Match(config, "(?m)^\\s*" + key + "\\s*=\\s*\"([^\"\\r\\n]+)\"");
            string value = match.Success ? match.Groups[1].Value : "";
            if (value.Length == 0 || value == "." || value == ".." || value.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new IOException("无法读取 AliceStart.ini 中的 " + key + "。");
            return value;
        }
    }
}
