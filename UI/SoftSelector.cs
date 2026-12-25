using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace KoklukBedrockModloader;

// Every drop-down of the launcher: the box stays pressed in while its list slides straight down below it,
// as wide as the box and built from the same bevelled rows.
public sealed partial class MainForm
{
    // One row of a list. Caption gives the row two lines, like the boxes on the Play page.
    sealed record MenuEntry(string Text, string? Icon, Action Run, bool Checked = false, string Caption = "",
        Action<Graphics, Rectangle>? Draw = null, Func<string>? Detail = null, bool Footer = false);

    [System.ComponentModel.DesignerCategory("")]
    sealed class SelectorMenu : ContextMenuStrip
    {
        const double OpenTime = 150, CloseTime = 100;
        readonly System.Windows.Forms.Timer motion = new() { Interval = 10 };
        long startedAt;
        bool opening, closing, upwards;
        double shown = 1, startedFrom;
        Action? afterClose;
        AnimatedRoundButton? trigger;
        ThemedScrollPanel? scrolled;
        int scrolledFrom, scrolledTo;

        public SelectorMenu()
        {
            DropShadowEnabled = false;
            ShowImageMargin = ShowCheckMargin = false;
            Padding = new Padding(1);
            motion.Tick += (_, _) => Advance();
        }

        // Rows are laid out against this colour, which is the face of the box that opened the list.
        internal void Open(MainForm owner, AnimatedRoundButton box, Color face, Font font, IEnumerable<MenuEntry> entries)
        {
            trigger = box;
            Items.Clear();
            Renderer = new SelectorMenuRenderer();
            BackColor = face; ForeColor = owner.TextColor; Font = font;
            var choices = entries.ToArray();
            int width = Math.Max(box.Width, choices.Select(choice => TextRenderer.MeasureText(choice.Text, font).Width + S(76)).DefaultIfEmpty(0).Max());
            MinimumSize = MaximumSize = Size.Empty;
            foreach (var choice in choices)
            {
                int row = choice.Caption.Length > 0 ? S(46) : S(38);
                var item = new ToolStripMenuItem(choice.Text) { AutoSize = false, Size = new Size(width - 2, row), Checked = choice.Checked, Margin = Padding.Empty, Tag = choice };
                item.Click += (_, _) => { PlayClick(ClickSound.Tab); SelectAndClose(choice.Run); };
                Items.Add(item);
            }
            int height = GetPreferredSize(Size.Empty).Height;
            var screen = Screen.FromControl(box).WorkingArea;
            var corner = box.PointToScreen(Point.Empty);
            int below = screen.Bottom - corner.Y - box.Height, above = corner.Y - screen.Top;
            // A box near the bottom of a page makes room for its list by scrolling the page.
            scrolled = null;
            if (height > below && Ancestor(box) is { } panel)
            {
                scrolledFrom = panel.Offset;
                below += panel.ScrollBy(height - below);
                scrolledTo = panel.Offset;
                if (scrolledTo != scrolledFrom) { scrolled = panel; panel.Update(); }
                corner = box.PointToScreen(Point.Empty);
                above = corner.Y - screen.Top;
            }
            upwards = height > below && above > below;
            int room = Math.Min(height, Math.Max(S(80), upwards ? above : below));
            MinimumSize = new Size(width, 0);
            MaximumSize = new Size(width, room);
            shown = AnimatedRoundButton.ReducedMotion ? 1 : 0;
            opening = true;
            box.Held = true;
            Show(box, new Point(0, upwards ? -room : box.Height));
            opening = false;
            if (shown < 1) Begin(close: false);
            Items.OfType<ToolStripMenuItem>().FirstOrDefault(item => item.Checked)?.Select();
        }

        static ThemedScrollPanel? Ancestor(Control control)
        {
            for (var parent = control.Parent; parent != null; parent = parent.Parent)
                if (parent is ThemedScrollPanel panel) return panel;
            return null;
        }

        void Begin(bool close)
        {
            closing = close;
            startedFrom = shown;
            startedAt = Stopwatch.GetTimestamp();
            motion.Start();
        }

