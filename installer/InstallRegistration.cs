using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace RanceQuestSaveHelper
{
    internal static class InstallRegistration
    {
        public static readonly string InstalledHelper = Path.Combine(InstallPaths.HelperDirectory, InstallPaths.HelperExeName);

        public static string RegisteredDirectory
        {
            get { return File.Exists(InstallPaths.Config) ? File.ReadAllText(InstallPaths.Config).Trim() : null; }
        }

        public static void RunExclusive(Action operation)
        {
            using (var mutex = new Mutex(false, @"Local\RanceQuestSaveHelper.Installation"))
            {
                try
                {
                    if (!mutex.WaitOne(0)) throw new IOException("另一个安装或卸载操作正在进行。请完成后再试。");
                }
                catch (AbandonedMutexException) { }
                try { operation(); }
                finally { mutex.ReleaseMutex(); }
            }
        }

        public static void RequireGameClosed(InstallPaths paths)
        {
            if (new Game(paths.EntryExe).State().Running || new Game(paths.SavedEngine).State().Running)
                throw new IOException("游戏正在运行。退出游戏后再试。");
        }

        public static void StopWatcher()
        {
            EventWaitHandle stop;
            if (EventWaitHandle.TryOpenExisting(InstallPaths.StopEvent, out stop))
            {
                using (stop) stop.Set();
            }
            foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(InstallPaths.HelperExeName)))
            {
                using (process)
                {
                    if (!String.Equals(Native.ImagePath(process.Id), InstalledHelper, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!process.WaitForExit(3500))
                        throw new IOException("存读档助手仍在运行。请从系统托盘退出助手后重试。");
                }
            }
        }

        public static void RemoveRegistration()
        {
            UpdateShortcut(Environment.SpecialFolder.Startup, null);
            UpdateShortcut(Environment.SpecialFolder.DesktopDirectory, null);
            if (!Directory.Exists(InstallPaths.HelperDirectory)) return;
            File.Delete(InstalledHelper);
            File.Delete(InstallPaths.Config);
        }

        public static void UpdateShortcut(Environment.SpecialFolder folder, InstallPaths paths)
        {
            string location = Environment.GetFolderPath(folder);
            if (String.IsNullOrEmpty(location)) return;
            string shortcut = Path.Combine(location, InstallPaths.ShortcutName);
            if (paths == null && !File.Exists(shortcut)) return;
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic link = null;
            try
            {
                link = shell.CreateShortcut(shortcut);
                if (paths == null)
                {
                    if (String.Equals((string)link.TargetPath, InstalledHelper, StringComparison.OrdinalIgnoreCase))
                        File.Delete(shortcut);
                    return;
                }
                link.TargetPath = InstalledHelper;
                link.WorkingDirectory = InstallPaths.HelperDirectory;
                link.Arguments = "";
                link.IconLocation = paths.GameExe + ",0";
                link.Description = Program.Title;
                link.Save();
            }
            finally
            {
                if (link != null) Marshal.FinalReleaseComObject(link);
                Marshal.FinalReleaseComObject(shell);
            }
        }
    }
}
