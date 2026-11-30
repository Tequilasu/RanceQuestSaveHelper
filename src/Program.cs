using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace RanceQuestSaveHelper
{
    internal static class Program
    {
        public const string Title = "兰斯8 存读档助手";
        public const string SavePrefix = "儔儞僗丒僋僄僗僩";

        [STAThread]
        private static void Main(string[] args)
        {
            bool watch = args.Length > 0 && args[0] == "--watch";
            using (var wake = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\RanceQuestSaveHelper.Open"))
            using (var single = new Mutex(false, @"Local\RanceQuestSaveHelper.Instance"))
            using (var stop = new EventWaitHandle(false, EventResetMode.AutoReset, InstallPaths.StopEvent))
            {
                try { if (!single.WaitOne(0)) { if (!watch) wake.Set(); return; } }
                catch (AbandonedMutexException) { }

                string root = InstallPaths.HelperDirectory;
                try
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    string gameDirectory = watch && args.Length == 2 ? args[1] : File.ReadAllText(InstallPaths.Config).Trim();
                    var paths = new InstallPaths(gameDirectory);
                    var store = new SaveStore(root, paths.LiveSave, SavePrefix);
                    string importError = null;
                    try
                    {
                        store.ImportDesktop(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
                        if (File.Exists(Path.Combine(paths.Directory, InstallPaths.MarkerName))) store.EnableNative();
                    }
                    catch (Exception ex) { importError = "旧槽位导入失败。" + ex.Message; }
                    using (var app = new HelperContext(store, new Game(paths.GameExe), wake, !watch, importError, stop, watch))
                        Application.Run(app);
                }
                catch (Exception ex)
                {
                    try { File.AppendAllText(Path.Combine(root, "error.log"), DateTime.Now + " " + ex + Environment.NewLine); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                    MessageBox.Show(ex.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                finally { single.ReleaseMutex(); }
            }
        }
    }

    internal sealed class Game
    {
        private readonly string path;
        private readonly string name;
        private readonly int sessionId;

        public Game(string path)
        {
            this.path = path;
            name = Path.GetFileNameWithoutExtension(path);
            using (var process = Process.GetCurrentProcess()) sessionId = process.SessionId;
        }

        public bool Installed { get { return File.Exists(path); } }

        public GameState State()
        {
            GameState found = new GameState();
            foreach (var process in Process.GetProcessesByName(name))
            {
                using (process)
                {
                    try
                    {
                        if (process.HasExited || process.SessionId != sessionId) continue;
                        string image = Native.ImagePath(process.Id);
                        if (image == null) { found.Running = true; continue; }
                        if (!String.Equals(path, image, StringComparison.OrdinalIgnoreCase)) continue;
                        found.Running = true;
                        if (found.Window == IntPtr.Zero || Native.OwnerId(Native.GetForegroundWindow()) == process.Id)
                        {
                            found.Id = process.Id;
                            found.StartedTicks = process.StartTime.ToUniversalTime().Ticks;
                            found.Window = process.MainWindowHandle;
                        }
                    }
                    catch (InvalidOperationException) { }
                    catch (System.ComponentModel.Win32Exception) { }
                }
            }
            return found;
        }

        public void Launch()
        {
            GameState current = State();
            if (current.Running)
            {
                if (current.Window != IntPtr.Zero)
                {
                    if (Native.IsIconic(current.Window)) Native.ShowWindow(current.Window, 9);
                    Native.SetForegroundWindow(current.Window);
                }
                return;
            }
            using (Process.Start(new ProcessStartInfo(path) { WorkingDirectory = Path.GetDirectoryName(path), UseShellExecute = true })) { }
        }

        public GameState RequestClose()
        {
            GameState current = State();
            if (!current.Running) return current;
            if (current.Window == IntPtr.Zero || Native.OwnerId(current.Window) != current.Id ||
                !String.Equals(path, Native.ImagePath(current.Id), StringComparison.OrdinalIgnoreCase) ||
                !Native.PostMessage(current.Window, 0x0010, IntPtr.Zero, IntPtr.Zero))
                throw new IOException("无法关闭游戏窗口。请切回游戏处理提示后再读档。");
            return current;
        }

        public bool ConfirmRequestedClose(GameState requested)
        {
            if (requested.Id == 0 || !String.Equals(path, Native.ImagePath(requested.Id), StringComparison.OrdinalIgnoreCase)) return false;
            return Native.ConfirmRanceCloseDialog(requested);
        }
    }

    internal struct GameState
    {
        public int Id;
        public long StartedTicks;
        public IntPtr Window;
        public bool Running;
    }

    internal static class Native
    {
        private delegate bool InspectWindow(IntPtr window, IntPtr argument);
        [StructLayout(LayoutKind.Sequential)]
        public struct Rect { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr handle);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr handle, out Rect rect);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr handle);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr handle);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr handle, int command);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr handle, uint message, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool EnumWindows(InspectWindow callback, IntPtr argument);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr handle, uint command);
        [DllImport("user32.dll")] private static extern IntPtr GetDlgItem(IntPtr handle, int id);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr handle, StringBuilder name, int length);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SendMessageTimeout(IntPtr handle,
            uint message, IntPtr length, StringBuilder output, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out int id);
        [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, int id);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder path, ref int length);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);

        public static int OwnerId(IntPtr window)
        {
            int id;
            GetWindowThreadProcessId(window, out id);
            return id;
        }

        public static bool ConfirmRanceCloseDialog(GameState requested)
        {
            bool answered = false;
            EnumWindows((window, unused) =>
            {
                if (OwnerId(window) != requested.Id || GetWindow(window, 4) != requested.Window || !IsWindowVisible(window)) return true;
                var type = new StringBuilder(32);
                GetClassName(window, type, type.Capacity);
                if (type.ToString() != "#32770") return true;
                IntPtr label = GetDlgItem(window, 65535);
                IntPtr yes = GetDlgItem(window, 6);
                if (label == IntPtr.Zero || yes == IntPtr.Zero || GetDlgItem(window, 7) == IntPtr.Zero) return true;
                var message = new StringBuilder(512);
                IntPtr result;
                if (SendMessageTimeout(label, 0x000D, new IntPtr(message.Capacity), message, 2, 100, out result) == IntPtr.Zero) return true;
                string prompt = message.ToString();
                if (!prompt.Contains("结束游戏吗") || !prompt.Contains("未保存数据将丢失")) return true;
                // The user already selected an archive to load. Accept only this game's verified WM_CLOSE prompt.
                answered = PostMessage(window, 0x0111, new IntPtr(6), yes);
                return !answered;
            }, IntPtr.Zero);
            return answered;
        }

        public static string ImagePath(int id)
        {
            IntPtr handle = OpenProcess(0x1000, false, id);
            if (handle == IntPtr.Zero) return null;
            try
            {
                int length = 32768;
                var path = new StringBuilder(length);
                return QueryFullProcessImageName(handle, 0, path, ref length) ? path.ToString() : null;
            }
            finally { CloseHandle(handle); }
        }
    }
}