        void Advance()
        {
            if (Disposing || IsDisposed || !Visible) { motion.Stop(); return; }
            double t = Math.Clamp(Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds / (closing ? CloseTime : OpenTime), 0, 1);
            shown = closing ? startedFrom * (1 - t) : startedFrom + (1 - startedFrom) * (1 - (1 - t) * (1 - t));
            Cut();
            if (t < 1) return;
            motion.Stop();
            if (closing && IsHandleCreated) Close();
        }

        // Moves in whole blocks instead of single pixels, like everything else in the game.
        void Cut()
        {
            if (Width < 2 || Height < 2) return;
            int block = S(4), height = Math.Clamp((int)Math.Ceiling(Height * shown / block) * block, 1, Height);
            var previous = Region;
            Region = height == Height ? null : new Region(new Rectangle(0, upwards ? Height - height : 0, Width, height));
            previous?.Dispose();
        }

        internal void SelectAndClose(Action action)
        {
            if (Visible) afterClose = action;
            else Queue(action);
        }

        void Queue(Action action)
        {
            if (trigger is { IsHandleCreated: true, IsDisposed: false, Disposing: false } box)
                box.BeginInvoke(() => { if (!IsDisposed && !box.IsDisposed) action(); });
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            Cut();
        }

        protected override void OnClosing(ToolStripDropDownClosingEventArgs e)
        {
            // WinForms dismisses the list on mouse-down, before the Click of the box. Keep it open for that one press, so the Click can close it once.
            if (e.CloseReason == ToolStripDropDownCloseReason.AppClicked && (MouseButtons & MouseButtons.Left) != 0
                && trigger is { IsDisposed: false, Visible: true } box && box.RectangleToScreen(box.ClientRectangle).Contains(Cursor.Position))
                e.Cancel = true;
            base.OnClosing(e);
            if (Disposing || IsDisposed || e.Cancel || opening || AnimatedRoundButton.ReducedMotion || closing && shown <= 0 ||
                e.CloseReason is ToolStripDropDownCloseReason.AppFocusChange) return;
            e.Cancel = true;
            if (!closing) Begin(close: true);
        }

        protected override void OnClosed(ToolStripDropDownClosedEventArgs e)
        {
            motion.Stop();
            closing = false;
            var action = afterClose;
            afterClose = null;
            base.OnClosed(e);
            if (trigger is { IsDisposed: false } box) box.Held = false;
            if (scrolled is { IsDisposed: false } panel && action == null && panel.Offset == scrolledTo) panel.ScrollBy(scrolledFrom - scrolledTo);
            scrolled = null;
            if (action != null) Queue(action);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { afterClose = null; motion.Dispose(); }
            base.Dispose(disposing);
        }
    }

