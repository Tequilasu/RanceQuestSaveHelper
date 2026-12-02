using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace RanceQuestSaveHelper
{
    internal sealed class Uninstall : Form
    {
        private readonly Label target;
        private readonly Label status;
        private readonly Button remove;
        private string selected;

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                string requested = args.Length == 1 && args[0] == "--from-helper"
                    ? Environment.GetEnvironmentVariable("RQS_UNINSTALL_GAME") : null;
                string game = requested ?? InstallRegistration.RegisteredDirectory;
                string nearby = AppDomain.CurrentDomain.BaseDirectory;
                if (String.IsNullOrWhiteSpace(game) && HasGameChanges(nearby)) game = nearby;
                Application.Run(new Uninstall(game));
            }
            catch (Exception error)
            {
                MessageBox.Show(error.Message, Program.Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private Uninstall(string game)
        {
            selected = game;
            Text = "卸载 " + Program.Title;
            Font = new Font("Microsoft YaHei UI", 9F);
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(530, 236);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;

            Put(new Label { Text = Text, Font = new Font(Font.FontFamily, 15F, FontStyle.Bold) }, 18, 16, 490, 30);
            Put(new Label { Text = "先退出游戏。卸载会保留游戏存档和助手的存档备份。" }, 20, 55, 490, 23);
            target = Put(new Label { AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft }, 20, 89, 376, 32);
            var browse = Put(new Button { Text = "选择目录" }, 406, 89, 104, 32);
            status = Put(new Label(), 20, 133, 490, 44);
            remove = Put(new Button { Text = "卸载" }, 306, 187, 96, 32);
            var cancel = Put(new Button { Text = "取消", DialogResult = DialogResult.Cancel }, 414, 187, 96, 32);
            CancelButton = cancel;
            browse.Click += delegate
            {
                using (var dialog = new FolderBrowserDialog { SelectedPath = selected ?? "", ShowNewFolderButton = false })
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    selected = dialog.SelectedPath;
                    ShowLocation();
                }
            };
            remove.Click += delegate { Remove(); };
            ShowLocation();
        }

        private void ShowLocation()
        {
            target.Text = String.IsNullOrWhiteSpace(selected) ? "未找到已登记的游戏目录" : selected;
            status.Text = Directory.Exists(selected) ? "卸载时会先校验并还原助手修改的游戏文件。" :
                "游戏目录当前不可用。若已删除游戏，可直接清理助手。若已移动游戏，请选择新目录。";
        }

        private void Remove()
        {
            remove.Enabled = false;
            try
            {
                string message = Directory.Exists(selected)
                    ? "要从所选游戏目录卸载存读档助手吗？"
                    : "要清理此用户的存读档助手吗？已移走的游戏目录需要重新选择才能还原。";
                if (MessageBox.Show(this, message, Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2) != DialogResult.OK) return;

                bool removeRegistration = false;
                InstallRegistration.RunExclusive(delegate { removeRegistration = RemoveInstallation(selected); });
                MessageBox.Show(this, removeRegistration
                    ? "卸载完成。游戏存档与助手的存档备份已保留。"
                    : "已还原所选游戏。此用户登记在另一游戏目录的助手仍可使用。",
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                Close();
            }
            catch (Exception error)
            {
                MessageBox.Show(this, error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally { remove.Enabled = true; }
        }

        internal static bool RemoveInstallation(string directory)
        {
            string registered = InstallRegistration.RegisteredDirectory;
            bool removeLocal = !Directory.Exists(registered) ||
                String.Equals(DirectoryKey(directory), DirectoryKey(registered), StringComparison.OrdinalIgnoreCase);
            InstallPaths paths = null;
            byte[] original = null;
            if (GameDirectoryExists(directory) && (HasGameChanges(directory) ||
                (File.Exists(Path.Combine(directory, InstallPaths.ExeName)) && File.Exists(Path.Combine(directory, "AliceStart.ini")))))
            {
                paths = new InstallPaths(directory);
                InstallRegistration.RequireGameClosed(paths);
                GameEntry.Validate(paths);
                original = GamePatch.OriginalForRestore(paths);
            }
            if (removeLocal) InstallRegistration.StopWatcher();
            if (paths != null)
            {
                InstallRegistration.RequireGameClosed(paths);
                GamePatch.Restore(paths, original);
                GameEntry.Restore(paths);
                File.Delete(paths.SavedEngine);
                File.Delete(Path.Combine(paths.Directory, InstallPaths.OriginalName));
            }
            if (removeLocal)
            {
                if (Directory.Exists(InstallPaths.HelperDirectory))
                {
                    File.Delete(InstallPaths.HiddenSession);
                    File.Delete(InstallPaths.HiddenPermanently);
                    File.Delete(Path.Combine(InstallPaths.HelperDirectory, "error.log"));
                    InstallRegistration.RemoveRegistration();
                    if (Directory.GetFileSystemEntries(InstallPaths.HelperDirectory).Length == 0)
                        Directory.Delete(InstallPaths.HelperDirectory);
                }
                else InstallRegistration.RemoveRegistration();
            }
            return removeLocal;
        }

        private static bool GameDirectoryExists(string directory)
        {
            if (String.IsNullOrWhiteSpace(directory)) return false;
            try
            {
                if ((File.GetAttributes(directory) & FileAttributes.Directory) != 0) return true;
                throw new IOException("所选路径不是游戏目录。");
            }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
        }

        private static string DirectoryKey(string directory)
        {
            return String.IsNullOrWhiteSpace(directory) ? null :
                Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        private static bool HasGameChanges(string directory)
        {
            return File.Exists(Path.Combine(directory, InstallPaths.MarkerName)) ||
                File.Exists(Path.Combine(directory, InstallPaths.OriginalName)) ||
                File.Exists(Path.Combine(directory, InstallPaths.LauncherReceipt)) ||
                File.Exists(Path.Combine(directory, InstallPaths.EngineName));
        }

        private T Put<T>(T control, int x, int y, int width, int height) where T : Control
        {
            control.SetBounds(x, y, width, height);
            Controls.Add(control);
            return control;
        }
    }
}
