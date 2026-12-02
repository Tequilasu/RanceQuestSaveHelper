using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace RanceQuestSaveHelper
{
    internal sealed class HelperContext : ApplicationContext
    {
        private readonly SaveStore store;
        private readonly InstallPaths paths;
        private readonly Game game;
        private readonly EventWaitHandle wake;
        private readonly EventWaitHandle stop;
        private readonly bool launchedWithGame;
        private readonly SavePanel panel;
        private readonly Timer timer;
        private readonly NotifyIcon tray;
        private readonly int ownId = Process.GetCurrentProcess().Id;
        private GameState current;
        private DateTime? interruptAtStart;
        private Point? dockedOffset;
        private Point? standaloneLocation;
        private Rectangle? dockedGameBounds;
        private bool expanded;
        private bool keepOpen;
        private string feedback;
        private bool feedbackError;
        private DateTime feedbackUntil;
        private Action afterClose;
        private DateTime closeDeadline;
        private GameState requestedClose;
        private bool acceptedClose;
        private string hiddenSession;
        private bool permanentlyHidden;
        private bool showDialogOpen;
        private bool disposed;
        private DateTime waitForGameUntil = DateTime.UtcNow.AddSeconds(8);
        private int ticks;

        public HelperContext(SaveStore store, InstallPaths paths, EventWaitHandle wake, string importError,
            EventWaitHandle stop, bool launchedWithGame)
        {
            this.store = store;
            this.paths = paths;
            game = new Game(paths.GameExe);
            this.wake = wake;
            this.stop = stop;
            this.launchedWithGame = launchedWithGame;
            permanentlyHidden = File.Exists(InstallPaths.HiddenPermanently);
            try { if (File.Exists(InstallPaths.HiddenSession)) hiddenSession = File.ReadAllText(InstallPaths.HiddenSession); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            panel = new SavePanel();
            panel.Toggle.Click += delegate { if (expanded) Collapse(); else Open(); };
            panel.Uninstall.Click += delegate { if (afterClose == null) Run(() => EmbeddedUninstaller.Start(paths.Directory)); };
            panel.HideThisSession.Click += delegate { HideForSession(); };
            panel.HidePermanently.Click += delegate { Run(HidePermanently); };
            panel.Launch.Click += delegate { Run(Launch); };
            panel.Undo.Click += delegate { Run(Undo); };
            panel.SelectionChanged += delegate { Refresh(); };
            panel.MoveRequested += MovePanel;
            for (int i = 0; i < SaveStore.Slots.Length; i++)
            {
                Slot slot = SaveStore.Slots[i];
                panel.SlotButtons[i].Click += delegate { Run(() => SelectSlot(slot)); };
            }
            var menu = new ContextMenuStrip();
            menu.Items.Add("打开存档面板", null, delegate { Open(false); });
            menu.Items.Add("打开读档面板", null, delegate { Open(true); });
            menu.Items.Add("启动《兰斯8》", null, delegate { Run(Launch); });
            menu.Items.Add("打开备份目录", null, delegate { Run(OpenBackups); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出助手", null, delegate { ExitThread(); });
            tray = new NotifyIcon { Icon = SystemIcons.Application, Text = Program.Title, Visible = !permanentlyHidden, ContextMenuStrip = menu };
            tray.MouseDoubleClick += delegate { Open(); };

            if (importError != null) SetFeedback(importError, true);
            current = game.State();
            interruptAtStart = ReadInterruptDate();
            timer = new Timer { Interval = current.Running ? 220 : 700 };
            timer.Tick += delegate { Tick(); };
            if (!launchedWithGame && !permanentlyHidden) Open();
            else SyncWindow(false);
            timer.Start();
            if (!launchedWithGame && permanentlyHidden) SynchronizationContext.Current.Post(delegate { OpenFromMain(); }, null);
        }

        private DateTime? ReadInterruptDate()
        {
            try { return store.LiveDate(SaveKind.Interrupt); }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        private void Tick()
        {
            if (afterClose == null && stop != null && stop.WaitOne(0))
            {
                ExitThread();
                return;
            }
            GameState observed = game.State();
            if (observed.Id != 0 && current.Id != observed.Id)
            {
                dockedOffset = null;
                if (!current.Running) interruptAtStart = ReadInterruptDate();
            }
            if (current.Running && !observed.Running && afterClose == null)
            {
                bool wasHidden = HiddenFor(current);
                DateTime? finished = ReadInterruptDate();
                bool interrupted = !wasHidden && finished.HasValue && finished != interruptAtStart;
                keepOpen = interrupted || (!launchedWithGame && expanded);
                expanded = keepOpen;
                hiddenSession = null;
                waitForGameUntil = DateTime.UtcNow;
                if (interrupted)
                {
                    panel.ShowMode(false, SaveKind.Interrupt);
                    SetFeedback("中断存档已写入。选择空槽即可备份。", false);
                }
                ticks = 0;
            }
            current = observed;
            if (afterClose != null)
            {
                if (!current.Running)
                {
                    Action operation = afterClose;
                    afterClose = null;
                    Run(operation);
                }
                else if (DateTime.UtcNow >= closeDeadline)
                {
                    afterClose = null;
                    SetFeedback("游戏未退出，本次没有替换存档。处理游戏里的提示后可重试。", true);
                    Open(true);
                }
                else if (!acceptedClose)
                    acceptedClose = game.ConfirmRequestedClose(requestedClose);
            }

            int interval = current.Running || afterClose != null ? 220 : 700;
            if (timer.Interval != interval) timer.Interval = interval;
            if (wake.WaitOne(0)) OpenFromMain();
            if (launchedWithGame && !current.Running && !keepOpen && !showDialogOpen &&
                afterClose == null && DateTime.UtcNow >= waitForGameUntil)
            {
                ExitThread();
                return;
            }
            SyncWindow(false);
            if (panel.Visible && expanded && ticks++ % 3 == 0) Refresh();
        }

        private void Open(bool? load = null)
        {
            current = game.State();
            if (HiddenFor(current)) return;
            expanded = true;
            keepOpen = Native.OwnerId(Native.GetForegroundWindow()) != current.Id || !current.Running;
            if (load.HasValue) panel.ShowMode(load.Value, null);
            Refresh();
            SyncWindow(true);
        }

        private bool HiddenFor(GameState state)
        {
            return permanentlyHidden ||
                (hiddenSession != null && state.Running && (state.Id == 0 || SessionKey(state) == hiddenSession));
        }

        private void OpenFromMain()
        {
            if (showDialogOpen) return;
            if (!permanentlyHidden) { Open(); return; }
            showDialogOpen = true;
            try
            {
                if (!ShowHiddenOverlayDialog()) return;
                File.Delete(InstallPaths.HiddenSession);
                File.Delete(InstallPaths.HiddenPermanently);
                hiddenSession = null;
                permanentlyHidden = false;
                tray.Visible = true;
                Open();
            }
            catch (Exception error) { MessageBox.Show(error.Message, Program.Title, MessageBoxButtons.OK, MessageBoxIcon.Error); }
            finally { showDialogOpen = false; }
        }

        private static bool ShowHiddenOverlayDialog()
        {
            using (var dialog = new Form
            {
                Text = Program.Title, Font = new Font("Microsoft YaHei UI", 9F),
                AutoScaleDimensions = new SizeF(96, 96), AutoScaleMode = AutoScaleMode.Dpi,
                ClientSize = new Size(326, 112), StartPosition = FormStartPosition.CenterScreen,
                FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false
            })
            {
                var message = new Label { Text = "悬浮窗已永久隐藏。点击「显示」重新启用。", AutoSize = true, Location = new Point(16, 20) };
                var show = new Button { Text = "显示", DialogResult = DialogResult.OK, Bounds = new Rectangle(148, 63, 76, 30) };
                var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel, Bounds = new Rectangle(234, 63, 76, 30) };
                dialog.Controls.AddRange(new Control[] { message, show, cancel });
                dialog.AcceptButton = show;
                dialog.CancelButton = cancel;
                return dialog.ShowDialog() == DialogResult.OK;
            }
        }

        private void HidePermanently()
        {
            if (afterClose != null) return;
            using (File.Create(InstallPaths.HiddenPermanently)) { }
            permanentlyHidden = true;
            tray.Visible = false;
            Collapse();
        }

        private static string SessionKey(GameState state)
        {
            return state.Id.ToString(CultureInfo.InvariantCulture) + ":" +
                state.StartedTicks.ToString(CultureInfo.InvariantCulture);
        }

        private void HideForSession()
        {
            current = game.State();
            if (current.Id == 0) return;
            hiddenSession = SessionKey(current);
            try { File.WriteAllText(InstallPaths.HiddenSession, hiddenSession); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            Collapse();
        }

        private void Collapse()
        {
            expanded = false;
            keepOpen = false;
            if (current.Window != IntPtr.Zero) Native.SetForegroundWindow(current.Window);
            SyncWindow(false);
        }

        private void MovePanel(Point requested)
        {
            Rectangle screen = Screen.FromPoint(Cursor.Position).WorkingArea;
            Point location = Fit(requested, screen);
            if (dockedGameBounds.HasValue)
                dockedOffset = new Point(location.X - dockedGameBounds.Value.Left, location.Y - dockedGameBounds.Value.Top);
            else
                standaloneLocation = location;
            panel.Location = location;
        }

        private Point Fit(Point location, Rectangle screen)
        {
            return new Point(Math.Max(screen.Left, Math.Min(location.X, screen.Right - panel.Width)),
                Math.Max(screen.Top, Math.Min(location.Y, screen.Bottom - panel.Height)));
        }

        private void SyncWindow(bool activate)
        {
            if (HiddenFor(current))
            {
                if (panel.Visible) panel.Hide();
                return;
            }
            int foreground = Native.OwnerId(Native.GetForegroundWindow());
            Native.Rect target;
            bool attached = current.Window != IntPtr.Zero && Native.IsWindowVisible(current.Window) &&
                !Native.IsIconic(current.Window) && Native.GetWindowRect(current.Window, out target);
            bool relevant = foreground == current.Id || foreground == ownId;
            if (attached && foreground == current.Id) keepOpen = false;
            if ((!attached || !relevant) && !keepOpen && !activate)
            {
                if (panel.Visible) panel.Hide();
                return;
            }
            bool docked = attached && !keepOpen;
            if (panel.ShowInTaskbar == docked) panel.ShowInTaskbar = !docked;
            if (panel.TopMost != docked) panel.TopMost = docked;
            panel.Configure(expanded);
            dockedGameBounds = null;
            if (docked && Native.GetWindowRect(current.Window, out target))
            {
                Rectangle window = Rectangle.FromLTRB(target.Left, target.Top, target.Right, target.Bottom);
                dockedGameBounds = window;
                if (!panel.Dragging)
                {
                    Rectangle screen = Screen.FromRectangle(window).WorkingArea;
                    int gap = panel.Pixels(12);
                    int x = expanded && window.Right + panel.Width + gap <= screen.Right
                        ? window.Right + gap : window.Right - panel.Width - gap;
                    Point origin = dockedOffset.HasValue
                        ? Point.Add(window.Location, new Size(dockedOffset.Value))
                        : new Point(x, window.Top + panel.Pixels(50));
                    panel.Location = Fit(origin, screen);
                }
            }
            else if (!panel.Dragging)
            {
                Rectangle screen = Screen.FromPoint(standaloneLocation ?? Cursor.Position).WorkingArea;
                Point location = standaloneLocation ?? new Point(screen.Right - panel.Width - panel.Pixels(24), screen.Top + panel.Pixels(70));
                panel.Location = Fit(location, screen);
            }

            if (!panel.Visible) panel.Show();
            if (!Native.IsWindowVisible(panel.Handle)) Native.ShowWindow(panel.Handle, 4);
            if (activate) panel.Activate();
        }

        private void Refresh()
        {
            try
            {
                bool busy = afterClose != null;
                bool recovery = store.NeedsRecovery;
                var ordinary = store.LiveDate(SaveKind.Normal);
                var interrupt = store.LiveDate(SaveKind.Interrupt);
                panel.State.Text = busy ? "正在切换存档" : current.Running ? "游戏运行中" : "游戏已退出";
                panel.State.ForeColor = current.Running ? SavePanel.Mint : SavePanel.Secondary;
                panel.Uninstall.Enabled = panel.HidePermanently.Enabled = !busy;
                panel.HideThisSession.Enabled = current.Id != 0 && !busy;
                panel.Source.Text = "普通档  " + Compact(ordinary) + "     中断档  " + Compact(interrupt);
                bool sourceReady = panel.Kind == SaveKind.Normal ? ordinary.HasValue : interrupt.HasValue;
                int shown = 0;
                for (int i = 0; i < SaveStore.Slots.Length; i++)
                {
                    var button = panel.SlotButtons[i];
                    Snapshot saved = store.Display(SaveStore.Slots[i]);
                    bool visible = !panel.LoadMode || saved != null;
                    button.Visible = visible;
                    if (visible) panel.LayoutSlot(button, shown++);
                    button.SetSlot(i + 1, saved);
                    button.Enabled = !busy && !recovery && (panel.LoadMode ? saved != null : sourceReady);
                }
                panel.Empty.Visible = shown == 0;
                panel.Launch.Enabled = !busy && !recovery && game.Installed;
                panel.Launch.Text = current.Running ? "返回游戏" : "启动游戏";
                panel.Undo.Enabled = !busy && (recovery ? !current.Running : store.CanUndo);
                panel.Undo.Text = recovery ? "回滚未完成读档" : "撤销上次读档";
                string hint = recovery ? "检测到未完成的读档。退出游戏后可以回滚。" : busy ? "正在等待游戏退出，随后自动重新启动。" :
                    panel.LoadMode ? (store.NativeEnabled ? "浮窗读档会重启游戏。未存进度会丢失。" : "点选已有槽位即可读档。当前未保存的进度会丢失。") :
                    panel.Kind == SaveKind.Interrupt ? "先在任务中用游戏的中断存档，再选择一个槽位。" :
                    store.NativeEnabled ? "此处备份最近普通档。实时保存请用游戏内 SAVE。" : "先在游戏中保存，再选择一个槽位备份当前普通档。";
                bool showFeedback = DateTime.UtcNow < feedbackUntil && !busy;
                panel.Hint.Text = showFeedback ? feedback : hint;
                panel.Hint.ForeColor = showFeedback ? (feedbackError ? SavePanel.Warning : SavePanel.Mint) :
                    recovery ? SavePanel.Warning : SavePanel.Secondary;
            }
            catch (Exception ex)
            {
                foreach (var button in panel.SlotButtons) button.Enabled = false;
                panel.Launch.Enabled = panel.Undo.Enabled = false;
                panel.Hint.Text = ex.Message;
                panel.Hint.ForeColor = SavePanel.Warning;
            }
        }

        private static string Compact(DateTime? date)
        {
            return date.HasValue ? date.Value.ToString("MM-dd HH:mm") : "未生成";
        }

        private void Run(Action action)
        {
            try { action(); }
            catch (Exception ex) { SetFeedback(ex.Message, true); }
            current = game.State();
            if (expanded) Refresh();
        }

        private void SetFeedback(string message, bool error)
        {
            feedback = message;
            feedbackError = error;
            feedbackUntil = DateTime.UtcNow.AddSeconds(error ? 25 : 12);
        }

        private void SelectSlot(Slot slot)
        {
            if (!panel.LoadMode)
            {
                SetFeedback(store.Backup(slot, panel.Kind, store.Live) ? "已保存到所选槽位。" : "槽位内已是同一份存档。", false);
                return;
            }
            Snapshot snapshot = store.PrepareRestore(slot);
            RestoreAndPlay(() =>
            {
                store.Restore(slot, () => !game.State().Running);
                store.RequestBootLoad(snapshot.Kind);
            }, store.NativeEnabled ? "存档已恢复，正在进入游戏。" :
                snapshot.Kind == SaveKind.Interrupt ? "中断档已恢复。启动后在标题选择继续中断任务。" : "普通档已恢复，可以在标题选择开始游戏。");
        }

        private void Undo()
        {
            if (store.NeedsRecovery)
            {
                store.Recover(() => !game.State().Running);
                SetFeedback("已回滚未完成的恢复。", false);
                return;
            }
            RestoreAndPlay(() => store.Undo(() => !game.State().Running), "已还原读档前的存档。");
        }

        private void RestoreAndPlay(Action restore, string message)
        {
            if (!game.Installed) throw new FileNotFoundException("找不到《兰斯8》启动程序。");
            Action operation = delegate
            {
                restore();
                SetFeedback(message, false);
                Launch();
            };
            if (!game.State().Running) { operation(); return; }
            requestedClose = game.RequestClose();
            acceptedClose = false;
            afterClose = operation;
            closeDeadline = DateTime.UtcNow.AddSeconds(12);
        }

        private void Launch()
        {
            if (store.NeedsRecovery) throw new IOException("请先回滚未完成的读档。");
            game.Launch();
            if (!current.Running)
            {
                dockedOffset = null;
                interruptAtStart = ReadInterruptDate();
                waitForGameUntil = DateTime.UtcNow.AddSeconds(8);
            }
            Collapse();
        }

        private static void OpenBackups()
        {
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RanceQuestSaveHelper");
            using (Process.Start(new ProcessStartInfo(root) { UseShellExecute = true })) { }
        }

        protected override void ExitThreadCore()
        {
            timer.Stop();
            tray.Visible = false;
            panel.Hide();
            base.ExitThreadCore();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !disposed)
            {
                disposed = true;
                timer.Dispose();
                tray.ContextMenuStrip.Dispose();
                tray.Dispose();
                panel.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
