using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;

namespace RanceQuestSaveHelper
{
    internal static class GameLaunch
    {
        [STAThread]
        private static void Main()
        {
            InstallPaths paths;
            try
            {
                paths = new InstallPaths(AppDomain.CurrentDomain.BaseDirectory);
                var game = new Game(paths.SavedEngine);
                if (!game.Installed)
                    throw new FileNotFoundException("找不到原版游戏程序，请运行安装器恢复原版或重新安装。");
                game.Launch();
            }
            catch (Exception error)
            {
                MessageBox.Show(error.Message, Program.Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            string helper = Path.Combine(InstallPaths.HelperDirectory, InstallPaths.HelperExeName);
            if (!File.Exists(helper)) return;
            try
            {
                var start = new ProcessStartInfo(helper, "--watch \"" + paths.Directory + "\"") { UseShellExecute = false };
                using (Process.Start(start)) { }
            }
            catch (System.ComponentModel.Win32Exception) { }
        }
    }
}