    sealed class SelectorMenuRenderer : ToolStripRenderer
    {
        const TextFormatFlags Line = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) => e.Graphics.Clear(e.ToolStrip.BackColor);
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e) { }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using var edge = new Pen(Color.FromArgb(10, 10, 10));
            e.Graphics.DrawRectangle(edge, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            var g = e.Graphics;
            bool chosen = e.Item is ToolStripMenuItem { Checked: true }, footer = e.Item.Tag is MenuEntry { Footer: true };
            var face = e.Item.Owner!.BackColor;
            if (footer) face = MixColors(face, Color.Black, .22);
            if (e.Item.Selected) face = MixColors(face, Color.White, e.Item.Pressed ? .04 : .11);
            int width = e.Item.Width, height = e.Item.Height;
            g.SmoothingMode = SmoothingMode.None;
            void Fill(Color color, int x, int y, int w, int h)
            {
                using var brush = new SolidBrush(color);
                g.FillRectangle(brush, x, y, w, h);
            }
            Fill(face, 0, 0, width, height);
            Fill(MixColors(face, Color.White, .10), 0, 0, width, 1);
            Fill(MixColors(face, Color.Black, .45), 0, height - S(2), width, S(2));
            if (chosen) Fill(PlayGreen, 0, 0, S(4), height - S(2));
            if (footer) Fill(Color.FromArgb(10, 10, 10), 0, 0, width, 1);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            if (e.Item.Tag is not MenuEntry entry) return;
            var g = e.Graphics;
            var ink = e.Item.ForeColor;
            var soft = MixColors(e.Item.Owner!.BackColor, ink, .68);
            int height = e.Item.Height - S(2), left = S(13), right = e.Item.Width - S(12), icon = entry.Caption.Length > 0 ? S(26) : S(18);
            if (entry.Draw != null || entry.Icon != null)
            {
                var area = new Rectangle(left, (height - icon) / 2, icon, icon);
                if (entry.Draw != null) entry.Draw(g, area);
                else SoftIcons.Draw(g, entry.Icon!, area, ink, true);
                left += icon + S(10);
            }
            if (entry.Checked)
            {
                SoftIcons.Draw(g, "check-mark", new RectangleF(right - S(17), (height - S(17)) / 2f, S(17), S(17)), LightGreen);
                right -= S(24);
            }
            if (entry.Detail != null)
            {
                int room = S(76);
                TextRenderer.DrawText(g, entry.Detail(), e.TextFont, new Rectangle(right - room, 0, room, height), LightGreen, Line | TextFormatFlags.Right);
                right -= room;
            }
            int width = Math.Max(0, right - left);
            if (entry.Caption.Length == 0) TextRenderer.DrawText(g, entry.Text, e.TextFont, new Rectangle(left, 0, width, height), ink, Line);
            else
            {
                TextRenderer.DrawText(g, entry.Text, LauncherFont.Shared(9, FontStyle.Bold), new Rectangle(left, height / 2 - S(17), width, S(18)), ink, Line);
                TextRenderer.DrawText(g, entry.Caption, LauncherFont.Shared(8), new Rectangle(left, height / 2, width, S(16)), soft, Line);
            }
        }
    }

    void AttachMenu(AnimatedRoundButton trigger, SelectorMenu menu, Color face, Func<IEnumerable<MenuEntry>> entries) =>
        trigger.Click += (_, _) =>
        {
            if (menu.Visible) menu.Close();
            else menu.Open(this, trigger, face, LauncherFont.Shared(9.5f), entries());
        };

    // A painted selector avoids the system ComboBox's unthemed arrow surface.
    sealed class SoftSelector : AnimatedRoundButton
    {
        readonly MainForm owner;
        readonly SelectorMenu menu = new();
        int selectedIndex = -1;
        public List<object> Items { get; } = new();
        public event EventHandler? SelectedIndexChanged;
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public int SelectedIndex
        {
            get => selectedIndex;
            set
            {
                int next = value >= 0 && value < Items.Count ? value : -1;
                if (next == selectedIndex) return;
                selectedIndex = next; Text = SelectedItem?.ToString() ?? "";
                SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
                Invalidate();
            }
        }
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public object? SelectedItem { get => selectedIndex < 0 ? null : Items[selectedIndex]; set => SelectedIndex = Items.IndexOf(value!); }
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public string[]? ItemIcons { get; set; }
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal Func<int, string>? ItemDetail { get; set; }
        internal void RefreshDetails() { if (menu.Visible) menu.Invalidate(true); }
        public SoftSelector(MainForm owner)
        {
            this.owner = owner;
            AccessibleRole = AccessibleRole.ComboBox;
        }
        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (menu.Visible) { menu.Close(); return; }
            menu.Open(owner, this, BackColor, Font, Items.Select((value, index) => new MenuEntry(value.ToString() ?? "",
                ItemIcons is { } icons && index < icons.Length ? icons[index] : null,
                () => { if (!IsDisposed) { Focus(); SelectedIndex = index; } }, index == selectedIndex,
                Detail: ItemDetail is { } detail ? () => detail(index) : null)));
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down)
            {
                if (e.Alt) OnClick(EventArgs.Empty);
                else SelectedIndex = Math.Clamp(selectedIndex + (e.KeyCode == Keys.Down ? 1 : -1), 0, Math.Max(0, Items.Count - 1));
                e.Handled = true; e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.F4) { OnClick(EventArgs.Empty); e.Handled = true; }
            else base.OnKeyDown(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            DrawChevron(e.Graphics, Width - S(20), Height / 2f + FaceOffset, ForeColor, OpenAmount);
        }
        protected override void Dispose(bool disposing) { if (disposing) menu.Dispose(); base.Dispose(disposing); }
    }
}
