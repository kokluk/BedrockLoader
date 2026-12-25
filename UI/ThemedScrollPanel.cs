namespace KoklukBedrockModloader;

public sealed partial class MainForm
{
    sealed class ThemedScrollPanel : Panel
    {
        static int Gutter => S(16);
        readonly Control content;
        readonly ScrollThumb scrollbar;
        int offset, wheelRemainder;
        bool arranging;
        int MaximumOffset => Math.Max(0, content.Height - ClientSize.Height);

        public ThemedScrollPanel(MainForm owner, Control content)
        {
            this.content = content;
            scrollbar = new ScrollThumb(owner, this);
            Controls.Add(content);
            Controls.Add(scrollbar);
            content.SizeChanged += (_, _) => Arrange();
            TrackFocus(content);
            Arrange();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (scrollbar != null) Arrange();
        }

        void Arrange()
        {
            // Setting the width can change the content height, which calls back into this method.
            if (arranging) return;
            arranging = true;
            try
            {
                for (int pass = 0; pass < 3; pass++)
                {
                    bool overflow = MaximumOffset > 0;
                    int width = Math.Max(0, ClientSize.Width - (overflow ? Gutter : 0));
                    scrollbar.Visible = overflow;
                    scrollbar.SetBounds(Math.Max(0, ClientSize.Width - Gutter), 0, Gutter, ClientSize.Height);
                    if (content.Width == width) break;
                    content.Width = width;
                }
            }
            finally { arranging = false; }
            ScrollTo(offset);
        }

        internal int Offset => offset;
        internal void ScrollToTop() => ScrollTo(0);

        // Returns how far it really moved.
        internal int ScrollBy(int amount)
        {
            int before = offset;
            ScrollTo(offset + amount);
            return offset - before;
        }

        void ScrollTo(int value)
        {
            offset = Math.Clamp(value, 0, MaximumOffset);
            content.Top = -offset;
            scrollbar.Invalidate();
        }

        void TrackFocus(Control parent)
        {
            foreach (Control child in parent.Controls) Track(child);
            parent.ControlAdded += (_, e) => { if (e.Control != null) Track(e.Control); };

            void Track(Control child)
            {
                if (child.TabStop)
                    child.Enter += (_, _) =>
                    {
                        int top = PointToClient(child.PointToScreen(Point.Empty)).Y;
                        if (top < 0) ScrollTo(offset + top);
                        else if (top + child.Height > ClientSize.Height)
                            ScrollTo(offset + top + child.Height - ClientSize.Height);
                    };
                TrackFocus(child);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (MaximumOffset == 0) { base.OnMouseWheel(e); return; }
            wheelRemainder += e.Delta;
            int steps = wheelRemainder / 120;
            wheelRemainder %= 120;
            int lines = SystemInformation.MouseWheelScrollLines;
            ScrollTo(offset - steps * (lines < 0 ? ClientSize.Height : lines * S(16)));
            if (e is HandledMouseEventArgs handled) handled.Handled = true;
        }

        internal static void PaintThumb(Graphics graphics, Rectangle track, Rectangle thumb, Color back, Color ink, bool lit)
        {
            graphics.Clear(back);
            using var trackColor = new SolidBrush(MixColors(back, Color.Black, .35));
            graphics.FillRectangle(trackColor, track);
            AnimatedRoundButton.PaintBevel(graphics, thumb, MixColors(back, ink, lit ? .52 : .34), 0);
        }

        sealed class ScrollThumb : Control
        {
            readonly MainForm owner;
            readonly ThemedScrollPanel panel;
            int dragOffset;
            bool hover;
            int TrackLength => Math.Max(1, Height - S(12));
            int ThumbLength => Math.Clamp((int)(TrackLength * (double)Height / Math.Max(1, panel.content.Height)),
                Math.Min(S(32), TrackLength), TrackLength);
            int Travel => TrackLength - ThumbLength;
            int ThumbTop => S(6) + (int)Math.Round(Travel * panel.offset / (double)Math.Max(1, panel.MaximumOffset));

            public ScrollThumb(MainForm owner, ThemedScrollPanel panel)
            {
                this.owner = owner;
                this.panel = panel;
                AccessibleName = owner.T("Vertical scroll bar", "Dikey kaydırma çubuğu");
                AccessibleRole = AccessibleRole.ScrollBar;
                Cursor = Cursors.Hand;
                TabStop = true;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            }

            protected override void OnPaint(PaintEventArgs e) =>
                PaintThumb(e.Graphics, new Rectangle(S(4), S(6), S(8), TrackLength), new Rectangle(S(4), ThumbTop, S(8), ThumbLength),
                    panel.BackColor, owner.TextColor, hover || Capture || Focused);

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button != MouseButtons.Left) return;
                Focus();
                int relative = e.Y - ThumbTop;
                dragOffset = relative >= 0 && relative < ThumbLength ? relative : ThumbLength / 2;
                Capture = true;
                DragTo(e.Y);
            }

            protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (Capture) DragTo(e.Y); }
            protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (e.Button == MouseButtons.Left) Capture = false; }
            protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); Invalidate(); }
            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }
            protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
            protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

            protected override bool IsInputKey(Keys keyData) =>
                keyData is Keys.Up or Keys.Down or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End || base.IsInputKey(keyData);

            protected override void OnKeyDown(KeyEventArgs e)
            {
                int? target = e.KeyCode switch
                {
                    Keys.Up => panel.offset - 24,
                    Keys.Down => panel.offset + 24,
                    Keys.PageUp => panel.offset - Height,
                    Keys.PageDown => panel.offset + Height,
                    Keys.Home => 0,
                    Keys.End => panel.MaximumOffset,
                    _ => null
                };
                if (target.HasValue) { panel.ScrollTo(target.Value); e.Handled = true; }
                base.OnKeyDown(e);
            }

            void DragTo(int y) => panel.ScrollTo((int)Math.Round((y - dragOffset - S(6)) *
                (double)panel.MaximumOffset / Math.Max(1, Travel)));
        }
    }

    // The same bar lying below a row that is wider than its window.
    sealed class SideSlider : Control
    {
        readonly MainForm owner;
        readonly Control content;
        int grabbed;
        bool hover;
        int View => Parent?.ClientSize.Width ?? Width;
        int Limit => Math.Max(0, content.Width - View);
        int Thumb => Math.Clamp((int)((long)Width * View / Math.Max(1, content.Width)), Math.Min(S(48), Width), Width);
        int ThumbLeft => (int)Math.Round((Width - Thumb) * (double)-content.Left / Math.Max(1, Limit));
        internal bool Needed => Limit > 0;

        public SideSlider(MainForm owner, Control content)
        {
            this.owner = owner; this.content = content;
            AccessibleRole = AccessibleRole.ScrollBar;
            Cursor = Cursors.Hand;
            TabStop = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        internal void MoveTo(int offset)
        {
            content.Left = -Math.Clamp(offset, 0, Limit);
            Invalidate();
        }
        internal void MoveBy(int amount) => MoveTo(-content.Left + amount);

        protected override void OnPaint(PaintEventArgs e)
        {
            int height = S(8), top = (Height - height) / 2;
            ThemedScrollPanel.PaintThumb(e.Graphics, new Rectangle(0, top, Width, height), new Rectangle(ThumbLeft, top, Thumb, height),
                Parent?.BackColor ?? owner.Surface, owner.TextColor, hover || Capture || Focused);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            int inside = e.X - ThumbLeft;
            grabbed = inside >= 0 && inside < Thumb ? inside : Thumb / 2;
            Capture = true;
            DragTo(e.X);
        }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (Capture) DragTo(e.X); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (e.Button == MouseButtons.Left) Capture = false; }
        protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnMouseWheel(MouseEventArgs e) { MoveBy(-e.Delta); if (e is HandledMouseEventArgs handled) handled.Handled = true; }
        protected override bool IsInputKey(Keys keyData) => keyData is Keys.Left or Keys.Right or Keys.Home or Keys.End || base.IsInputKey(keyData);
        protected override void OnKeyDown(KeyEventArgs e)
        {
            int? target = e.KeyCode switch { Keys.Left => -content.Left - S(60), Keys.Right => -content.Left + S(60), Keys.Home => 0, Keys.End => Limit, _ => null };
            if (target.HasValue) { MoveTo(target.Value); e.Handled = true; }
            base.OnKeyDown(e);
        }
        void DragTo(int x) => MoveTo((int)Math.Round((x - grabbed) * (double)Limit / Math.Max(1, Width - Thumb)));
    }
}
