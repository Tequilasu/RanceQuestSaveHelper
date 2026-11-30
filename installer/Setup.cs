using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace RanceQuestSaveHelper
{
    internal sealed class Setup : Form
    {
        internal const string Version = "1.2.0";
        private readonly Label path;
        private readonly Label status;
        private readonly Button install;
        private readonly Button restore;
        private string selected;

        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Setup());
        }

        private Setup()
        {
            Text = "兰斯8 存读档助手 " + Version;
            Font = new Font("Microsoft YaHei UI", 9F);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96, 96);
            ClientSize = new Size(500, 252);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = SavePanel.Surface;
            ForeColor = SavePanel.Ink;

            Put(new Label { Text = "兰斯8 · 存读档助手", Font = new Font(Font.FontFamily, 16F, FontStyle.Bold) }, 18, 18, 440, 34);
            Put(new Label { Text = "适用于经校验的哈尼喵汉化 2.082 构建", ForeColor = SavePanel.Secondary }, 20, 57, 445, 22);
            path = Put(new Label { AutoEllipsis = true, BackColor = SavePanel.Card, TextAlign = ContentAlignment.MiddleLeft }, 20, 87, 359, 34);
            var browse = Put(MakeButton("选择目录", false), 388, 87, 92, 34);
            install = Put(MakeButton("安装 / 更新", true), 20, 143, 221, 41);
            restore = Put(MakeButton("恢复原版", false), 251, 143, 229, 41);
            status = Put(new Label { ForeColor = SavePanel.Secondary }, 20, 198, 460, 42);
            selected = AppDomain.CurrentDomain.BaseDirectory;
            browse.Click += delegate { Browse(); };
            install.Click += delegate { Run(false); };
            restore.Click += delegate { Run(true); };
            ShowLocation();
        }

        private void ShowLocation()
        {
            path.Text = selected;
            bool found = File.Exists(Path.Combine(selected, InstallPaths.ExeName)) &&
                File.Exists(Path.Combine(selected, "AliceStart.ini"));
            install.Enabled = restore.Enabled = found;
            status.ForeColor = SavePanel.Secondary;
            status.Text = found ? "请在游戏退出后操作。原版脚本和已存的进度会保留。" :
                "请把安装器放到游戏根目录，或选择游戏所在文件夹。";
        }

        private void Browse()
        {
            using (var dialog = new FolderBrowserDialog { SelectedPath = selected, ShowNewFolderButton = false })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                selected = dialog.SelectedPath;
                ShowLocation();
            }
        }

        private void Run(bool vanilla)
        {
            install.Enabled = restore.Enabled = false;
            try
            {
                var paths = new InstallPaths(selected);
                if (new Game(paths.EntryExe).State().Running || new Game(paths.SavedEngine).State().Running)
                    throw new IOException("游戏正在运行。退出游戏后再安装或恢复。");

                GameEntry.Validate(paths);
                bool registered = IsRegistered(paths);
                if (vanilla)
                {
                    if (registered) StopWatcher();
                    GamePatch.Restore(paths);
                    GameEntry.Restore(paths);
                    if (registered) Unregister();
                    status.Text = "已恢复原版。各槽位的存档文件仍在。";
                }
                else
                {
                    StopWatcher();
                    using (var delta = Resource("native-delta")) GamePatch.Apply(paths, delta);
                    Register(paths);
                    GameEntry.Install(paths, ResourceBytes("game-launcher"));
                    status.Text = "安装完成。照常启动游戏，助手会随游戏打开。";
                }
                status.ForeColor = SavePanel.Mint;
            }
            catch (Exception error)
            {
                status.ForeColor = SavePanel.Warning;
                status.Text = error.Message;
            }
            finally { install.Enabled = restore.Enabled = true; }
        }

        private static string InstalledHelper { get { return Path.Combine(InstallPaths.HelperDirectory, InstallPaths.HelperExeName); } }

        private static bool IsRegistered(InstallPaths paths)
        {
            if (File.Exists(InstallPaths.Config))
                return String.Equals(File.ReadAllText(InstallPaths.Config).Trim(), paths.Directory, StringComparison.OrdinalIgnoreCase);
            return File.Exists(Path.Combine(paths.Directory, InstallPaths.MarkerName));
        }

        private static void StopWatcher()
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
                        throw new IOException("存读档助手仍在运行。请从系统托盘退出旧版助手后重试。");
                }
            }
        }

        private static void Register(InstallPaths paths)
        {
            Directory.CreateDirectory(InstallPaths.HelperDirectory);
            GamePatch.AtomicWrite(InstalledHelper, ResourceBytes("save-helper"));
            GamePatch.AtomicWrite(InstallPaths.Config, Encoding.UTF8.GetBytes(paths.Directory));
            UpdateShortcut(Environment.SpecialFolder.Startup, "--watch", true, null);
            UpdateShortcut(Environment.SpecialFolder.DesktopDirectory, "", false, paths);
        }

        private static void Unregister()
        {
            UpdateShortcut(Environment.SpecialFolder.Startup, "--watch", true, null);
            UpdateShortcut(Environment.SpecialFolder.DesktopDirectory, "", true, null);
            File.Delete(InstallPaths.Config);
            File.Delete(InstalledHelper);
        }

        private static void UpdateShortcut(Environment.SpecialFolder folder, string arguments, bool remove, InstallPaths paths)
        {
            string shortcut = Path.Combine(Environment.GetFolderPath(folder), InstallPaths.ShortcutName);
            if (remove && !File.Exists(shortcut)) return;
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic link = null;
            try
            {
                link = shell.CreateShortcut(shortcut);
                if (remove)
                {
                    if (String.Equals((string)link.TargetPath, InstalledHelper, StringComparison.OrdinalIgnoreCase))
                        File.Delete(shortcut);
                    return;
                }
                link.TargetPath = InstalledHelper;
                link.WorkingDirectory = InstallPaths.HelperDirectory;
                link.Arguments = arguments;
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

        private static Stream Resource(string name)
        {
            Stream content = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
            if (content == null) throw new IOException("安装器文件不完整。");
            return content;
        }

        private static byte[] ResourceBytes(string name)
        {
            using (var content = Resource(name))
            using (var buffer = new MemoryStream())
            {
                content.CopyTo(buffer);
                return buffer.ToArray();
            }
        }

        private T Put<T>(T control, int x, int y, int width, int height) where T : Control
        {
            control.SetBounds(x, y, width, height);
            Controls.Add(control);
            return control;
        }

        private static Button MakeButton(string text, bool primary)
        {
            var button = new Button {
                Text = text, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
                BackColor = primary ? SavePanel.Mint : SavePanel.Card,
                ForeColor = primary ? SavePanel.Surface : SavePanel.Ink
            };
            button.FlatAppearance.BorderSize = 0;
            return button;
        }
    }
}
