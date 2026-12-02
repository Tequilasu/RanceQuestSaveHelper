using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace RanceQuestSaveHelper
{
    internal sealed class SavePanel : Form
    {
        internal static readonly Color Surface = Color.FromArgb(26, 30, 37);
        internal static readonly Color Card = Color.FromArgb(35, 41, 50);
        internal static readonly Color Ink = Color.FromArgb(240, 242, 245);
        internal static readonly Color Secondary = Color.FromArgb(174, 184, 198);
        internal static readonly Color Mint = Color.FromArgb(150, 227, 194);
        internal static readonly Color Warning = Color.FromArgb(255, 192, 128);
        private readonly float scale;
        private readonly Panel content;
        private readonly ActionButton saveTab;
        private readonly ActionButton loadTab;
        private readonly ActionButton normal;
        private readonly ActionButton interrupt;
        private Point dragOrigin;
        private Point windowOrigin;
        public readonly ActionButton Toggle;
        public readonly ActionButton Uninstall;
        public readonly ActionButton HideThisSession;
        public readonly ActionButton HidePermanently;
        public readonly ActionButton Launch;
        public readonly ActionButton Undo;
        public readonly ActionButton[] SlotButtons = new ActionButton[SaveStore.Slots.Length];
        public readonly Label State;
        public readonly Label Source;
        public readonly Label Hint;
        public readonly Label Empty;
        public event Action SelectionChanged;
        public event Action<Point> MoveRequested;
        public bool LoadMode { get; private set; }
        public SaveKind Kind { get; private set; }
        public bool Dragging { get; private set; }

        public SavePanel()
        {
            using (var graphics = Graphics.FromHwnd(IntPtr.Zero)) scale = graphics.DpiX / 96F;
            Name = "RanceQuestSaveHelper";
            Text = Program.Title;
            AutoScaleMode = AutoScaleMode.None;
            Font = new Font("Microsoft YaHei UI", 9F);
            BackColor = Surface;
            ForeColor = Ink;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;

            content = Place(this, new Panel { BackColor = Surface }, 0, 0, 566, 488);
            var title = Place(content, LabelFor("兰斯8 · 存读档", Ink, 15, true), 17, 12, 165, 32);
            title.Cursor = Cursors.SizeAll;
            State = Place(content, LabelFor("", Secondary, 8.5F, true), 186, 17, 77, 24);
            Uninstall = Place(content, new ActionButton("卸载") { Destructive = true }, 266, 15, 54, 30);
            HideThisSession = Place(content, new ActionButton("本次隐藏"), 329, 15, 70, 30);
            HideThisSession.AccessibleName = "本次游戏隐藏浮窗";
            HidePermanently = Place(content, new ActionButton("永久隐藏"), 408, 15, 70, 30);
            HidePermanently.AccessibleName = "永久隐藏浮窗";
            Source = Place(content, LabelFor("", Secondary, 8.5F, false), 18, 49, 528, 20);
            saveTab = Place(content, new ActionButton("存档"), 18, 82, 73, 32);
            loadTab = Place(content, new ActionButton("读档"), 99, 82, 73, 32);
            normal = Place(content, new ActionButton("普通档"), 380, 83, 76, 30);
            interrupt = Place(content, new ActionButton("中断档"), 464, 83, 84, 30);
            saveTab.Click += delegate { ShowMode(false, null); };
            loadTab.Click += delegate { ShowMode(true, null); };
            normal.Click += delegate { ShowMode(false, SaveKind.Normal); };
            interrupt.Click += delegate { ShowMode(false, SaveKind.Interrupt); };

            for (int i = 0; i < SlotButtons.Length; i++)
            {
                var button = new ActionButton("") { SlotTile = true };
                Place(content, button, 18, 125, 127, 52);
                LayoutSlot(button, i);
                SlotButtons[i] = button;
            }
            Empty = Place(content, LabelFor("没有已保存的槽位", Secondary, 11, false), 19, 130, 528, 50);
            Empty.Visible = false;
            Undo = Place(content, new ActionButton("撤销上次读档"), 18, 418, 154, 34);
            Launch = Place(content, new ActionButton("启动游戏") { Accent = true }, 420, 418, 128, 34);
            Hint = Place(content, LabelFor("", Secondary, 8.5F, false), 18, 459, 531, 21);
            Toggle = Place(this, new ActionButton("存读档") { Accent = true }, 0, 0, 92, 39);
            Toggle.BringToFront();
            AllowDrag(title);
            AllowDrag(Toggle);
            Configure(false);
            ShowMode(false, SaveKind.Normal);
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void OnFormClosing(FormClosingEventArgs args)
        {
            if (args.CloseReason == CloseReason.UserClosing)
            {
                args.Cancel = true;
                Toggle.PerformClick();
            }
            base.OnFormClosing(args);
        }

        public int Pixels(int value) { return (int)Math.Round(value * scale); }

        public void Configure(bool expanded)
        {
            var size = new Size(Pixels(expanded ? 566 : 92), Pixels(expanded ? 488 : 39));
            if (ClientSize == size && Toggle.Text == (expanded ? "收起" : "存读档")) return;
            SuspendLayout();
            ClientSize = size;
            content.Visible = expanded;
            Toggle.Text = expanded ? "收起" : "存读档";
            Toggle.AccessibleName = expanded ? "收起存读档面板" : "展开存读档面板";
            Toggle.Cursor = expanded ? Cursors.Hand : Cursors.SizeAll;
            Toggle.Bounds = expanded
                ? new Rectangle(Pixels(488), Pixels(15), Pixels(60), Pixels(30))
                : new Rectangle(Point.Empty, size);
            using (var path = Geometry.Rounded(new Rectangle(Point.Empty, size), Pixels(expanded ? 13 : 10)))
            {
                Region previous = Region;
                Region = new Region(path);
                if (previous != null) previous.Dispose();
            }
            ResumeLayout(false);
        }

        public void ShowMode(bool load, SaveKind? kind)
        {
            LoadMode = load;
            if (kind.HasValue) Kind = kind.Value;
            saveTab.Accent = !load;
            loadTab.Accent = load;
            normal.Accent = Kind == SaveKind.Normal;
            interrupt.Accent = Kind == SaveKind.Interrupt;
            normal.Visible = interrupt.Visible = !load;
            foreach (var button in new[] { saveTab, loadTab, normal, interrupt }) button.Invalidate();
            if (SelectionChanged != null) SelectionChanged();
        }

        public void LayoutSlot(ActionButton button, int index)
        {
            button.Location = new Point(Pixels(18 + (index % 4) * 134), Pixels(125 + (index / 4) * 58));
        }

        private void AllowDrag(Control target)
        {
            target.MouseDown += delegate(object sender, MouseEventArgs args)
            {
                if (args.Button != MouseButtons.Left) return;
                dragOrigin = Cursor.Position;
                windowOrigin = Location;
                target.Capture = true;
            };
            target.MouseMove += delegate(object sender, MouseEventArgs args)
            {
                if ((args.Button & MouseButtons.Left) == 0 || !target.Capture) return;
                int dx = Cursor.Position.X - dragOrigin.X;
                int dy = Cursor.Position.Y - dragOrigin.Y;
                if (!Dragging && Math.Abs(dx) < Pixels(4) && Math.Abs(dy) < Pixels(4)) return;
                Dragging = true;
                if (target == Toggle) Toggle.SuppressClick = true;
                if (MoveRequested != null) MoveRequested(new Point(windowOrigin.X + dx, windowOrigin.Y + dy));
            };
            target.MouseUp += delegate { EndDrag(target); };
            target.MouseCaptureChanged += delegate { if (!target.Capture) EndDrag(target); };
        }

        private void EndDrag(Control control)
        {
            Dragging = false;
            if (control == Toggle && Toggle.IsHandleCreated && Toggle.SuppressClick)
                Toggle.BeginInvoke(new Action(() => Toggle.SuppressClick = false));
        }

        private T Place<T>(Control parent, T control, int left, int top, int width, int height) where T : Control
        {
            control.SetBounds(Pixels(left), Pixels(top), Pixels(width), Pixels(height));
            parent.Controls.Add(control);
            return control;
        }

        private static Label LabelFor(string text, Color color, float size, bool bold)
        {
            return new Label { Text = text, ForeColor = color, Font = new Font("Microsoft YaHei UI", size, bold ? FontStyle.Bold : FontStyle.Regular),
                TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false };
        }
    }

    internal sealed class ActionButton : Button
    {
        private bool hovered;
        private bool pressed;
        private bool occupied;
        private string detail;
        public bool Accent;
        public bool Destructive;
        public bool SlotTile;
        public bool SuppressClick;

        public ActionButton(string text)
        {
            Text = text;
            Cursor = Cursors.Hand;
            UseMnemonic = false;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        public void SetSlot(int number, Snapshot snapshot)
        {
            string title = "存档 " + number.ToString("00");
            string subtitle = snapshot == null ? "空槽位" :
                (snapshot.Kind == SaveKind.Interrupt ? "中断 " : "普通 ") + snapshot.SavedAt.ToLocalTime().ToString("MM-dd HH:mm");
            if (Text == title && detail == subtitle) return;
            Text = title;
            detail = subtitle;
            occupied = snapshot != null;
            AccessibleName = title + "，" + subtitle;
            Invalidate();
        }

        protected override void OnClick(EventArgs e) { if (!SuppressClick) base.OnClick(e); }
        protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hovered = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { pressed = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnMouseCaptureChanged(EventArgs e) { pressed = false; Invalidate(); base.OnMouseCaptureChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent.BackColor);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Color fill;
            if (!Enabled) fill = SavePanel.Card;
            else if (Destructive)
                fill = pressed ? Color.FromArgb(143, 30, 46) : hovered ? Color.FromArgb(188, 49, 68) : Color.FromArgb(178, 39, 57);
            else if (Accent)
                fill = pressed ? Color.FromArgb(114, 198, 163) : hovered ? Color.FromArgb(183, 242, 218) : SavePanel.Mint;
            else
                fill = pressed ? Color.FromArgb(47, 56, 69) : hovered ? Color.FromArgb(64, 76, 91) : Color.FromArgb(43, 51, 63);
            Color ink = !Enabled ? SavePanel.Secondary : Accent && !Destructive ? Color.FromArgb(20, 43, 34) : SavePanel.Ink;
            using (var path = Geometry.Rounded(new Rectangle(0, 0, Width - 1, Height - 1), Math.Max(4, Height / 7)))
            using (var brush = new SolidBrush(fill)) e.Graphics.FillPath(brush, path);
            const TextFormatFlags centered = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
            if (SlotTile)
            {
                int inset = Math.Max(8, Height / 5);
                var upper = new Rectangle(inset, 0, Width - 2 * inset, Height / 2 + 2);
                var lower = new Rectangle(inset, Height / 2, Width - 2 * inset, Height / 2 - 2);
                TextRenderer.DrawText(e.Graphics, Text, Font, upper, ink, centered);
                using (var small = new Font(Font.FontFamily, 8.25F))
                    TextRenderer.DrawText(e.Graphics, detail, small, lower, occupied ? SavePanel.Mint : SavePanel.Secondary, centered);
            }
            else TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ink, centered | TextFormatFlags.HorizontalCenter);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -4, -4));
        }
    }

    internal static class Geometry
    {
        public static GraphicsPath Rounded(Rectangle bounds, int radius)
        {
            int diameter = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
