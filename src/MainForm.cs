using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using JsonObject = System.Collections.Generic.Dictionary<string, object>;

namespace GameModeSwitchApp
{
    internal sealed class MainForm : ResourceForm
    {
        private const string EnableText = "进入游戏模式";
        private const string RestoreText = "一键恢复原状";
        private const string IssueMark = "[注意] ";

        private readonly SwitchEngine engine;
        private readonly string recoveryDocPath;
        private AutoConfig config;
        private string configError;

        // The latest read-only snapshots. Operations take their own fresh copies.
        private ScanResult scan;
        private string scanError;
        private BackupLoadResult backup;
        private bool busy;
        private bool logExpanded;

        private HeaderBar header;
        private SummaryCard summary;
        private RoundedButton rescanButton;
        private RoundedButton enableButton;
        private RoundedButton restoreButton;
        private Card listCard;
        private Card segments;
        private SegmentButton detectedTab;
        private SegmentButton allTab;
        private RoundedButton addButton;
        private RoundedButton removeButton;
        private AppList list;
        private Card logCard;
        private TextBox logBox;
        private Label latest;
        private RoundedButton logButton;
        private RoundedButton reportButton;
        private RoundedButton recoveryButton;
        private Label footer;

        public MainForm()
        {
            string directory = AppDomain.CurrentDomain.BaseDirectory;
            engine = new SwitchEngine(directory);
            recoveryDocPath = Path.Combine(directory, "RECOVERY.zh-CN.md");
            BuildUi();
            LoadPreferences();
            header.ShowStatus("扫描中", Tone.Accent);
            summary.ShowState("正在扫描", "只读取当前状态，不做任何修改。", Tone.Accent, "正在读取", Tone.Neutral);
            UpdateControls();
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) Theme.DisposeFonts();
        }

