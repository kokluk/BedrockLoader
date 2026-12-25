namespace KoklukBedrockModloader;

public sealed partial class MainForm
{
    DialogResult ShowThemedPopup(string title, string message, bool confirmation = false, string? confirmLabel = null, bool destructive = false, string? cancelLabel = null, Form? owner = null)
    {
        using var popup = new RoundedPopupForm(Accent)
        {
            Text = title, FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false,
            StartPosition = FormStartPosition.CenterParent, BackColor = Bg, ForeColor = TextColor,
            ClientSize = new Size(Math.Min(S(600), ClientSize.Width - S(48)), Math.Min(S(460), ClientSize.Height - S(48))),
            Font = Font, Padding = Padding.Empty, AutoScaleMode = AutoScaleMode.Dpi
        };
        var card = new RoundedPanel { Dock = DockStyle.Fill, CornerRadius = S(24), BackColor = Surface, Padding = new Padding(S(24)) };
        popup.Controls.Add(card);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Surface, Margin = Padding.Empty };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, S(64)));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, S(70)));
        var heading = new Label { Text = title, Dock = DockStyle.Fill, ForeColor = TextColor, Font = LauncherFont.Create(16, FontStyle.Bold) };
        var body = new ScrollTextBox { Text = message.ReplaceLineEndings(Environment.NewLine), Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = Surface, ForeColor = TextColor, Font = LauncherFont.Create(10), WordWrap = true, TabStop = false };
        var actions = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = confirmation ? 2 : 1, RowCount = 1, Margin = Padding.Empty, Padding = new Padding(0, S(14), 0, S(6)), BackColor = Surface };
        actions.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        for (int i = 0; i < actions.ColumnCount; i++) actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / actions.ColumnCount));
        var cancel = MakeButton(confirmation ? (cancelLabel ?? T("Cancel", "Vazgeç")) : (confirmLabel ?? T("OK", "Tamam")), () => popup.DialogResult = confirmation ? DialogResult.No : DialogResult.OK);
        cancel.Dock = DockStyle.Fill; cancel.Margin = new Padding(0, 0, confirmation ? S(6) : 0, 0);
        ApplyButtonPalette(cancel); actions.Controls.Add(cancel, 0, 0);
        popup.CancelButton = cancel;
        if (confirmation)
        {
            var accept = MakeButton(confirmLabel ?? T("Allow installation", "Kuruluma izin ver"), () => popup.DialogResult = DialogResult.Yes,
                icon: destructive ? "trash" : null);
            accept.Tag = destructive ? "danger" : "primary"; accept.Dock = DockStyle.Fill; accept.Margin = new Padding(S(6), 0, 0, 0);
            ApplyButtonPalette(accept); actions.Controls.Add(accept, 1, 0);
        }
        // Enter defaults to cancellation; Escape also dismisses without approval.
        popup.AcceptButton = cancel;
        layout.Controls.Add(heading, 0, 0); layout.Controls.Add(body, 0, 1); layout.Controls.Add(actions, 0, 2);
        card.Controls.Add(layout);
        popup.Shown += (_, _) => cancel.Focus();
        return popup.ShowDialog(owner ?? this);
    }

    RoundedPanel WrapPopupInput(TextBox input)
    {
        var field = new RoundedPanel { BackColor = SurfaceAlt, CornerRadius = S(13), Padding = new Padding(S(12), S(7), S(12), 0) };
        input.BorderStyle = BorderStyle.None;
        input.Dock = DockStyle.Fill;
        field.Controls.Add(input);
        field.Click += (_, _) => input.Focus();
        input.Enter += (_, _) => field.Invalidate();
        input.Leave += (_, _) => field.Invalidate();
        field.Paint += (_, e) =>
        {
            if (field.Width < S(4) || field.Height < S(4)) return;
            using var pen = new Pen(input.Focused ? Color.White : MixColors(SurfaceAlt, TextColor, .18));
            e.Graphics.DrawRectangle(pen, 1, 1, field.Width - 3, field.Height - 3);
        };
        return field;
    }

    sealed class PopupToggle(Color accent, Color surface) : CheckBox
    {
        System.Windows.Forms.Timer? slideTimer;
        float position;
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal Color AccentColor { get; set; } = accent;
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal Color TrackColor { get; set; } = surface;
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal bool PlaySoundOnClick { get; set; } = true;
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal string? RowIcon { get; set; }

        protected override Cursor DefaultCursor => Cursors.Hand;

        protected override void OnClick(EventArgs e) { if (PlaySoundOnClick) PlayClick(Checked ? ClickSound.Off : ClickSound.On); base.OnClick(e); }

        bool pressed;
        void SetPressed(bool value) { if (pressed == value) return; pressed = value; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) SetPressed(true); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { SetPressed(false); base.OnMouseUp(e); }
        protected override void OnMouseCaptureChanged(EventArgs e) { if (!Capture) SetPressed(false); base.OnMouseCaptureChanged(e); }

        protected override void OnCheckedChanged(EventArgs e)
        {
            base.OnCheckedChanged(e);
            if (!IsHandleCreated || !Visible || AnimatedRoundButton.ReducedMotion)
            {
                position = Checked ? 1 : 0;
                slideTimer?.Stop();
                Invalidate();
                return;
            }
            if (slideTimer == null)
            {
                slideTimer = new System.Windows.Forms.Timer { Interval = 15 };
                slideTimer.Tick += (_, _) =>
                {
                    float goal = Checked ? 1 : 0;
                    position += (goal - position) * .28f;
                    if (AnimatedRoundButton.ReducedMotion || Math.Abs(goal - position) < .025f)
                    { position = goal; slideTimer.Stop(); }
                    Invalidate();
                };
            }
            slideTimer.Start();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) slideTimer?.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            bool card = RowIcon != null;
            Color textColor = Enabled ? ForeColor : MixColors(BackColor, ForeColor, .52);
            if (RowIcon is { } icon && Width > 2 && Height > 2)
            {
                bool hot = Enabled && ClientRectangle.Contains(PointToClient(Cursor.Position));
                using var background = new SolidBrush(MixColors(BackColor, ForeColor, hot ? .10 : .04));
                e.Graphics.FillRectangle(background, 0, 0, Width, Height);
                PaintCardEdge(e.Graphics, ClientRectangle, background.Color);
                SoftIcons.Draw(e.Graphics, icon, new RectangleF(S(14), (Height - S(22)) / 2f, S(22), S(22)), textColor);
            }
            int top = (Height - S(20)) / 2;
            int trackLeft = card ? Math.Max(2, Width - S(54)) : 2;
            int trackWidth = S(38), thumbWidth = S(19);
            float slide = slideTimer?.Enabled == true ? position : Checked ? 1 : 0;
            Color off = Color.FromArgb(92, 90, 88), on = Color.FromArgb(60, 133, 39);
            Color track = MixColors(off, on, slide);
            if (!Enabled) track = MixColors(BackColor, track, .45);
            using (var edge = new SolidBrush(Color.FromArgb(10, 10, 10))) e.Graphics.FillRectangle(edge, trackLeft, top, trackWidth, S(20));
            using (var fill = new SolidBrush(track)) e.Graphics.FillRectangle(fill, trackLeft + 1, top + 1, trackWidth - 2, S(18));
            using (var mark = new Pen(MixColors(track, Color.White, .75), 2))
            {
                if (slide > .5f) e.Graphics.DrawLine(mark, trackLeft + S(10), top + S(6), trackLeft + S(10), top + S(14));
                else e.Graphics.DrawRectangle(mark, trackLeft + trackWidth - S(13), top + S(7), S(6), S(6));
            }
            Color thumb = Enabled ? Color.FromArgb(208, 209, 212) : MixColors(BackColor, Color.White, .35);
            AnimatedRoundButton.PaintBevel(e.Graphics, new Rectangle(trackLeft + (int)Math.Round((trackWidth - thumbWidth) * slide), top - 1 + (pressed ? 2 : 0), thumbWidth, pressed ? S(20) : S(22)), pressed ? MixColors(thumb, Color.Black, .14) : thumb, pressed ? 1 : S(3));
            if (Focused && ShowFocusCues)
            {
                using var focus = new Pen(Color.White);
                e.Graphics.DrawRectangle(focus, trackLeft - 2, top - S(3), trackWidth + S(3), S(25));
            }
            TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(S(46), 0, Math.Max(0, Width - (card ? S(112) : S(46))), Height), textColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            if (RowIcon != null) Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (RowIcon != null) Invalidate();
        }
    }

    sealed class RoundedPopupForm : Form
    {
        readonly System.Windows.Forms.Timer entranceTimer = new() { Interval = 15 };
        readonly System.Diagnostics.Stopwatch entranceClock = new();
        Point entranceDestination;
        int entranceDistance;
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public Color BorderAccent { get; set; }
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool AnimateEntrance { get; init; } = true;
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public int CornerRadius { get; init; } = S(24);
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public Action<Control>? TrackPopupProximity { get; init; }

        public RoundedPopupForm(Color accent)
        {
            BorderAccent = accent;
            Font = LauncherFont.Create(9);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            DoubleBuffered = true;
            entranceTimer.Tick += (_, _) =>
            {
                double elapsed = entranceClock.Elapsed.TotalMilliseconds;
                double progress = Math.Clamp(elapsed / 150d, 0, 1);
                int offset = (int)Math.Round(entranceDistance * Math.Pow(1 - progress, 3));
                var frame = new Point(entranceDestination.X, entranceDestination.Y + offset);
                if (Location != frame) Location = frame;
                if (progress >= 1)
                {
                    entranceTimer.Stop(); entranceClock.Stop();
                }
            };
        }

        protected override void OnLoad(EventArgs e)
        {
            int inset = (int)Math.Round(9 * DeviceDpi / 96d);
            Padding = new Padding(Math.Max(inset, Padding.Left), Math.Max(inset, Padding.Top),
                Math.Max(inset, Padding.Right), Math.Max(inset, Padding.Bottom));
            base.OnLoad(e);
        }

        protected override void OnPaintBackground(PaintEventArgs e) => e.Graphics.Clear(BackColor);

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (ClientSize.Width < S(5) || ClientSize.Height < S(5)) return;
            PaintCardEdge(e.Graphics, ClientRectangle, BackColor);
        }

        protected override void OnShown(EventArgs e)
        {
            if (TrackPopupProximity != null) TrackPopupProximity(this);
            else if (Owner is MainForm launcher) launcher.TrackProximity(this);
            if (AnimateEntrance && !AnimatedRoundButton.ReducedMotion)
            {
                entranceDestination = Location;
                entranceDistance = (int)Math.Round(14 * DeviceDpi / 96d);
                Location = new Point(entranceDestination.X, entranceDestination.Y + entranceDistance);
                entranceClock.Restart();
                entranceTimer.Start();
            }
            base.OnShown(e);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (!e.Cancel) { entranceTimer.Stop(); entranceClock.Stop(); }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) entranceTimer.Dispose();
            base.Dispose(disposing);
        }

    }
}
