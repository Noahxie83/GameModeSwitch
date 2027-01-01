using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace GameModeSwitchApp
{
    // Base for surfaces painted in full from a single buffered OnPaint.
    internal abstract class PaintedControl : Control
    {
        protected PaintedControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
        }

        protected Color Backdrop
        {
            get { return Parent == null ? Theme.Canvas : Parent.BackColor; }
        }

        protected abstract void PaintSurface(Graphics g);

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            Draw.Prepare(e.Graphics);
            e.Graphics.Clear(Backdrop);
            PaintSurface(e.Graphics);
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            Invalidate();
        }
    }

    // A rounded surface with a hairline border. BackColor is the surface colour, so children match it.
    internal class Card : Panel
    {
        private Color border = Theme.Hairline;
        public int Radius = Theme.S(10);
        public int HeaderHeight;

        public Card()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Surface;
            TabStop = false;
        }

        public Color Border
        {
            get { return border; }
            set
            {
                if (border == value) return;
                border = value;
                Invalidate();
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            Draw.Prepare(e.Graphics);
            e.Graphics.Clear(Parent == null ? Theme.Canvas : Parent.BackColor);
            Draw.Box(e.Graphics, ClientRectangle, Radius, BackColor, border);
            if (HeaderHeight > 0)
                Draw.HorizontalLine(e.Graphics, 1, HeaderHeight - 1, ClientSize.Width - 2, Theme.Divider);
            PaintContent(e.Graphics);
        }

        protected virtual void PaintContent(Graphics g) { }
    }

    internal enum ButtonKind { Primary, Restore, Outline, Ghost }

    // Stays a real Button: keyboard, dialog results and accessibility come from WinForms.
    internal sealed class RoundedButton : Button
    {
        private bool hover;
        private bool pressed;
        private ButtonKind kind;
        private Glyph glyph;
        public bool AlwaysShowFocus;

        public RoundedButton(string text, ButtonKind kind, Glyph glyph)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            this.kind = kind;
            this.glyph = glyph;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseMnemonic = false;
            Cursor = Cursors.Hand;
            Font = Theme.Body;
            Text = text;
        }

        public ButtonKind Kind
        {
            get { return kind; }
            set
            {
                kind = value;
                Invalidate();
            }
        }

        public Glyph Glyph
        {
            get { return glyph; }
            set
            {
                glyph = value;
                Invalidate();
            }
        }

        private int GlyphSpace
        {
            get { return glyph == Glyph.None ? 0 : Theme.S(15) + (Text.Length == 0 ? 0 : Theme.S(6)); }
        }

        public int FitWidth(int minimum)
        {
            int padding = kind == ButtonKind.Ghost ? Theme.S(10) : Theme.S(18);
            return Math.Max(Theme.S(minimum), Draw.LineWidth(Text, Font) + GlyphSpace + padding * 2);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            hover = true;
            base.OnMouseEnter(e);
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hover = pressed = false;
            base.OnMouseLeave(e);
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) pressed = true;
            base.OnMouseDown(e);
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            pressed = false;
            base.OnMouseUp(e);
            Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space) pressed = true;
            base.OnKeyDown(e);
            Invalidate();
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            pressed = false;
            base.OnKeyUp(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            pressed = false;
            base.OnLostFocus(e);
            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            hover = pressed = false;
            base.OnEnabledChanged(e);
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color backdrop = Parent == null ? Theme.Canvas : Parent.BackColor;
            Draw.Prepare(g);
            g.Clear(backdrop);

            Color fill;
            Color border;
            Color text;
            bool solid = kind == ButtonKind.Primary || kind == ButtonKind.Restore;
            if (!Enabled)
            {
                fill = kind == ButtonKind.Ghost ? backdrop : solid ? Theme.DisabledFill : Theme.Surface;
                border = kind == ButtonKind.Ghost ? backdrop : Theme.Hairline;
                text = kind == ButtonKind.Ghost ? Theme.Muted : Theme.DisabledText;
            }
            else if (solid)
            {
                bool primary = kind == ButtonKind.Primary;
                fill = pressed ? (primary ? Theme.AccentPressed : Theme.EmeraldPressed)
                    : hover ? (primary ? Theme.AccentHover : Theme.EmeraldHover)
                    : primary ? Theme.Accent : Theme.Emerald;
                border = fill;
                text = Color.White;
            }
            else
            {
                bool ghost = kind == ButtonKind.Ghost;
                fill = pressed ? Theme.Hairline : hover ? (ghost ? Theme.Track : Theme.Hover) : ghost ? backdrop : Theme.Surface;
                border = ghost ? fill : hover ? Theme.Faint : Theme.Hairline;
                text = ghost && !hover ? Theme.InkSoft : Theme.Ink;
            }

            int radius = Theme.S(8);
            Draw.Box(g, ClientRectangle, radius, fill, border);
            if (Focused && (ShowFocusCues || AlwaysShowFocus))
            {
                RectangleF ring = ClientRectangle;
                if (solid) ring.Inflate(-Theme.S(3), -Theme.S(3));
                Draw.Outline(g, ring, solid ? radius - Theme.S(3) : radius,
                    solid ? Color.White : Theme.Accent, Theme.Stroke(solid ? 1.5f : 2f));
            }

            int glyphSpace = GlyphSpace;
            int room = Width - Theme.S(8) * 2 - glyphSpace;
            int textWidth = Math.Min(room, Draw.LineWidth(Text, Font));
            int x = (Width - textWidth - glyphSpace) / 2;
            if (glyph != Glyph.None)
            {
                int size = Theme.S(15);
                Draw.Icon(g, glyph, new RectangleF(x, (Height - size) / 2, size, size), text);
            }
            Draw.Line(g, Text, Font, new Rectangle(x + glyphSpace, 0, textWidth + 1, Height), text);
        }
    }

    // One option of the segmented switch. RadioButton supplies arrow keys and the checked state.
    internal sealed class SegmentButton : RadioButton
    {
        private bool hover;

        public SegmentButton(string text)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Appearance = Appearance.Button;
            FlatStyle = FlatStyle.Flat;
            AutoSize = false;
            UseMnemonic = false;
            Cursor = Cursors.Hand;
            Font = Theme.Body;
            Text = text;
        }

        public int FitWidth()
        {
            return Draw.LineWidth(Text, Theme.Strong) + Theme.S(14) * 2;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            hover = true;
            base.OnMouseEnter(e);
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hover = false;
            base.OnMouseLeave(e);
            Invalidate();
        }

        protected override void OnCheckedChanged(EventArgs e)
        {
            base.OnCheckedChanged(e);
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Draw.Prepare(g);
            g.Clear(Parent == null ? Theme.Track : Parent.BackColor);
            int radius = Theme.S(6);
            if (Checked) Draw.Box(g, ClientRectangle, radius, Theme.Surface, Theme.Hairline);
            if (Focused && ShowFocusCues)
                Draw.Outline(g, ClientRectangle, radius, Theme.Accent, Theme.Stroke(2f));
            Color text = !Enabled ? Theme.DisabledText : Checked || hover ? Theme.Ink : Theme.InkSoft;
            Draw.Line(g, Text, Checked ? Theme.Strong : Theme.Body, ClientRectangle, text,
                TextFormatFlags.HorizontalCenter);
        }
    }

    internal sealed class StatusPill : PaintedControl
    {
        private Tone tone;

        public StatusPill()
        {
            Font = Theme.Caption;
            AccessibleRole = AccessibleRole.StaticText;
        }

        public void Show(string text, Tone value)
        {
            tone = value;
            Text = text;
            AccessibleName = "状态：" + text;
            Invalidate();
        }

        public Size Fit()
        {
            return new Size(Draw.LineWidth(Text, Font) + Theme.S(34), Font.Height + Theme.S(10));
        }

        protected override void PaintSurface(Graphics g)
        {
            Draw.Box(g, ClientRectangle, Height / 2f, Theme.ToneFill(tone), Theme.ToneBorder(tone));
            Draw.Dot(g, Theme.S(11), Height / 2f, Theme.S(6), Theme.ToneDot(tone), false);
            Draw.Line(g, Text, Font, new Rectangle(Theme.S(22), 0, Width - Theme.S(28), Height), Theme.ToneText(tone));
        }
    }

    internal sealed class HeaderBar : PaintedControl
    {
        private readonly string subtitle;
        private readonly StatusPill pill = new StatusPill();

        public HeaderBar(string title, string subtitle)
        {
            this.subtitle = subtitle;
            Text = title;
            AccessibleRole = AccessibleRole.StaticText;
            AccessibleName = title;
            AccessibleDescription = subtitle;
            Controls.Add(pill);
        }

        public int FitHeight
        {
            get { return Math.Max(Theme.S(40), Theme.Title.Height + Theme.S(2) + Theme.Caption.Height); }
        }

        public void ShowStatus(string text, Tone tone)
        {
            pill.Show(text, tone);
            PlacePill();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            PlacePill();
        }

        private void PlacePill()
        {
            Size size = pill.Fit();
            pill.SetBounds(Width - size.Width, (Height - size.Height) / 2, size.Width, size.Height);
        }

        protected override void PaintSurface(Graphics g)
        {
            int tile = Theme.S(36);
            Draw.Emblem(g, new RectangleF(0, (Height - tile) / 2, tile, tile));
            int x = tile + Theme.S(12);
            int width = pill.Left - x - Theme.S(12);
            int y = (Height - Theme.Title.Height - Theme.S(2) - Theme.Caption.Height) / 2;
            Draw.Line(g, Text, Theme.Title, new Rectangle(x, y, width, Theme.Title.Height), Theme.Ink);
            Draw.Line(g, subtitle, Theme.Caption,
                new Rectangle(x, y + Theme.Title.Height + Theme.S(2), width, Theme.Caption.Height), Theme.InkSoft);
        }
    }

    // Left: what the state means. Right: the live system proxy value and the rescan button.
    internal sealed class SummaryCard : Card
    {
        private const string ProxyLabel = "系统代理";
        private string headline = "";
        private string hint = "";
        private string proxy = "";
        private Tone tone;
        private Tone proxyTone;
        private readonly RoundedButton rescan;
        private readonly ToolTip tip;

        public SummaryCard(RoundedButton rescan, ToolTip tip)
        {
            this.rescan = rescan;
            this.tip = tip;
            AccessibleRole = AccessibleRole.Grouping;
            Controls.Add(rescan);
        }

        public int FitHeight
        {
            get { return Theme.S(34) + Theme.Heading.Height + Theme.Caption.Height * 2; }
        }

        public void ShowState(string headlineText, string hintText, Tone stateTone, string proxyText, Tone proxyState)
        {
            headline = headlineText;
            hint = hintText;
            tone = stateTone;
            proxy = proxyText;
            proxyTone = proxyState;
            AccessibleName = headline;
            AccessibleDescription = hint + " " + ProxyLabel + "：" + proxy;
            tip.SetToolTip(this, hint + Environment.NewLine + ProxyLabel + "：" + proxy);
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (rescan == null) return;
            int width = rescan.FitWidth(0);
            int height = Theme.S(32);
            rescan.SetBounds(Width - Theme.S(12) - width, (Height - height) / 2, width, height);
        }

        protected override void PaintContent(Graphics g)
        {
            int proxyWidth = Math.Max(Theme.S(168), Math.Min(Theme.S(280), Width * 28 / 100));
            int proxyX = rescan.Left - Theme.S(10) - proxyWidth;
            int dividerX = proxyX - Theme.S(16);
            int x = Theme.S(20);
            int width = dividerX - Theme.S(16) - x;

            int gap = Theme.S(4);
            int hintHeight = Math.Min(Theme.Caption.Height * 2, Draw.WrapHeight(hint, Theme.Caption, width));
            int y = (Height - Theme.Heading.Height - gap - hintHeight) / 2;
            Draw.Line(g, headline, Theme.Heading, new Rectangle(x, y, width, Theme.Heading.Height),
                tone == Tone.Bad || tone == Tone.Warn ? Theme.ToneText(tone) : Theme.Ink);
            Draw.Wrap(g, hint, Theme.Caption,
                new Rectangle(x, y + Theme.Heading.Height + gap, width, hintHeight), Theme.InkSoft);

            Draw.VerticalLine(g, dividerX, Theme.S(18), Height - Theme.S(36), Theme.Hairline);

            int rowHeight = Theme.Strong.Height;
            y = (Height - Theme.Caption.Height - gap - rowHeight) / 2;
            Draw.Line(g, ProxyLabel, Theme.Caption, new Rectangle(proxyX, y, proxyWidth, Theme.Caption.Height), Theme.InkSoft);
            y += Theme.Caption.Height + gap;
            Draw.Dot(g, proxyX, y + rowHeight / 2f, Theme.S(7), Theme.ToneDot(proxyTone), proxyTone == Tone.Neutral);
            Draw.Line(g, proxy, Theme.Strong,
                new Rectangle(proxyX + Theme.S(14), y, proxyWidth - Theme.S(14), rowHeight),
                proxyTone == Tone.Bad ? Theme.ToneText(proxyTone) : Theme.Ink);
        }
    }

    // Shared behaviour for the owner-drawn lists: layout, scrolling, hover, selection, keys and
    // accessibility. Rows can differ in height.
    internal abstract class RowList : PaintedControl
    {
        private readonly VScrollBar bar = new VScrollBar();
        private readonly ToolTip tip = new ToolTip();
        private int[] tops = new int[1];
        private bool scrolls;
        private int hover = -1;
        private int selected = -1;
        private int downRow = -1;
        private float wheelRest;
        private string emptyTitle = "";
        private string emptyHint = "";
        private Glyph emptyGlyph = Glyph.Check;
        private Tone emptyTone = Tone.Good;

        public event EventHandler SelectionChanged;

        protected RowList()
        {
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            AccessibleRole = AccessibleRole.List;
            bar.Visible = false;
            bar.TabStop = false;
            bar.Cursor = Cursors.Default;
            bar.ValueChanged += delegate
            {
                HoverUnderPointer();
                Invalidate();
            };
            Controls.Add(bar);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) tip.Dispose();
            base.Dispose(disposing);
        }

        public abstract int Count { get; }
        protected abstract int MeasureRow(int index, int width);
        protected abstract void PaintRow(Graphics g, int index, Rectangle bounds, bool hot, bool isSelected);
        protected abstract string DescribeRow(int index);
        protected virtual bool Selectable { get { return true; } }
        protected virtual string RowTip(int index) { return ""; }
        protected virtual AccessibleRole RowRole { get { return AccessibleRole.ListItem; } }
        protected virtual AccessibleStates RowState(int index) { return AccessibleStates.None; }
        protected virtual bool IsHotSpot(int index, Point point) { return false; }
        protected virtual void OnRowClick(int index, Point point) { }
        protected virtual void OnRowActivate(int index) { }

        public int ContentHeight { get { return tops[tops.Length - 1]; } }
        protected int ViewWidth { get { return Math.Max(0, ClientSize.Width - (scrolls ? bar.Width : 0)); } }
        private int Offset { get { return scrolls ? bar.Value : 0; } }

        public int SelectedIndex
        {
            get { return selected; }
            set
            {
                Select(value);
                if (selected >= 0) EnsureVisible(selected);
            }
        }

        private void Select(int index)
        {
            int next = Selectable && index >= 0 && index < Count ? index : -1;
            if (next == selected) return;
            selected = next;
            if (selected >= 0) AccessibilityNotifyClients(AccessibleEvents.Focus, selected);
            Invalidate();
            if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
        }

        public void ShowEmpty(Glyph glyph, Tone tone, string title, string hint)
        {
            emptyGlyph = glyph;
            emptyTone = tone;
            emptyTitle = title;
            emptyHint = hint;
            if (Count == 0) AccessibleDescription = title + " " + hint;
            Invalidate();
        }

        // Call after the rows change. Keeps the scroll position where it is still valid.
        protected void RowsChanged(int nextSelected)
        {
            hover = downRow = -1;
            selected = -1;
            Relayout();
            AccessibleDescription = Count == 0 ? emptyTitle + " " + emptyHint : null;
            selected = nextSelected >= 0 && nextSelected < Count ? nextSelected : -1;
            Invalidate();
            HoverUnderPointer();
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.Reorder, -1);
            if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
        }

        private int Measure(int width)
        {
            int count = Count;
            tops = new int[count + 1];
            for (int i = 0; i < count; i++) tops[i + 1] = tops[i] + MeasureRow(i, width);
            return tops[count];
        }

        public int HeightFor(int width)
        {
            return Measure(width);
        }

        private void Relayout()
        {
            int view = ClientSize.Height;
            int total = Measure(Math.Max(1, ClientSize.Width));
            scrolls = view > 0 && total > view;
            if (scrolls)
            {
                total = Measure(Math.Max(1, ClientSize.Width - bar.Width));
                bar.SetBounds(ClientSize.Width - bar.Width, 0, bar.Width, view);
                int value = Math.Max(0, Math.Min(bar.Value, total - view));
                bar.Value = 0;
                bar.Maximum = Math.Max(0, total - 1);
                bar.LargeChange = view;
                bar.SmallChange = Math.Max(1, tops[1]);
                bar.Value = value;
            }
            else bar.Value = 0;
            bar.Visible = scrolls;
            if (!Selectable) TabStop = scrolls;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Relayout();
        }

        private void ScrollTo(int value)
        {
            if (scrolls) bar.Value = Math.Max(0, Math.Min(value, ContentHeight - ClientSize.Height));
        }

        private void EnsureVisible(int index)
        {
            if (!scrolls) return;
            if (tops[index] < bar.Value) ScrollTo(tops[index]);
            else if (tops[index + 1] > bar.Value + ClientSize.Height) ScrollTo(tops[index + 1] - ClientSize.Height);
        }

        private int IndexAt(int y)
        {
            int position = y + Offset;
            if (y < 0 || y >= ClientSize.Height) return -1;
            for (int i = 0; i + 1 < tops.Length; i++)
                if (position >= tops[i] && position < tops[i + 1]) return i;
            return -1;
        }

        protected Rectangle RowBounds(int index)
        {
            return new Rectangle(0, tops[index] - Offset, ViewWidth, tops[index + 1] - tops[index]);
        }

        private void SetHover(int index)
        {
            if (index == hover) return;
            hover = index;
            tip.SetToolTip(this, index < 0 ? "" : RowTip(index));
            Invalidate();
        }

        // Rows can move under a still pointer after a refresh or a scroll.
        private void HoverUnderPointer()
        {
            if (!IsHandleCreated) return;
            Point point = PointToClient(MousePosition);
            bool inside = Visible && ClientRectangle.Contains(point) && point.X < ViewWidth;
            SetHover(inside ? IndexAt(point.Y) : -1);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int index = IndexAt(e.Y);
            SetHover(index);
            Cursor = index >= 0 && IsHotSpot(index, e.Location) ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            SetHover(-1);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (CanSelect) Focus();
            downRow = e.Button == MouseButtons.Left ? IndexAt(e.Y) : -1;
            // No scrolling here: a half-visible row must stay under the pointer until the click ends.
            if (downRow >= 0) Select(downRow);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int index = IndexAt(e.Y);
            if (e.Button == MouseButtons.Left && index >= 0 && index == downRow) OnRowClick(index, e.Location);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!scrolls) return;
            int lines = SystemInformation.MouseWheelScrollLines;
            float step = lines < 0 ? ClientSize.Height : lines * Theme.S(24);
            wheelRest += e.Delta * step / 120f;
            int whole = (int)wheelRest;
            wheelRest -= whole;
            ScrollTo(bar.Value - whole);
            HandledMouseEventArgs handled = e as HandledMouseEventArgs;
            if (handled != null) handled.Handled = true;
        }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Up:
                case Keys.Down:
                case Keys.Home:
                case Keys.End:
                case Keys.PageUp:
                case Keys.PageDown:
                    return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Handled || e.Modifiers != Keys.None || Count == 0) return;
            int page = Math.Max(1, ClientSize.Height);
            if (!Selectable)
            {
                switch (e.KeyCode)
                {
                    case Keys.Up: ScrollTo(Offset - Theme.S(24)); break;
                    case Keys.Down: ScrollTo(Offset + Theme.S(24)); break;
                    case Keys.PageUp: ScrollTo(Offset - page); break;
                    case Keys.PageDown: ScrollTo(Offset + page); break;
                    case Keys.Home: ScrollTo(0); break;
                    case Keys.End: ScrollTo(ContentHeight); break;
                    default: return;
                }
                e.Handled = true;
                return;
            }
            int rows = Math.Max(1, page / Math.Max(1, tops[1]));
            int next = selected;
            switch (e.KeyCode)
            {
                case Keys.Up: next = selected < 0 ? Count - 1 : selected - 1; break;
                case Keys.Down: next = selected + 1; break;
                case Keys.PageUp: next = selected - rows; break;
                case Keys.PageDown: next = selected + rows; break;
                case Keys.Home: next = 0; break;
                case Keys.End: next = Count - 1; break;
                case Keys.Space:
                    if (selected >= 0) OnRowActivate(selected);
                    e.Handled = true;
                    return;
                default: return;
            }
            SelectedIndex = Math.Max(0, Math.Min(Count - 1, next));
            e.Handled = true;
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }

        protected override void PaintSurface(Graphics g)
        {
            if (Count == 0) PaintEmpty(g);
            for (int i = 0; i < Count && i + 1 < tops.Length; i++)
            {
                Rectangle bounds = RowBounds(i);
                if (bounds.Bottom <= 0) continue;
                if (bounds.Top >= ClientSize.Height) break;
                PaintRow(g, i, bounds, i == hover, i == selected);
                if (i == selected && Focused && ShowFocusCues)
                    Draw.Outline(g, bounds, Theme.S(4), Theme.Accent, Theme.Stroke(2f));
            }
            if (selected < 0 && Focused && ShowFocusCues)
                Draw.Outline(g, new Rectangle(0, 0, ViewWidth, Height), Theme.S(4), Theme.Accent, Theme.Stroke(2f));
        }

        private void PaintEmpty(Graphics g)
        {
            if (emptyTitle.Length == 0) return;
            int width = Math.Min(Width - Theme.S(32), Theme.S(440));
            int badge = Theme.S(40);
            int titleHeight = Theme.Strong.Height;
            int hintHeight = Draw.WrapHeight(emptyHint, Theme.Caption, width);
            int full = badge + Theme.S(12) + titleHeight + Theme.S(4) + hintHeight;
            bool showBadge = full + Theme.S(8) <= Height;
            int y = Math.Max(0, (Height - (showBadge ? full : full - badge - Theme.S(12))) / 2);
            int x = (Width - width) / 2;
            if (showBadge)
            {
                Draw.Badge(g, emptyGlyph, new RectangleF((Width - badge) / 2, y, badge, badge), emptyTone);
                y += badge + Theme.S(12);
            }
            Draw.Line(g, emptyTitle, Theme.Strong, new Rectangle(x, y, width, titleHeight), Theme.Ink,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis);
            y += titleHeight + Theme.S(4);
            if (hintHeight <= Theme.Caption.Height * 3 / 2)
                Draw.Line(g, emptyHint, Theme.Caption, new Rectangle(x, y, width, hintHeight), Theme.InkSoft,
                    TextFormatFlags.HorizontalCenter);
            else Draw.Wrap(g, emptyHint, Theme.Caption, new Rectangle(x, y, width, hintHeight), Theme.InkSoft);
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            return new ListAccessible(this);
        }

        private sealed class ListAccessible : ControlAccessibleObject
        {
            private readonly RowList list;

            public ListAccessible(RowList list) : base(list)
            {
                this.list = list;
            }

            public override int GetChildCount()
            {
                return list.Count;
            }

            public override AccessibleObject GetChild(int index)
            {
                return index >= 0 && index < list.Count ? new RowAccessible(list, index) : null;
            }

            public override AccessibleObject GetFocused()
            {
                return list.Focused ? (GetChild(list.selected) ?? this) : null;
            }

            public override AccessibleObject GetSelected()
            {
                return GetChild(list.selected);
            }
        }

        private sealed class RowAccessible : AccessibleObject
        {
            private readonly RowList list;
            private readonly int index;

            public RowAccessible(RowList list, int index)
            {
                this.list = list;
                this.index = index;
            }

            private bool Alive { get { return index < list.Count && index + 1 < list.tops.Length; } }

            public override string Name { get { return Alive ? list.DescribeRow(index) : ""; } }

            public override AccessibleRole Role { get { return list.RowRole; } }

            public override AccessibleObject Parent { get { return list.AccessibilityObject; } }

            public override Rectangle Bounds
            {
                get { return Alive ? list.RectangleToScreen(list.RowBounds(index)) : Rectangle.Empty; }
            }

            public override AccessibleStates State
            {
                get
                {
                    if (!Alive) return AccessibleStates.Unavailable;
                    AccessibleStates state = list.RowState(index);
                    Rectangle bounds = list.RowBounds(index);
                    if (bounds.Bottom <= 0 || bounds.Top >= list.ClientSize.Height) state |= AccessibleStates.Offscreen;
                    if (!list.Selectable) return state;
                    state |= AccessibleStates.Selectable | AccessibleStates.Focusable;
                    if (index == list.selected)
                        state |= AccessibleStates.Selected | (list.Focused ? AccessibleStates.Focused : AccessibleStates.None);
                    return state;
                }
            }

            public override void Select(AccessibleSelection flags)
            {
                if (!Alive) return;
                if ((flags & AccessibleSelection.TakeFocus) != 0) list.Focus();
                list.SelectedIndex = index;
            }

            public override void DoDefaultAction()
            {
                if (Alive) list.OnRowActivate(index);
            }
        }
    }

    internal sealed class AppRow
    {
        public string Key = "";
        public string Name = "";
        public string Meta = "";
        public string TypeText = "";
        public string Tip = "";
        public bool On;
        public bool IsProxy;
        public bool DefaultExcluded;
        public bool Running;
        public Tone Dot;
        public AppEntry Entry;
    }

    // The main list. The switch decides whether an item is included.
    internal sealed class AppList : RowList
    {
        private List<AppRow> rows = new List<AppRow>();
        private bool locked;

        public event Action<AppRow> ToggleRequested;

        public AppList()
        {
            // Two quick clicks on a switch must count as two clicks.
            SetStyle(ControlStyles.StandardDoubleClick, false);
        }

        public override int Count { get { return rows.Count; } }
        public AppRow Selected { get { return SelectedIndex < 0 ? null : rows[SelectedIndex]; } }

        // Still scrolls and selects while locked, but no switch can change.
        public bool Locked
        {
            get { return locked; }
            set
            {
                locked = value;
                Invalidate();
            }
        }

        public void SetRows(List<AppRow> next)
        {
            string key = Selected == null ? null : Selected.Key;
            rows = next;
            RowsChanged(key == null ? -1 : rows.FindIndex(delegate(AppRow row) { return row.Key == key; }));
        }

        private static int TextLeft { get { return Theme.S(18) + Theme.S(36) + Theme.S(14); } }

        protected override int MeasureRow(int index, int width)
        {
            return Math.Max(Theme.S(50), Theme.Strong.Height + Theme.Caption.Height + Theme.S(15));
        }

        protected override bool IsHotSpot(int index, Point point)
        {
            return !locked && point.X < TextLeft;
        }

        protected override void OnRowClick(int index, Point point)
        {
            if (IsHotSpot(index, point)) OnRowActivate(index);
        }

        protected override void OnRowActivate(int index)
        {
            if (!locked && ToggleRequested != null) ToggleRequested(rows[index]);
        }

        protected override string RowTip(int index)
        {
            return rows[index].Tip;
        }

        protected override AccessibleRole RowRole { get { return AccessibleRole.CheckButton; } }

        protected override AccessibleStates RowState(int index)
        {
            return (rows[index].On ? AccessibleStates.Checked : AccessibleStates.None) |
                (locked ? AccessibleStates.Unavailable : AccessibleStates.None);
        }

        protected override string DescribeRow(int index)
        {
            AppRow row = rows[index];
            return row.Name + "，" + row.TypeText + "，" + row.Meta;
        }

        protected override void PaintRow(Graphics g, int index, Rectangle bounds, bool hot, bool isSelected)
        {
            AppRow row = rows[index];
            if (hot || isSelected)
                using (SolidBrush brush = new SolidBrush(isSelected ? Theme.AccentTint : Theme.Hover))
                    g.FillRectangle(brush, bounds);

            int left = TextLeft;
            int middle = bounds.Y + bounds.Height / 2;
            Draw.Toggle(g, new RectangleF(bounds.X + Theme.S(18), middle - Theme.S(10), Theme.S(36), Theme.S(20)),
                row.On, !locked, hot);

            int chipWidth = Draw.LineWidth(row.TypeText, Theme.Caption) + Theme.S(16);
            int chipHeight = Theme.Caption.Height + Theme.S(6);
            Rectangle chip = new Rectangle(bounds.Right - Theme.S(18) - chipWidth, middle - chipHeight / 2, chipWidth, chipHeight);
            Draw.Box(g, chip, Theme.S(6), Theme.ToneFill(Tone.Neutral), Theme.ToneBorder(Tone.Neutral));
            Draw.Line(g, row.TypeText, Theme.Caption, chip, Theme.InkSoft, TextFormatFlags.HorizontalCenter);
            int dotX = chip.Left - Theme.S(16);
            Draw.Dot(g, dotX, middle, Theme.S(7), Theme.ToneDot(row.Dot), row.Dot == Tone.Neutral);

            int width = dotX - Theme.S(12) - left;
            int y = bounds.Y + (bounds.Height - Theme.Strong.Height - Theme.S(1) - Theme.Caption.Height) / 2;
            Draw.Line(g, row.Name, Theme.Strong, new Rectangle(left, y, width, Theme.Strong.Height),
                row.Running ? Theme.Ink : Theme.InkSoft);
            Draw.Line(g, row.Meta, Theme.Caption,
                new Rectangle(left, y + Theme.Strong.Height + Theme.S(1), width, Theme.Caption.Height),
                row.Dot == Tone.Warn || row.Dot == Tone.Bad ? Theme.ToneText(row.Dot) : Theme.InkSoft);

            if (index < rows.Count - 1)
                Draw.HorizontalLine(g, left, bounds.Bottom - 1, bounds.Right - Theme.S(18) - left, Theme.Divider);
        }
    }

    internal sealed class PlanItem
    {
        public readonly string Title;
        public readonly string Detail;
        public readonly string Side;
        public readonly Tone Tone;

        public PlanItem(string title, string detail, string side, Tone tone)
        {
            Title = title;
            Detail = detail;
            Side = side;
            Tone = tone;
        }
    }

    // Read-only lines in a confirmation. Text wraps, so nothing the user approves is cut off.
    internal sealed class PlanList : RowList
    {
        private readonly List<PlanItem> items;

        public PlanList(List<PlanItem> items)
        {
            this.items = items;
            AccessibleName = "将执行的操作";
        }

        public override int Count { get { return items == null ? 0 : items.Count; } }
        protected override bool Selectable { get { return false; } }

        private static int TextLeft { get { return Theme.S(32); } }

        private static int TextWidth(PlanItem item, int width)
        {
            int side = item.Side.Length == 0 ? 0 : Draw.LineWidth(item.Side, Theme.Caption) + Theme.S(12);
            return width - TextLeft - Theme.S(14) - side;
        }

        protected override int MeasureRow(int index, int width)
        {
            PlanItem item = items[index];
            int height = Theme.S(20) + Draw.WrapHeight(item.Title, Theme.Strong, TextWidth(item, width));
            if (item.Detail.Length > 0)
                height += Theme.S(2) + Draw.WrapHeight(item.Detail, Theme.Caption, width - TextLeft - Theme.S(14));
            return height;
        }

        protected override string DescribeRow(int index)
        {
            PlanItem item = items[index];
            return item.Title + " " + item.Side + " " + item.Detail;
        }

        protected override void PaintRow(Graphics g, int index, Rectangle bounds, bool hot, bool isSelected)
        {
            PlanItem item = items[index];
            int y = bounds.Y + Theme.S(10);
            int width = TextWidth(item, bounds.Width);
            int titleHeight = Draw.WrapHeight(item.Title, Theme.Strong, width);
            Draw.Dot(g, Theme.S(15), y + Theme.Strong.Height / 2f, Theme.S(7), Theme.ToneDot(item.Tone), false);
            Draw.Wrap(g, item.Title, Theme.Strong, new Rectangle(TextLeft, y, width, titleHeight), Theme.Ink);
            if (item.Side.Length > 0)
                Draw.Line(g, item.Side, Theme.Caption,
                    new Rectangle(TextLeft + width, y, bounds.Width - TextLeft - width - Theme.S(14), Theme.Strong.Height),
                    Theme.InkSoft, TextFormatFlags.Right);
            if (item.Detail.Length > 0)
                Draw.Wrap(g, item.Detail, Theme.Caption,
                    new Rectangle(TextLeft, y + titleHeight + Theme.S(2), bounds.Width - TextLeft - Theme.S(14),
                        bounds.Bottom - y - titleHeight - Theme.S(10)),
                    item.Tone == Tone.Warn || item.Tone == Tone.Bad ? Theme.ToneText(item.Tone) : Theme.InkSoft);
            if (index < items.Count - 1)
                Draw.HorizontalLine(g, TextLeft, bounds.Bottom - 1, bounds.Width - TextLeft - Theme.S(14), Theme.Hairline);
        }
    }

    internal sealed class PickerItem
    {
        public CandidateApp App;
        public string Title = "";
    }

    internal sealed class PickerList : RowList
    {
        private List<PickerItem> items = new List<PickerItem>();

        public event EventHandler Chosen;

        public PickerList()
        {
            AccessibleName = "正在运行的窗口程序";
        }

        public override int Count { get { return items.Count; } }
        public PickerItem Selected { get { return SelectedIndex < 0 ? null : items[SelectedIndex]; } }

        public void SetItems(List<PickerItem> next)
        {
            PickerItem current = Selected;
            items = next;
            RowsChanged(current == null ? -1 : items.IndexOf(current));
        }

        protected override int MeasureRow(int index, int width)
        {
            return Math.Max(Theme.S(50), Theme.Strong.Height + Theme.Caption.Height + Theme.S(15));
        }

        protected override string DescribeRow(int index)
        {
            return items[index].App.processName + " " + items[index].Title + " " + items[index].App.executablePath;
        }

        protected override string RowTip(int index)
        {
            string title = items[index].Title;
            return (title.Length == 0 ? "" : title + Environment.NewLine) + items[index].App.executablePath;
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button == MouseButtons.Left && SelectedIndex >= 0 && RowBounds(SelectedIndex).Contains(e.Location) && Chosen != null)
                Chosen(this, EventArgs.Empty);
        }

        protected override void PaintRow(Graphics g, int index, Rectangle bounds, bool hot, bool isSelected)
        {
            PickerItem item = items[index];
            if (hot || isSelected)
                using (SolidBrush brush = new SolidBrush(isSelected ? Theme.AccentTint : Theme.Hover))
                    g.FillRectangle(brush, bounds);
            int left = Theme.S(16);
            int width = bounds.Width - left * 2;
            int y = bounds.Y + (bounds.Height - Theme.Strong.Height - Theme.S(1) - Theme.Caption.Height) / 2;
            int nameWidth = Math.Min(width, Draw.LineWidth(item.App.processName, Theme.Strong) + 1);
            Draw.Line(g, item.App.processName, Theme.Strong, new Rectangle(left, y, nameWidth, Theme.Strong.Height), Theme.Ink);
            int titleX = left + nameWidth + Theme.S(10);
            Draw.Line(g, item.Title, Theme.Caption,
                new Rectangle(titleX, y, bounds.Width - left - titleX, Theme.Strong.Height), Theme.InkSoft);
            Draw.Line(g, item.App.executablePath, Theme.Caption,
                new Rectangle(left, y + Theme.Strong.Height + Theme.S(1), width, Theme.Caption.Height),
                Theme.InkSoft, TextFormatFlags.PathEllipsis);
            if (index < items.Count - 1)
                Draw.HorizontalLine(g, left, bounds.Bottom - 1, width, Theme.Divider);
        }
    }

    internal sealed class TextBlock : PaintedControl
    {
        private readonly Color color;

        public TextBlock(string text, Font font, Color color)
        {
            this.color = color;
            Font = font;
            Text = text;
            AccessibleRole = AccessibleRole.StaticText;
        }

        public int FitHeight(int width)
        {
            return Draw.WrapHeight(Text, Font, width);
        }

        protected override void PaintSurface(Graphics g)
        {
            Draw.Wrap(g, Text, Font, ClientRectangle, color);
        }
    }

    // A tinted note with a leading glyph.
    internal sealed class Callout : PaintedControl
    {
        private readonly Tone tone;

        public Callout(string text, Tone tone)
        {
            this.tone = tone;
            Font = Theme.Caption;
            Text = text;
            AccessibleRole = AccessibleRole.StaticText;
        }

        private static int TextLeft { get { return Theme.S(38); } }

        public int FitHeight(int width)
        {
            return Draw.WrapHeight(Text, Font, width - TextLeft - Theme.S(14)) + Theme.S(20);
        }

        protected override void PaintSurface(Graphics g)
        {
            Draw.Box(g, ClientRectangle, Theme.S(8), Theme.ToneFill(tone), Theme.ToneBorder(tone));
            int size = Theme.S(16);
            Draw.Icon(g, tone == Tone.Accent ? Glyph.Info : Glyph.Alert,
                new RectangleF(Theme.S(13), Theme.S(10) + (Font.Height - size) / 2f, size, size), Theme.ToneText(tone), 1.8f);
            Draw.Wrap(g, Text, Font,
                new Rectangle(TextLeft, Theme.S(10), Width - TextLeft - Theme.S(14), Height - Theme.S(20)), Theme.ToneText(tone));
        }
    }

    internal sealed class ToneBadge : PaintedControl
    {
        private readonly Glyph glyph;
        private readonly Tone tone;

        public ToneBadge(Glyph glyph, Tone tone)
        {
            this.glyph = glyph;
            this.tone = tone;
            AccessibleRole = AccessibleRole.Graphic;
        }

        protected override void PaintSurface(Graphics g)
        {
            Draw.Badge(g, glyph, ClientRectangle, tone);
        }
    }

    // A rounded frame around a native text box, so input methods and editing keys work as usual.
    internal sealed class SearchField : Card
    {
        public readonly TextBox Box = new TextBox();

        public SearchField(string accessibleName)
        {
            Radius = Theme.S(8);
            Cursor = Cursors.IBeam;
            Border = Theme.Faint;
            Box.BorderStyle = BorderStyle.None;
            Box.BackColor = BackColor;
            Box.ForeColor = Theme.Ink;
            Box.Font = Theme.Body;
            Box.AccessibleName = accessibleName;
            Box.Enter += delegate { Border = Theme.Accent; };
            Box.Leave += delegate { Border = Theme.Faint; };
            Controls.Add(Box);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Box == null) return;
            int left = Theme.S(36);
            Box.SetBounds(left, (Height - Box.Height) / 2, Width - left - Theme.S(12), Box.Height);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Box.Focus();
        }

        protected override void PaintContent(Graphics g)
        {
            int size = Theme.S(16);
            Draw.Icon(g, Glyph.Search, new RectangleF(Theme.S(12), (Height - size) / 2, size, size), Theme.InkSoft);
        }
    }
}