        // Paint the window first, then scan.
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            BeginInvoke((MethodInvoker)delegate { RefreshAll(true); });
        }

        private void BuildUi()
        {
            Text = "游戏模式开关";
            BackColor = Theme.Canvas;
            StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Own(CreateAppIcon()); }
            catch (Exception) { }
            ToolTip tips = Own(new ToolTip());

            header = new HeaderBar("游戏模式开关", "自动识别普通代理与远程软件 · 可恢复");

            rescanButton = new RoundedButton("重新扫描", ButtonKind.Ghost, Glyph.Refresh);
            rescanButton.Click += delegate { Rescan(); };
            summary = new SummaryCard(rescanButton, tips);

            enableButton = new RoundedButton(EnableText, ButtonKind.Primary, Glyph.None);
            enableButton.Font = Theme.Action;
            enableButton.Click += delegate { StartEnable(); };
            restoreButton = new RoundedButton(RestoreText, ButtonKind.Outline, Glyph.None);
            restoreButton.Font = Theme.Action;
            restoreButton.Click += delegate { StartRestore(); };

            detectedTab = new SegmentButton("已检测");
            detectedTab.Checked = true;
            allTab = new SegmentButton("全部支持");
            detectedTab.CheckedChanged += delegate { ShowRows(); };
            segments = new Card();
            segments.BackColor = Theme.Track;
            segments.Border = Theme.Track;
            segments.Radius = Theme.S(8);
            segments.AccessibleName = "列表范围";
            segments.AccessibleRole = AccessibleRole.Grouping;
            segments.Controls.Add(detectedTab);
            segments.Controls.Add(allTab);

            addButton = new RoundedButton("添加", ButtonKind.Ghost, Glyph.Plus);
            addButton.AccessibleName = "添加软件";
            addButton.Click += delegate { AddApp(); };
            removeButton = new RoundedButton("移除", ButtonKind.Ghost, Glyph.Minus);
            removeButton.AccessibleName = "移除所选的自定义软件";
            removeButton.Click += delegate { RemoveSelected(); };
            tips.SetToolTip(addButton, "从正在运行的窗口程序中添加");
            tips.SetToolTip(removeButton, "移除选中的自定义软件");

            list = new AppList();
            list.AccessibleName = "识别列表";
            list.ToggleRequested += ToggleRow;
            list.SelectionChanged += delegate { UpdateControls(); };
            list.ShowEmpty(Glyph.Refresh, Tone.Accent, "正在扫描", "");
            listCard = new Card();
            listCard.Controls.AddRange(new Control[] { segments, addButton, removeButton, list });

            logBox = new TextBox();
            logBox.Multiline = true;
            logBox.ReadOnly = true;
            logBox.BorderStyle = BorderStyle.None;
            logBox.ScrollBars = ScrollBars.Vertical;
            logBox.BackColor = Theme.Surface;
            logBox.ForeColor = Theme.InkSoft;
            logBox.Font = Theme.Caption;
            logBox.AccessibleName = "操作记录";
            logCard = new Card();
            logCard.Visible = false;
            logCard.Controls.Add(logBox);

            latest = MakeLine();
            logButton = new RoundedButton("展开记录", ButtonKind.Ghost, Glyph.ChevronDown);
            logButton.Click += delegate { ToggleLog(); };
            reportButton = new RoundedButton("报告", ButtonKind.Ghost, Glyph.None);
            reportButton.Click += delegate { OpenReport(engine.LatestReportPath()); };
            tips.SetToolTip(reportButton, "用记事本打开最近一次的操作报告");
            recoveryButton = new RoundedButton("恢复说明", ButtonKind.Ghost, Glyph.None);
            recoveryButton.Click += delegate { OpenRecoveryDoc(); };
            foreach (RoundedButton button in new RoundedButton[] { logButton, reportButton, recoveryButton })
                button.Font = Theme.Caption;

            footer = MakeLine();
            footer.Text = "仅处理已确认的代理、软件窗口与白名单服务临时停启（不改启动类型），不强杀、不碰安全软件。";

            Controls.AddRange(new Control[] {
                header, summary, enableButton, restoreButton, listCard, logCard,
                latest, logButton, reportButton, recoveryButton, footer
            });

            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            int roomY = area.Height - SystemInformation.CaptionHeight - Theme.S(24);
            ClientSize = new Size(Math.Min(Theme.S(680), area.Width - Theme.S(24)), Math.Min(Theme.S(640), roomY));
            Size frame = Size - ClientSize;
            MinimumSize = new Size(Math.Min(Theme.S(600), ClientSize.Width) + frame.Width,
                Math.Min(Theme.S(560), ClientSize.Height) + frame.Height);
            ArrangeUi();
        }

        private static Label MakeLine()
        {
            Label label = new Label();
            label.AutoSize = false;
            label.AutoEllipsis = true;
            label.UseMnemonic = false;
            label.Font = Theme.Caption;
            label.ForeColor = Theme.InkSoft;
            label.TextAlign = ContentAlignment.MiddleLeft;
            return label;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (footer != null && WindowState != FormWindowState.Minimized) ArrangeUi();
        }

        // Fixed bands at the top and bottom. The list takes whatever height is left.
        private void ArrangeUi()
        {
            SuspendLayout();
            int width = Math.Min(ClientSize.Width - Theme.S(20) * 2, Theme.S(880));
            int x = (ClientSize.Width - width) / 2;
            int y = Theme.S(18);

            header.SetBounds(x, y, width, header.FitHeight);
            y = header.Bottom + Theme.S(16);
            summary.SetBounds(x, y, width, summary.FitHeight);
            y = summary.Bottom + Theme.S(12);

            int gap = Theme.S(12);
            int half = (width - gap) / 2;
            int actionHeight = Math.Max(Theme.S(46), Theme.Action.Height + Theme.S(20));
            enableButton.SetBounds(x, y, half, actionHeight);
            restoreButton.SetBounds(x + half + gap, y, width - half - gap, actionHeight);
            y = enableButton.Bottom + Theme.S(16);

            int bottom = ClientSize.Height - Theme.S(12);
            int line = Theme.Caption.Height + Theme.S(4);
            footer.SetBounds(x, bottom - line, width, line);
            bottom -= line + Theme.S(2);

            int strip = Theme.S(30);
            int right = x + width;
            foreach (RoundedButton button in new RoundedButton[] { recoveryButton, reportButton, logButton })
            {
                int buttonWidth = button.FitWidth(0);
                right -= buttonWidth;
                button.SetBounds(right, bottom - strip, buttonWidth, strip);
            }
            latest.SetBounds(x, bottom - strip, Math.Max(0, right - Theme.S(8) - x), strip);
            bottom -= strip + Theme.S(8);

            if (logExpanded)
            {
                int logHeight = Theme.S(112);
                logCard.SetBounds(x, bottom - logHeight, width, logHeight);
                logBox.SetBounds(Theme.S(14), Theme.S(10), width - Theme.S(18), logHeight - Theme.S(20));
                bottom -= logHeight + Theme.S(10);
            }
            logCard.Visible = logExpanded;

            listCard.SetBounds(x, y, width, Math.Max(Theme.S(100), bottom - y));
            ArrangeList();
            ResumeLayout(false);
        }

        private void ArrangeList()
        {
            int head = Theme.S(52);
            int inset = Theme.S(3);
            int height = Theme.S(32);
            int top = (head - height) / 2;
            int first = detectedTab.FitWidth();
            int second = allTab.FitWidth();
            segments.SetBounds(Theme.S(14), top, first + second + inset * 2, height);
            detectedTab.SetBounds(inset, inset, first, height - inset * 2);
            allTab.SetBounds(inset + first, inset, second, height - inset * 2);

            int right = listCard.ClientSize.Width - Theme.S(10);
            foreach (RoundedButton button in new RoundedButton[] { removeButton, addButton })
            {
                int width = button.FitWidth(0);
                right -= width;
                button.SetBounds(right, top, width, height);
                right -= Theme.S(2);
            }
            listCard.HeaderHeight = head;
            list.SetBounds(1, head, listCard.ClientSize.Width - 2, Math.Max(0, listCard.ClientSize.Height - head - Theme.S(6)));
        }

        // Preferences

        private void LoadPreferences()
        {
            try
            {
                config = engine.Config.Load();
                configError = null;
            }
            catch (Exception ex)
            {
                config = new AutoConfig();
                configError = ex.Message;
                AppendLog("偏好设置无法读取，已停用切换：" + ex.Message, Tone.Bad);
            }
        }

        private bool SavePreferences()
        {
            try
            {
                engine.Config.Save(config);
                return true;
            }
            catch (Exception ex)
            {
                // Show what is really on disk, not the edit that failed.
                LoadPreferences();
                AppendLog("偏好设置未保存，已还原为磁盘上的内容：" + ex.Message, Tone.Bad);
                return false;
            }
        }

        private bool CanEdit
        {
            get { return !busy && configError == null && scan != null; }
        }

        private void ToggleRow(AppRow row)
        {
            if (!CanEdit) return;
            bool include = !row.On;
            if (row.IsProxy) config.excludeSystemProxy = !include;
            else if (row.DefaultExcluded) config.SetServiceIncluded(row.Key, include);
            else config.SetExcluded(row.Key, !include);
            if (SavePreferences()) AppendLog((include ? "进入时会处理：" : "已设为保留：") + row.Name, Tone.Neutral);
            RefreshAll(false);
        }

        private void AddApp()
        {
            if (!CanEdit) return;
            List<CandidateApp> candidates;
            try { candidates = ProcessScanner.Candidates(); }
            catch (Exception ex)
            {
                PromptDialog.Notice(this, "无法列出正在运行的程序", ex.Message, Tone.Bad);
                return;
            }
            using (AppPickerDialog dialog = new AppPickerDialog(config, candidates))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Added == null) return;
                if (SavePreferences()) AppendLog("已添加：" + dialog.Added.processName, Tone.Neutral);
            }
            RefreshAll(false);
        }

        private void RemoveSelected()
        {
            AppRow row = list.Selected;
            if (!CanEdit || row == null || row.Entry == null || !row.Entry.isCustom) return;
            config.customApps.Remove(row.Entry);
            config.SetExcluded(row.Entry.key, false);
            if (SavePreferences()) AppendLog("已移除：" + row.Name, Tone.Neutral);
            RefreshAll(false);
        }

        // Snapshots and rendering

        private void Rescan()
        {
            if (busy) return;
            header.ShowStatus("扫描中", Tone.Accent);
            header.Update();
            LoadPreferences();
            RefreshAll(true);
        }

        private void RefreshAll(bool announce)
        {
            if (IsDisposed || busy) return;
            backup = engine.LoadBackup();
            scan = null;
            scanError = null;
            try { scan = engine.Scan(config); }
            catch (Exception ex)
            {
                scanError = ex.Message;
                AppendLog("扫描失败：" + ex.Message, Tone.Bad);
            }
            if (backup.exists && !backup.readable && announce)
                AppendLog("备份无法读取：" + backup.Error, Tone.Bad);
            else if (announce && scan != null && configError == null)
            {
                int count = PlannedCount(scan);
                AppendLog(count == 0 ? "扫描完成，没有需要关闭的项目。" : "扫描完成，识别到 " + count + " 项。", Tone.Neutral);
            }
            ShowState();
            ShowRows();
            UpdateControls();
        }

        // Counts list rows, not processes: one app with three processes is one item.
        private static int PlannedCount(ScanResult plan)
        {
            int count = plan.DisableProxy ? 1 : 0;
            foreach (MatchedAppGroup group in plan.Groups)
                if (!group.Excluded && group.RunningCount > 0) count++;
            count += plan.IncludedServices.Count;
            return count;
        }

        private static bool ProxyReady(ScanResult plan)
        {
            return !plan.ManageProxy || plan.Proxy.readable;
        }

        private static bool HasPlan(ScanResult plan)
        {
            return plan.DisableProxy || plan.Included.Count > 0 || plan.IncludedServices.Count > 0;
        }

        private bool CanEnable
        {
            get
            {
                return !busy && configError == null && backup != null && backup.CanEnable &&
                    scan != null && ProxyReady(scan) && HasPlan(scan);
            }
        }

        private void ShowState()
        {
            string pill = "正常";
            string headline;
            string hint;
            Tone tone = Tone.Good;
            if (backup.exists && !backup.readable)
            {
                pill = "需处理";
                tone = Tone.Bad;
                headline = "备份文件无法读取";
                hint = "切换和恢复已停用。请按“恢复说明”检查 state\\backup-latest.json。";
            }
            else if (backup.CanRestore)
            {
                pill = "待恢复";
                tone = Tone.Warn;
                int stoppedServices = backup.RemainingServices.Count;
                int closedApps = backup.RemainingApps.Count;
                List<string> doneParts = new List<string>();
                if (stoppedServices > 0) doneParts.Add("已停 " + stoppedServices + " 个服务");
                if (closedApps > 0) doneParts.Add("已关 " + closedApps + " 个软件");
                if (backup.RestoreProxy) doneParts.Add("已记录系统代理");
                headline = doneParts.Count > 0 ? (string.Join("、", doneParts.ToArray()) + "，待恢复") : "原状待恢复";

                bool v2StillAlive = false;
                if (scan != null)
                {
                    foreach (MatchedAppGroup group in scan.Groups)
                        if (group.RunningCount > 0 &&
                            (string.Equals(group.Entry.processName, "v2rayN", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(group.Entry.processName, "sing-box", StringComparison.OrdinalIgnoreCase)))
                            v2StillAlive = true;
                }
                hint = "备份保存于 " + SavedAt(backup) + "。" +
                    (v2StillAlive ? "v2rayN / sing-box 仍在运行，系统代理可能被重新开启。" : "恢复后才能再次进入游戏模式。") +
                    (configError == null ? "" : "偏好设置无法读取，列表已停用。");
            }
            else if (configError != null)
            {
                pill = "需处理";
                tone = Tone.Bad;
                headline = "偏好设置无法读取";
                hint = "切换已停用。请检查 auto-config.json，然后重新扫描。";
            }
            else if (scan == null)
            {
                pill = "需处理";
                tone = Tone.Bad;
                headline = "扫描失败";
                hint = "无法读取正在运行的程序，请重新扫描。";
            }
            else if (!ProxyReady(scan))
            {
                pill = "需处理";
                tone = Tone.Bad;
                headline = "系统代理无法读取";
                hint = "关闭列表中的“Windows 系统代理”开关，即可只处理软件。";
            }
            else if (HasPlan(scan))
            {
                int trayOnly = 0;
                foreach (MatchedAppGroup group in scan.Groups)
                    if (!group.Excluded && group.RunningCount > 0 && group.MainWindowCount == 0) trayOnly++;
                headline = "识别到 " + PlannedCount(scan) + " 项";
                hint = trayOnly == 0
                    ? "进入前会列出每一项，由你确认。"
                    : "其中 " + trayOnly + " 项没有主窗口，需要你手动退出。";
            }
            else
            {
                bool kept = scan.Proxy.IsActive();
                foreach (MatchedAppGroup group in scan.Groups) kept |= group.RunningCount > 0;
                headline = "没有需要关闭的项目";
                hint = kept ? "正在运行的项目都已设为保留。" : "打开代理或远程软件后，可以重新扫描。";
            }

            string proxyText = scan == null ? "未知" : scan.Proxy.GetSummaryText();
            Tone proxyTone = scan == null ? Tone.Neutral : !scan.Proxy.readable ? Tone.Bad
                : scan.Proxy.IsActive() ? Tone.Accent : Tone.Neutral;
            header.ShowStatus(pill, tone);
            summary.ShowState(headline, hint, tone, proxyText, proxyTone);
        }

        private static string SavedAt(BackupLoadResult state)
        {
            DateTime saved;
            return DateTime.TryParse(state.savedAt, out saved) ? saved.ToString("yyyy-MM-dd HH:mm") : state.savedAt;
        }

        private void ShowRows()
        {
            List<AppRow> rows = new List<AppRow>();
            if (scan == null)
            {
                if (scanError != null)
                    list.ShowEmpty(Glyph.Alert, Tone.Bad, "扫描失败", "请重新扫描。已有备份仍可恢复。");
                list.SetRows(rows);
                return;
            }
            bool all = allTab.Checked;
            if (all || scan.Proxy.IsActive() || !scan.Proxy.readable) rows.Add(ProxyRow());
            foreach (MatchedService svc in scan.Services)
            {
                if (!svc.Exists) continue;
                if (all || svc.IsRunning || !svc.Readable) rows.Add(ServiceRow(svc));
            }
            // Running apps first, then the user's own entries, then the rest of the catalogue.
            for (int pass = 0; pass < (all ? 3 : 1); pass++)
            {
                foreach (MatchedAppGroup group in scan.Groups)
                {
                    int place = group.RunningCount > 0 ? 0 : group.Entry.isCustom ? 1 : 2;
                    if (place == pass) rows.Add(MakeRow(group));
                }
            }
            list.ShowEmpty(Glyph.Check, Tone.Good, "当前未检测到需关闭的代理或远程软件",
                "可切换“全部支持”，或点击右上角“添加”。");
            list.SetRows(rows);
        }

        private AppRow ProxyRow()
        {
            AppRow row = new AppRow();
            bool active = scan.Proxy.IsActive();
            row.Key = "system:proxy";
            row.IsProxy = true;
            row.Name = "Windows 系统代理";
            row.TypeText = "系统代理";
            row.On = scan.ManageProxy;
            row.Running = active;
            row.Dot = !scan.Proxy.readable ? Tone.Bad : active ? Tone.Good : Tone.Neutral;
            row.Meta = scan.Proxy.GetSummaryText();
            if (!scan.Proxy.readable) row.Meta += row.On ? " · 关闭开关可跳过此项" : " · 不处理";
            else if (active) row.Meta += row.On ? " · 保存后关闭" : " · 保留";
            row.Tip = row.Meta;
            return row;
        }

        private static AppRow ServiceRow(MatchedService svc)
        {
            AppRow row = new AppRow();
            row.Key = svc.Entry.key;
            row.Name = svc.Entry.displayName;
            row.TypeText = svc.Entry.type == "network" ? "组网服务" : "远程服务";
            row.DefaultExcluded = svc.Entry.defaultExcluded;
            row.On = !svc.Excluded;
            row.Running = svc.IsRunning;
            if (!svc.Readable)
            {
                row.Dot = Tone.Bad;
                row.Meta = "服务状态无法读取";
            }
            else if (svc.IsRunning)
            {
                bool isTailscale = string.Equals(svc.Entry.serviceName, "Tailscale", StringComparison.OrdinalIgnoreCase);
                row.Dot = row.On ? (isTailscale ? Tone.Warn : Tone.Accent) : Tone.Good;
                if (isTailscale)
                    row.Meta = row.On
                        ? "运行中 · 临时停止（会断开 Tailscale 组网，需 UAC）"
                        : "运行中 · 保留运行";
                else
                    row.Meta = row.On ? "运行中 · 临时停止（需 UAC，不改启动类型）" : "运行中 · 保留运行";
            }
            else
            {
                row.Dot = Tone.Neutral;
                row.Meta = "未运行";
            }
            row.Tip = "Windows 服务：" + svc.Entry.serviceName + "（仅临时 Stop/Start，绝不修改启动类型）";
            return row;
        }

        private static AppRow MakeRow(MatchedAppGroup group)
        {
            AppRow row = new AppRow();
            AppEntry entry = group.Entry;
            row.Key = entry.key;
            row.Entry = entry;
            row.Name = entry.name;
            row.TypeText = entry.isCustom ? "自定义" : entry.type == "remote" ? "远程" : "代理";
            row.On = !group.Excluded;
            row.Running = group.RunningCount > 0;
            if (!row.Running)
            {
                row.Dot = Tone.Neutral;
                row.Meta = "未运行";
            }
            else if (group.MainWindowCount == 0)
            {
                bool isV2RayN = string.Equals(entry.processName, "v2rayN", StringComparison.OrdinalIgnoreCase);
                bool isSunshineGui = string.Equals(entry.processName, "sunshine", StringComparison.OrdinalIgnoreCase) &&
                    group.ExecutablePath.EndsWith("sunshine-gui.exe", StringComparison.OrdinalIgnoreCase);
                row.Dot = (row.On && !isV2RayN && !isSunshineGui) ? Tone.Warn : Tone.Good;
                if (isV2RayN)
                    row.Meta = row.On ? "仅托盘 · 将发官方退出通知（需 UAC，不强杀）" : "仅托盘 · 保留运行";
                else if (isSunshineGui)
                    row.Meta = row.On ? "仅托盘 · 将发退出通知（不强杀）" : "仅托盘 · 保留运行";
                else
                    row.Meta = "仅托盘/无主窗口 · " + (row.On ? "需手动退出" : "保留运行");
            }
            else
            {
                row.Dot = Tone.Good;
                row.Meta = "运行中 · " + group.RunningCount + " 个进程 · " + (row.On ? "可关闭" : "保留运行");
            }
            row.Tip = group.ExecutablePath.Length > 0 ? group.ExecutablePath : entry.isCustom ? entry.exePathContains : "";
            return row;
        }

        private void UpdateControls()
        {
            bool restorable = !busy && backup != null && backup.CanRestore;
            enableButton.Enabled = CanEnable;
            enableButton.Text = CanEnable ? EnableText + " (" + PlannedCount(scan) + ")" : EnableText;
            restoreButton.Enabled = restorable;
            restoreButton.Kind = restorable ? ButtonKind.Restore : ButtonKind.Outline;
            rescanButton.Enabled = !busy;
            detectedTab.Enabled = allTab.Enabled = !busy;
            list.Locked = !CanEdit;
            addButton.Enabled = CanEdit;
            AppRow row = list.Selected;
            removeButton.Enabled = CanEdit && row != null && row.Entry != null && row.Entry.isCustom;
            reportButton.Enabled = !busy && engine.LatestReportPath() != null;
        }

        // Operations

        private void StartEnable()
        {
            if (busy) return;
            // The scan shown in the dialog is the one that runs.
            RefreshAll(false);
            ScanResult confirmed = scan;
            if (!CanEnable)
            {
                if (confirmed != null && backup.CanEnable && configError == null && !HasPlan(confirmed))
                    PromptDialog.Notice(this, "没有需要关闭的项目",
                        "刚才的项目已经退出或被设为保留。列表外的软件可以用“添加”加入。", Tone.Accent);
                return;
            }

            List<PlanItem> items = new List<PlanItem>();
            if (confirmed.DisableProxy)
                items.Add(new PlanItem("关闭 Windows 系统代理",
                    "当前：" + confirmed.Proxy.GetSummaryText() + "。原设置会先保存。", "", Tone.Accent));
            int left = 0;
            bool hasV2RayN = false;
            foreach (MatchedProcess match in confirmed.Included)
            {
                if (string.Equals(match.processName, "v2rayN", StringComparison.OrdinalIgnoreCase))
                {
                    hasV2RayN = true;
                    items.Add(new PlanItem("退出 " + match.name,
                        "向 v2rayN 主窗口发送官方会话退出通知以清理代理/TUN（需 UAC，不强杀）。" + Environment.NewLine +
                        match.executablePath, "PID " + match.pid, Tone.Accent));
                    continue;
                }
                if (string.Equals(match.processName, "sunshine-gui", StringComparison.OrdinalIgnoreCase))
                {
                    items.Add(new PlanItem("退出 " + match.name,
                        "向 Sunshine 托盘壳发送退出通知（WM_CLOSE / WM_QUIT，不强杀）。" + Environment.NewLine +
                        match.executablePath, "PID " + match.pid, Tone.Accent));
                    continue;
                }
                if (!match.hasMainWindow) left++;
                items.Add(match.hasMainWindow
                    ? new PlanItem("关闭 " + match.name, match.executablePath, "PID " + match.pid, Tone.Accent)
                    : new PlanItem("保留 " + match.name, "没有主窗口，不会自动退出，需手动检查。" + Environment.NewLine +
                        match.executablePath, "PID " + match.pid, Tone.Warn));
            }
            bool stoppingTailscale = false;
            foreach (MatchedService svc in confirmed.IncludedServices)
            {
                if (string.Equals(svc.Entry.serviceName, "Tailscale", StringComparison.OrdinalIgnoreCase))
                    stoppingTailscale = true;
                items.Add(new PlanItem("临时停止 " + svc.Entry.displayName,
                    "服务名：" + svc.Entry.serviceName + "。仅临时停止，不会修改启动类型，恢复时自动重新启动。", "需 UAC",
                    string.Equals(svc.Entry.serviceName, "Tailscale", StringComparison.OrdinalIgnoreCase) ? Tone.Warn : Tone.Accent));
            }

            List<Callout> notes = new List<Callout>();
            notes.Add(new Callout("远程桌面、代理、键鼠共享和 SSH 连接可能立即中断。如果你正在远程操作这台电脑，确认后可能失去连接。", Tone.Warn));
            if (stoppingTailscale)
                notes.Add(new Callout("已开启停止 Tailscale 组网服务：所有 Tailscale 内网设备、SSH 与配对连接会立即断开，恢复后再重新连接。", Tone.Warn));
            if (confirmed.IncludedServices.Count > 0 || hasV2RayN)
                notes.Add(new Callout("退出 v2rayN 与临时停止后台服务会合并弹出一次 Windows UAC 管理员确认框。如果不授权，这些项会保持运行。", Tone.Accent));
            if (left > 0)
                notes.Add(new Callout(items.Count == left
                    ? "以上进程都没有主窗口，本次不会关闭任何软件。请从托盘手动退出。"
                    : "有 " + left + " 个进程没有主窗口，会继续运行。如需退出，请从托盘手动操作。", Tone.Accent));

            if (!PromptDialog.Confirm(this, "确认进入游戏模式？",
                "先保存当前状态，再逐项处理。每个进程最多等待 " + confirmed.TimeoutSeconds + " 秒，不会强制结束。",
                Tone.Warn, items, notes, EnableText, ButtonKind.Primary)) return;
            RunOperation(false, delegate(Action<string> progress) { return engine.Enable(confirmed, progress); });
        }

        private void StartRestore()
        {
            if (busy) return;
            RefreshAll(false);
            BackupLoadResult confirmed = backup;
            if (!confirmed.CanRestore) return;

            List<PlanItem> items = new List<PlanItem>();
            if (confirmed.RestoreProxy)
                items.Add(new PlanItem("恢复 Windows 系统代理", "写回备份中保存的原设置。", "", Tone.Good));
            foreach (RestoreServiceItem svc in confirmed.RemainingServices)
            {
                string failure = string.IsNullOrEmpty(svc.LastError) ? "" : Environment.NewLine + "上次错误：" + svc.LastError;
                items.Add(new PlanItem("重新启动 " + svc.DisplayName,
                    "服务名：" + svc.ServiceName + failure, "如需 UAC", failure.Length == 0 ? Tone.Good : Tone.Warn));
            }
            foreach (RestoreItem app in confirmed.RemainingApps)
            {
                string failure = string.IsNullOrEmpty(app.LastError) ? "" : Environment.NewLine + "上次错误：" + app.LastError;
                items.Add(new PlanItem("重新打开 " + app.Name, app.ExecutablePath + failure, "",
                    failure.Length == 0 ? Tone.Good : Tone.Warn));
            }
            if (items.Count == 0)
                items.Add(new PlanItem("没有需要写回或打开的项目", "确认后会检查这份备份，并将它标记为已恢复。", "", Tone.Neutral));

            List<string> unconfirmed = UnconfirmedCloses(confirmed);
            foreach (string name in unconfirmed)
                items.Add(new PlanItem(name, "当时未确认退出，不会自动打开，需手动检查。", "", Tone.Warn));

            List<Callout> notes = new List<Callout>();
            if (confirmed.RestoreProxy || confirmed.RemainingApps.Count > 0 || confirmed.RemainingServices.Count > 0)
                notes.Add(new Callout("恢复系统代理、后台服务或打开这些软件，可能改变网络路由，并中断现有的远程、代理或 SSH 连接。", Tone.Warn));

            if (!PromptDialog.Confirm(this, "确认恢复原状？",
                "使用 " + SavedAt(confirmed) + " 保存的备份。已在运行的软件不会重复打开。",
                Tone.Accent, items, notes, "恢复原状", ButtonKind.Restore)) return;
            RunOperation(true, delegate(Action<string> progress) { return engine.Restore(confirmed, progress); });
        }

        // Reads the saved close results for display only. The plan itself lists just what will run.
        private static List<string> UnconfirmedCloses(BackupLoadResult state)
        {
            List<string> names = new List<string>();
            try
            {
                foreach (JsonObject app in JsonHelper.Objects(state.Data, "apps"))
                {
                    string close = JsonHelper.Optional<string>(app, "closeResult", "");
                    string name = JsonHelper.Optional<string>(app, "name", "");
                    if (close != "ClosedGracefully" && close != "AlreadyExited" && !names.Contains(name)) names.Add(name);
                }
            }
            catch (Exception) { }
            return names;
        }

        private void RunOperation(bool restoring, Func<Action<string>, OperationResult> work)
        {
            busy = true;
            UseWaitCursor = true;
            header.ShowStatus("处理中", Tone.Accent);
            summary.ShowState(restoring ? "正在恢复原状" : "正在进入游戏模式", "完成前不能关闭窗口。",
                Tone.Accent, "处理中", Tone.Neutral);
            UpdateControls();

            List<string> issues = new List<string>();
            WaitCallback job = delegate
            {
                OperationResult result = null;
                string failure = null;
                try
                {
                    result = work(delegate(string message)
                    {
                        string line = Describe(message);
                        bool issue = line.StartsWith(IssueMark, StringComparison.Ordinal);
                        if (issue) issues.Add(line.Substring(IssueMark.Length));
                        Post(delegate { AppendLog(line, issue ? Tone.Warn : Tone.Neutral); });
                    });
                }
                catch (Exception ex) { failure = ex.Message; }
                Post(delegate { FinishOperation(restoring, result, failure, issues); });
            };

            bool queued = false;
            string reason = "";
            try { queued = ThreadPool.QueueUserWorkItem(job); }
            catch (Exception ex) { reason = ex.Message; }
            if (!queued) FinishOperation(restoring, null, "无法启动操作。" + reason, issues);
        }

        // Runs on the UI thread, or not at all once the window is gone.
        private void Post(MethodInvoker action)
        {
            if (!IsHandleCreated || IsDisposed) return;
            try { BeginInvoke(action); }
            catch (InvalidOperationException) { }
        }

        private void FinishOperation(bool restoring, OperationResult result, string failure, List<string> issues)
        {
            busy = false;
            UseWaitCursor = false;
            RefreshAll(false);
            if (result == null)
            {
                AppendLog("操作中断：" + failure, Tone.Bad);
                PromptDialog.Notice(this, "操作中断", failure + " 请检查备份状态，再决定是否重试。", Tone.Bad);
                return;
            }
            if (result.Completed && !result.HasIssues) return;

            string heading = restoring
                ? (result.Completed ? "已恢复，部分项目需要检查" : "尚未全部恢复")
                : (result.Completed ? "切换已结束，部分项目需要检查" : "进入游戏模式未完成");
            List<PlanItem> items = new List<PlanItem>();
            foreach (string issue in issues) items.Add(new PlanItem(issue, "", "", Tone.Warn));
            bool open = PromptDialog.Report(this, heading, result.Message, result.Completed ? Tone.Warn : Tone.Bad,
                items, result.ReportPath.Length == 0 ? null : "查看报告");
            if (open) OpenReport(result.ReportPath);
        }

        // The engine reports result codes. The text report keeps them unchanged.
        private static readonly string[] ResultWords = {
            "NoMainWindow", "没有主窗口，仍在运行，需手动检查",
            "PidReusedSkipped", "进程已变化，已跳过，需手动检查",
            "CloseUnconfirmed", "退出结果未确认，需手动检查",
            "TimeoutStillRunning", "等待超时，仍在运行",
            "CloseRejected", "没有接受关闭请求，仍在运行",
            "ClosedGracefully", "已正常退出",
            "AlreadyExited", "之前已退出",
            "SkippedAlreadyRunning", "已在运行，无需打开",
            "ServiceAlreadyRunning", "服务已在运行，无需启动",
            "UserCancelledUac", "已取消管理员授权，相关项保持运行",
            "V2RayNWindowNotFound", "未找到 v2rayN 主窗口，请从托盘右键退出",
            "V2RayNExitMenuNotFound", "未找到 v2rayN 退出菜单，请从托盘右键退出",
            "ServiceNotFound", "未找到该服务，需手动检查",
            "StopTimeout", "等待服务停止超时，需手动检查",
            "StartTimeout", "等待服务启动超时，需手动检查",
            "Stopped", "已临时停止",
            "ManualMissingPath", "找不到程序，需手动打开",
            "Started", "已重新打开",
            "Error", "出错："
        };

        private static string Describe(string message)
        {
            string padded = message + " ";
            for (int i = 0; i < ResultWords.Length; i += 2)
            {
                int at = padded.IndexOf(" " + ResultWords[i] + " ", StringComparison.Ordinal);
                if (at < 0) continue;
                string rest = padded.Substring(at + ResultWords[i].Length + 2).Trim();
                string joint = rest.Length == 0 || ResultWords[i] == "Error" ? "" : "。";
                return padded.Substring(0, at) + " " + ResultWords[i + 1] + joint + rest;
            }
            return message;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (busy && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                AppendLog("操作进行中，完成后才能关闭窗口。", Tone.Warn);
            }
            base.OnFormClosing(e);
        }

        // Activity and documents

        private void AppendLog(string message, Tone tone)
        {
            string line = DateTime.Now.ToString("HH:mm:ss") + "  " + message;
            if (logBox.TextLength == 0) logBox.Text = line;
            else logBox.AppendText(Environment.NewLine + line);
            latest.Text = line.Replace("\r", " ").Replace("\n", " ");
            latest.ForeColor = Theme.ToneText(tone);
        }

        private void ToggleLog()
        {
            logExpanded = !logExpanded;
            logButton.Text = logExpanded ? "收起记录" : "展开记录";
            logButton.Glyph = logExpanded ? Glyph.ChevronUp : Glyph.ChevronDown;
            ArrangeUi();
            if (!logExpanded) return;
            logBox.SelectionStart = logBox.TextLength;
            logBox.ScrollToCaret();
        }

        private void OpenReport(string path)
        {
            if (path == null || !File.Exists(path))
                PromptDialog.Notice(this, "还没有报告", "进入或恢复一次后，这里会打开最近的报告。", Tone.Accent);
            else OpenInNotepad(path);
        }

        private void OpenRecoveryDoc()
        {
            if (!File.Exists(recoveryDocPath))
                PromptDialog.Notice(this, "找不到恢复说明", "请确认 RECOVERY.zh-CN.md 与程序在同一文件夹。", Tone.Warn);
            else OpenInNotepad(recoveryDocPath);
        }

        private void OpenInNotepad(string path)
        {
            try
            {
                using (Process.Start(Path.Combine(Environment.SystemDirectory, "notepad.exe"), "\"" + path + "\"")) { }
            }
            catch (Exception ex)
            {
                PromptDialog.Notice(this, "无法打开文件", path + Environment.NewLine + ex.Message, Tone.Bad);
            }
        }

        private static Icon CreateAppIcon()
        {
            try
            {
                Icon associated = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (associated != null) return associated;
            }
            catch (Exception) { }
            using (Bitmap bitmap = new Bitmap(32, 32))
            {
                using (Graphics g = Graphics.FromImage(bitmap))
                {
                    Draw.Prepare(g);
                    g.Clear(Color.Transparent);
                    Draw.Emblem(g, new RectangleF(1, 1, 30, 30));
                }
                IntPtr handle = bitmap.GetHicon();
                try
                {
                    using (Icon shared = System.Drawing.Icon.FromHandle(handle)) return (Icon)shared.Clone();
                }
                finally { NativeMethods.DestroyIcon(handle); }
            }
        }
    }
}
