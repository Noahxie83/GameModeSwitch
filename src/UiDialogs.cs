using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace GameModeSwitchApp
{
    internal abstract class ResourceForm : Form
    {
        private readonly List<IDisposable> resources = new List<IDisposable>();

        protected ResourceForm()
        {
            // Every measurement goes through Theme.S, so the form starts at its final scale and
            // WinForms must not multiply it again.
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = CurrentAutoScaleDimensions;
            DoubleBuffered = true;
            Font = Theme.Body;
            ForeColor = Theme.Ink;
        }

        protected T Own<T>(T value) where T : IDisposable
        {
            resources.Add(value);
            return value;
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                foreach (IDisposable resource in resources) resource.Dispose();
                resources.Clear();
            }
        }
    }

    internal abstract class DialogForm : ResourceForm
    {
        protected const int Gutter = 24;

        protected DialogForm(string title)
        {
            Text = title;
            BackColor = Theme.Surface;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowIcon = false;
            ShowInTaskbar = false;
        }

        // The tallest client area that still fits on the current screen with its title bar.
        protected int MaxClientHeight
        {
            get
            {
                Rectangle area = Screen.FromPoint(MousePosition).WorkingArea;
                return area.Height - SystemInformation.CaptionHeight - Theme.S(48);
            }
        }

        // Lays buttons out from the right edge. The last one given sits in the corner.
        protected void PlaceButtons(int y, params RoundedButton[] buttons)
        {
            int right = ClientSize.Width - Theme.S(Gutter);
            for (int i = buttons.Length - 1; i >= 0; i--)
            {
                int width = buttons[i].FitWidth(92);
                buttons[i].SetBounds(right - width, y, width, Theme.S(36));
                right -= width + Theme.S(10);
            }
        }
    }

    // Confirmations and notices. The safe button holds the focus and answers both Enter and Esc.
    internal sealed class PromptDialog : DialogForm
    {
        private readonly RoundedButton safeButton;

        private PromptDialog(string heading, string body, Glyph glyph, Tone tone, List<PlanItem> items,
            List<Callout> notes, string actionText, ButtonKind actionKind, string safeText)
            : base("游戏模式开关")
        {
            int pad = Theme.S(Gutter);
            int badge = Theme.S(40);
            int width = Theme.S(500);
            int inner = width - pad * 2;
            int textX = pad + badge + Theme.S(14);
            int textWidth = width - pad - textX;

            TextBlock title = new TextBlock(heading, Theme.Heading, Theme.Ink);
            TextBlock detail = new TextBlock(body, Theme.Body, Theme.InkSoft);
            ToneBadge mark = new ToneBadge(glyph, tone);
            int titleHeight = title.FitHeight(textWidth);
            int detailHeight = detail.FitHeight(textWidth);
            int textHeight = titleHeight + (detailHeight == 0 ? 0 : Theme.S(6) + detailHeight);
            int top = pad + Math.Max(0, (badge - textHeight) / 2);
            mark.SetBounds(pad, pad, badge, badge);
            title.SetBounds(textX, top, textWidth, titleHeight);
            detail.SetBounds(textX, top + titleHeight + Theme.S(6), textWidth, detailHeight);
            Controls.Add(mark);
            Controls.Add(title);
            Controls.Add(detail);
            int y = pad + Math.Max(badge, textHeight) + Theme.S(18);

            int notesHeight = 0;
            foreach (Callout note in notes) notesHeight += note.FitHeight(inner) + Theme.S(10);
            int buttonBlock = Theme.S(8) + Theme.S(36) + Theme.S(20);

            if (items.Count > 0)
            {
                Card frame = new Card();
                frame.BackColor = Theme.Hover;
                PlanList list = new PlanList(items);
                int edge = Theme.S(4);
                int room = Math.Min(Theme.S(250), MaxClientHeight - y - notesHeight - buttonBlock - Theme.S(12) - edge * 2);
                int full = list.HeightFor(inner - 2);
                int listHeight = Math.Max(Theme.S(60), Math.Min(room, full));
                frame.SetBounds(pad, y, inner, listHeight + edge * 2);
                list.SetBounds(1, edge, inner - 2, listHeight);
                frame.Controls.Add(list);
                Controls.Add(frame);
                y = frame.Bottom + Theme.S(12);
            }

            foreach (Callout note in notes)
            {
                int height = note.FitHeight(inner);
                note.SetBounds(pad, y, inner, height);
                Controls.Add(note);
                y += height + Theme.S(10);
            }

            y += Theme.S(8);
            ClientSize = new Size(width, y + Theme.S(36) + Theme.S(20));

            safeButton = new RoundedButton(safeText, ButtonKind.Outline, Glyph.None);
            safeButton.AlwaysShowFocus = true;
            safeButton.DialogResult = DialogResult.Cancel;
            if (actionText == null) PlaceButtons(y, safeButton);
            else
            {
                RoundedButton action = new RoundedButton(actionText, actionKind, Glyph.None);
                action.AlwaysShowFocus = true;
                action.DialogResult = DialogResult.OK;
                PlaceButtons(y, action, safeButton);
                Controls.Add(action);
            }
            Controls.Add(safeButton);
            AcceptButton = safeButton;
            CancelButton = safeButton;
            ActiveControl = safeButton;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            safeButton.Focus();
        }

        public static bool Confirm(IWin32Window owner, string heading, string body, Tone tone,
            List<PlanItem> items, List<Callout> notes, string actionText, ButtonKind actionKind)
        {
            using (PromptDialog dialog = new PromptDialog(heading, body, Glyph.Alert, tone, items, notes,
                actionText, actionKind, "取消"))
                return dialog.ShowDialog(owner) == DialogResult.OK;
        }

        public static void Notice(IWin32Window owner, string heading, string body, Tone tone)
        {
            Report(owner, heading, body, tone, new List<PlanItem>(), null);
        }

        // Returns true when the user picks the optional action.
        public static bool Report(IWin32Window owner, string heading, string body, Tone tone,
            List<PlanItem> items, string actionText)
        {
            Glyph glyph = tone == Tone.Bad || tone == Tone.Warn ? Glyph.Alert : Glyph.Info;
            using (PromptDialog dialog = new PromptDialog(heading, body, glyph, tone, items, new List<Callout>(),
                actionText, ButtonKind.Outline, "关闭"))
                return dialog.ShowDialog(owner) == DialogResult.OK;
        }
    }

    // Picks one running program and adds it to the given preferences. The caller saves them.
    internal sealed class AppPickerDialog : DialogForm
    {
        private readonly AutoConfig config;
        private readonly List<PickerItem> all;
        private readonly SearchField search;
        private readonly PickerList list;
        private readonly TextBlock problem;
        private readonly RoundedButton add;

        public CandidateApp Added { get; private set; }

        public AppPickerDialog(AutoConfig config, List<CandidateApp> candidates)
            : base("添加软件")
        {
            this.config = config;
            all = WithTitles(candidates);

            int pad = Theme.S(Gutter);
            int width = Theme.S(540);
            int inner = width - pad * 2;
            int y = Theme.S(20);

            TextBlock heading = new TextBlock("选择要识别的软件", Theme.Heading, Theme.Ink);
            TextBlock hint = new TextBlock("列表只包含有窗口的程序，不含 Windows 系统目录。请勿选择安全软件或反作弊组件。",
                Theme.Caption, Theme.InkSoft);
            heading.SetBounds(pad, y, inner, Theme.Heading.Height);
            y = heading.Bottom + Theme.S(4);
            hint.SetBounds(pad, y, inner, hint.FitHeight(inner));
            y = hint.Bottom + Theme.S(14);

            TextBlock label = new TextBlock("搜索名称、窗口标题或路径", Theme.Caption, Theme.Ink);
            label.SetBounds(pad, y, inner, Theme.Caption.Height);
            y = label.Bottom + Theme.S(6);
            search = new SearchField(label.Text);
            search.SetBounds(pad, y, inner, Theme.S(36));
            y = search.Bottom + Theme.S(10);

            int below = Theme.S(8) + Theme.Caption.Height * 2 + Theme.S(10) + Theme.S(36) + Theme.S(20);
            int listHeight = Math.Max(Theme.S(120), Math.Min(Theme.S(272), MaxClientHeight - y - below));
            Card frame = new Card();
            frame.SetBounds(pad, y, inner, listHeight);
            list = new PickerList();
            list.SetBounds(1, Theme.S(4), inner - 2, listHeight - Theme.S(8));
            frame.Controls.Add(list);
            y = frame.Bottom + Theme.S(8);

            problem = new TextBlock("", Theme.Caption, Theme.ToneText(Tone.Bad));
            problem.SetBounds(pad, y, inner, Theme.Caption.Height * 2);
            y = problem.Bottom + Theme.S(10);

            ClientSize = new Size(width, y + Theme.S(36) + Theme.S(20));
            add = new RoundedButton("添加", ButtonKind.Primary, Glyph.None);
            add.AlwaysShowFocus = true;
            RoundedButton cancel = new RoundedButton("取消", ButtonKind.Outline, Glyph.None);
            cancel.AlwaysShowFocus = true;
            cancel.DialogResult = DialogResult.Cancel;
            PlaceButtons(y, add, cancel);

            Controls.AddRange(new Control[] { heading, hint, label, search, frame, problem, add, cancel });
            AcceptButton = add;
            CancelButton = cancel;

            add.Click += delegate { TryAdd(); };
            list.Chosen += delegate { TryAdd(); };
            list.SelectionChanged += delegate
            {
                add.Enabled = list.Selected != null;
                problem.Text = "";
            };
            search.Box.TextChanged += delegate { ApplyFilter(); };
            search.Box.KeyDown += OnSearchKeyDown;
            ApplyFilter();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            search.Box.Focus();
        }

        // The scanner does not return window titles. Read them for display only, and leave the title
        // out when two listed programs share a process name.
        private static List<PickerItem> WithTitles(List<CandidateApp> candidates)
        {
            List<PickerItem> items = new List<PickerItem>();
            foreach (CandidateApp candidate in candidates)
            {
                PickerItem item = new PickerItem();
                item.App = candidate;
                int sameName = 0;
                foreach (CandidateApp other in candidates)
                    if (string.Equals(other.processName, candidate.processName, StringComparison.OrdinalIgnoreCase)) sameName++;
                if (sameName == 1) item.Title = WindowTitle(candidate.processName);
                items.Add(item);
            }
            return items;
        }

        private static string WindowTitle(string processName)
        {
            string title = "";
            try
            {
                foreach (Process process in Process.GetProcessesByName(processName))
                {
                    using (process)
                    {
                        try
                        {
                            if (title.Length == 0) title = process.MainWindowTitle.Trim();
                        }
                        catch (Exception) { }
                    }
                }
            }
            catch (Exception) { }
            return title;
        }

        private static bool Contains(string text, string part)
        {
            return text.IndexOf(part, StringComparison.CurrentCultureIgnoreCase) >= 0;
        }

        private void ApplyFilter()
        {
            string query = search.Box.Text.Trim();
            List<PickerItem> shown = all.FindAll(delegate(PickerItem item)
            {
                return query.Length == 0 || Contains(item.App.processName, query) ||
                    Contains(item.Title, query) || Contains(item.App.executablePath, query);
            });
            if (all.Count == 0)
                list.ShowEmpty(Glyph.Info, Tone.Neutral, "没有可添加的窗口程序", "先打开要添加的软件，再回到这里。");
            else
                list.ShowEmpty(Glyph.Search, Tone.Neutral, "没有匹配的程序", "换一个名称或路径试试。");
            list.SetItems(shown);
        }

        private void OnSearchKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Down || list.Count == 0) return;
            list.Focus();
            if (list.SelectedIndex < 0) list.SelectedIndex = 0;
            e.Handled = true;
        }

        private void TryAdd()
        {
            PickerItem item = list.Selected;
            if (item == null) return;
            if (!SafeCatalog.AddCustom(config, item.App))
            {
                problem.Text = "无法添加 " + item.App.processName + "：它已在支持列表中，或程序路径不可用。";
                return;
            }
            Added = item.App;
            DialogResult = DialogResult.OK;
        }
    }
}
