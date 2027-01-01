using System;
using System.Collections.Generic;
using System.IO;
using JsonObject = System.Collections.Generic.Dictionary<string, object>;

namespace GameModeSwitchApp
{
    internal sealed class SwitchEngine
    {
        private readonly string directory;
        private readonly BackupStore backups;
        public readonly ConfigStore Config;

        public SwitchEngine(string appDirectory)
        {
            directory = Path.Combine(appDirectory, "state");
            backups = new BackupStore(directory);
            Config = new ConfigStore(appDirectory);
        }

        public ScanResult Scan(AutoConfig config)
        {
            ScanResult scan = new ScanResult();
            scan.Proxy = ProxyController.Scan();
            scan.ManageProxy = !config.excludeSystemProxy;
            scan.TimeoutSeconds = config.closeTimeoutSeconds;
            ProcessScanner.Populate(scan, config);
            SafeServiceController.Populate(scan, config);
            return scan;
        }

        public BackupLoadResult LoadBackup()
        {
            return backups.Load();
        }

        public string LatestReportPath()
        {
            string enable = Path.Combine(directory, "last-report.txt");
            string restore = Path.Combine(directory, "last-restore-report.txt");
            if (!File.Exists(restore)) return File.Exists(enable) ? enable : null;
            return !File.Exists(enable) || File.GetLastWriteTimeUtc(restore) >= File.GetLastWriteTimeUtc(enable)
                ? restore : enable;
        }

        public OperationResult Enable(ScanResult confirmed, Action<string> progress)
        {
            return Run(false, progress, delegate(Operation operation) { EnableCore(confirmed, operation); });
        }

        public OperationResult Restore(BackupLoadResult confirmed, Action<string> progress)
        {
            return Run(true, progress, delegate(Operation operation) { RestoreCore(confirmed, operation); });
        }

        private OperationResult Run(bool restore, Action<string> progress, Action<Operation> work)
        {
            Operation operation = new Operation(progress);
            try
            {
                using (backups.Acquire())
                {
                    work(operation);
                    try
                    {
                        operation.SaveReports(directory, backups.LatestPath, restore);
                    }
                    catch (Exception ex) { operation.Warn("报告写入失败：" + ex.Message); }
                }
                operation.Result.Message = restore
                    ? (operation.Result.Completed ? "恢复完成。" : "仍有项目未恢复，已保留备份，可重试。")
                    : "切换操作已结束。";
                if (operation.Result.HasIssues) operation.Result.Message += "请查看操作详情。";
            }
            catch (Exception ex)
            {
                operation.Result.HasIssues = true;
                operation.Result.Message = "操作已停止，请检查备份状态：" + ex.Message;
            }
            operation.Report(operation.Result.Message);
            return operation.Result;
        }

        private static JsonObject CreateBackup(ScanResult scan)
        {
            List<JsonObject> apps = new List<JsonObject>();
            foreach (MatchedProcess match in scan.Included)
            {
                apps.Add(new JsonObject {
                    { "name", match.name }, { "type", match.type }, { "processName", match.processName },
                    { "pid", match.pid }, { "startTimeUtcTicks", match.startTimeUtcTicks },
                    { "executablePath", match.executablePath }, { "closeResult", "Pending" },
                    { "error", "" }, { "restoreResult", "Pending" }
                });
            }
            List<JsonObject> services = new List<JsonObject>();
            foreach (MatchedService svc in scan.IncludedServices)
            {
                services.Add(new JsonObject {
                    { "key", svc.Entry.key }, { "serviceName", svc.Entry.serviceName },
                    { "displayName", svc.Entry.displayName }, { "statusBefore", svc.Status },
                    { "restorePending", true }, { "stoppedByTool", false }, { "serviceRestored", false },
                    { "stopResult", "Pending" }, { "stopError", "" }, { "restoreResult", "Pending" }
                });
            }
            JsonObject proxy = new JsonObject {
                { "managed", scan.ManageProxy }, { "clearAutoConfigUrl", scan.ManageProxy },
                { "restorePending", scan.DisableProxy }, { "modified", false },
                { "proxyRestored", false }, { "before", scan.Proxy }
            };
            return new JsonObject {
                { "version", 1 }, { "savedAt", DateTime.Now.ToString("o") },
                { "host", Environment.MachineName }, { "user", Environment.UserName },
                { "restored", false }, { "restoredAt", "" }, { "systemProxy", proxy },
                { "apps", apps }, { "services", services }
            };
        }

        private void EnableCore(ScanResult scan, Operation operation)
        {
            if (scan == null || (!scan.DisableProxy && scan.Included.Count == 0 && scan.IncludedServices.Count == 0))
                throw new InvalidOperationException("没有待处理项。");
            if (scan.TimeoutSeconds < 1 || scan.TimeoutSeconds > int.MaxValue / 1000)
                throw new InvalidOperationException("退出超时设置无效。");
            if (scan.ManageProxy && !scan.Proxy.SameAs(ProxyController.Scan()))
                throw new InvalidOperationException("代理设置不可读或已变化，请重新扫描并确认。");

            // Begin validates the serialized snapshot, checks the old revision and flushes the
            // recovery marker before a writable registry key, close request, or service stop is allowed.
            BackupLoadResult state = backups.Begin(CreateBackup(scan));
            operation.Report("已保存原始状态与待恢复标记。");
            operation.Apps = JsonHelper.Objects(state.Data, "apps");
            operation.Services = state.Data.ContainsKey("services")
                ? JsonHelper.Objects(state.Data, "services") : new List<JsonObject>();
            JsonObject proxy = (JsonObject)state.Data["systemProxy"];
            if (state.RestoreProxy)
            {
                ProxySnapshot before = ProxySnapshot.Parse((JsonObject)proxy["before"]);
                bool attempted = false;
                try
                {
                    ProxyController.Disable(before, out attempted);
                    proxy["modified"] = true;
                    operation.Proxy["action"] = "Disabled";
                }
                catch (Exception ex)
                {
                    // Any failure after the first write attempt must retain restorePending.
                    if (!attempted) proxy["restorePending"] = false;
                    proxy["disableError"] = ex.Message;
                    operation.ProxyError("关闭系统代理失败：", ex);
                }
                backups.Checkpoint(state);
                if (attempted) operation.Notify();
                if (!(bool)proxy["modified"]) return;
                operation.Report("已关闭 Windows 系统代理。");
            }
            else if (scan.ManageProxy) operation.Proxy["action"] = "AlreadyOff";

            // Run elevated batch FIRST (official v2rayN menu exit + allowlisted services) in one UAC prompt.
            int v2Index = -1;
            MatchedProcess v2Target = null;
            for (int i = 0; i < operation.Apps.Count; i++)
            {
                if (string.Equals(scan.Included[i].processName, "v2rayN", StringComparison.OrdinalIgnoreCase))
                {
                    v2Index = i;
                    v2Target = scan.Included[i];
                    break;
                }
            }

            if (v2Target != null || operation.Services.Count > 0)
            {
                List<string> svcNames = new List<string>();
                for (int i = 0; i < operation.Services.Count; i++)
                    svcNames.Add((string)operation.Services[i]["serviceName"]);

                if (v2Target != null)
                {
                    JsonObject v2App = operation.Apps[v2Index];
                    v2App["closeResult"] = "CloseRequested";
                    backups.Checkpoint(state);
                    operation.Report("正在通过 v2rayN 官方退出菜单关闭并临时停止后台服务（仅需一次 Windows UAC 确认）...");
                }
                else
                {
                    operation.Report("正在请求临时停止后台服务（如需授权，请确认 Windows UAC 提示）...");
                }

                ElevatedBatchResult batch = SafeServiceController.ExecuteEnableBatch(svcNames, v2Target, directory);

                if (v2Target != null)
                {
                    JsonObject v2App = operation.Apps[v2Index];
                    V2RayNExitResult v2Res = batch.V2RayN;
                    string act = v2Res != null ? v2Res.Action : "Error";
                    string err = v2Res != null ? v2Res.Error : "未收到 v2rayN 退出结果。";
                    v2App["closeResult"] = act;
                    v2App["error"] = err;
                    if (v2Res != null && v2Res.WasElevated)
                        v2App["relaunchElevated"] = true;
                    backups.Checkpoint(state);
                    string v2Line = v2Target.name + " (PID=" + v2Target.pid + ") " + act + " " + err;
                    if (act == "ClosedGracefully" || act == "AlreadyExited") operation.Report(v2Line);
                    else operation.Warn(v2Line);
                }

                for (int i = 0; i < operation.Services.Count; i++)
                {
                    JsonObject svc = operation.Services[i];
                    string svcName = (string)svc["serviceName"];
                    string display = (string)svc["displayName"];
                    ServiceOpItemResult r;
                    batch.Services.TryGetValue(svcName, out r);
                    ServiceEntry entry = SafeServiceController.FindByName(svcName);
                    MatchedService live = entry == null ? null : SafeServiceController.Probe(entry, false);
                    if (live != null && live.Exists && live.Readable && !live.IsRunning)
                    {
                        svc["stopResult"] = "Stopped";
                        svc["stoppedByTool"] = true;
                        svc["stopError"] = "";
                        operation.Report(display + " Stopped");
                    }
                    else if (r != null && r.Action == "UserCancelledUac" && live != null && live.Exists && live.Readable && live.IsRunning)
                    {
                        svc["stopResult"] = "UserCancelledUac";
                        svc["stopError"] = r.Error;
                        svc["restorePending"] = false;
                        operation.Warn(display + " UserCancelledUac " + r.Error);
                    }
                    else
                    {
                        string act = r != null ? r.Action : "Error";
                        string err = r != null ? r.Error : "服务状态未确认。";
                        svc["stopResult"] = act;
                        svc["stopError"] = err;
                        if (live != null && live.Exists && live.Readable && live.IsRunning)
                            svc["restorePending"] = false;
                        operation.Warn(display + " " + act + " " + err);
                    }
                    backups.Checkpoint(state);
                }
            }

            // Re-ensure system proxy stays disabled if v2rayN rewrote it while shutting down.
            if (proxy["modified"] is bool && (bool)proxy["modified"])
            {
                try
                {
                    ProxySnapshot liveProxy = ProxyController.Scan();
                    if (liveProxy.IsActive())
                    {
                        bool reAttempted;
                        ProxyController.Disable(liveProxy, out reAttempted);
                        if (reAttempted) operation.Notify();
                        operation.Report("已再次关闭退出期间写回的 Windows 系统代理。");
                    }
                }
                catch (Exception ex)
                {
                    operation.Warn("退出后复查系统代理失败：" + ex.Message);
                }
            }

            for (int i = 0; i < operation.Apps.Count; i++)
            {
                if (i == v2Index) continue;
                JsonObject app = operation.Apps[i];
                MatchedProcess match = scan.Included[i];
                bool alreadyGone = false;
                try
                {
                    using (System.Diagnostics.Process check = System.Diagnostics.Process.GetProcessById(match.pid))
                    {
                        if (check.HasExited) alreadyGone = true;
                    }
                }
                catch (ArgumentException) { alreadyGone = true; }
                catch (Exception) { }

                if (alreadyGone)
                {
                    app["closeResult"] = "AlreadyExited";
                    app["error"] = "";
                    backups.Checkpoint(state);
                    operation.Report(match.name + " (PID=" + match.pid + ") AlreadyExited ");
                    continue;
                }

                if (match.hasMainWindow || string.Equals(match.processName, "sunshine-gui", StringComparison.OrdinalIgnoreCase))
                {
                    // A crash between the request and confirmation leaves a visible, uncertain
                    // item. Never infer a successful close from PID disappearance alone.
                    app["closeResult"] = "CloseRequested";
                    backups.Checkpoint(state);
                }
                string error;
                string result = ProcessScanner.Close(match, scan.TimeoutSeconds, out error);
                app["closeResult"] = result;
                app["error"] = error;
                backups.Checkpoint(state);
                string line = match.name + " (PID=" + match.pid + ") " + result + " " + error;
                if (result == "ClosedGracefully" || result == "AlreadyExited") operation.Report(line);
                else operation.Warn(line);
            }
            operation.Result.Completed = true;
        }

        private static void RecordFailure(JsonObject item, string error)
        {
            string previous = JsonHelper.Optional<string>(item, "restoreError", "");
            if (previous != error && !previous.EndsWith("\n" + error, StringComparison.Ordinal))
                item["restoreError"] = previous.Length == 0 ? error : previous + "\n" + error;
        }

        private void RestoreCore(BackupLoadResult confirmed, Operation operation)
        {
            BackupLoadResult state = backups.Load();
            if (confirmed == null || !confirmed.CanRestore || !state.CanRestore || confirmed.Source != state.Source)
                throw new InvalidOperationException("备份已更改或不可恢复，请重新确认。");
            if (!string.Equals((string)state.Data["host"], Environment.MachineName, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals((string)state.Data["user"], Environment.UserName, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("备份来自其他电脑或用户。");

            operation.Apps = JsonHelper.Objects(state.Data, "apps");
            operation.Services = state.Data.ContainsKey("services")
                ? JsonHelper.Objects(state.Data, "services") : new List<JsonObject>();
            JsonObject proxy = (JsonObject)state.Data["systemProxy"];
            bool pending = false;
            if (state.RestoreProxy)
            {
                try
                {
                    ProxyController.Restore(ProxySnapshot.Parse((JsonObject)proxy["before"]));
                    proxy["proxyRestored"] = true;
                    proxy["restorePending"] = false;
                    operation.Proxy["action"] = "Restored";
                }
                catch (Exception ex)
                {
                    pending = true;
                    RecordFailure(proxy, ex.Message);
                    operation.ProxyError("恢复系统代理失败：", ex);
                }
                backups.Checkpoint(state);
                operation.Notify();
                if (!pending) operation.Report("已恢复 Windows 系统代理。");
            }

            // Start stopped services BEFORE relaunching GUI clients such as sunshine-gui.exe.
            List<JsonObject> servicesToStart = new List<JsonObject>();
            List<string> serviceNamesToStart = new List<string>();
            for (int i = 0; i < operation.Services.Count; i++)
            {
                JsonObject svc = operation.Services[i];
                bool svcDone = JsonHelper.Optional<bool>(svc, "serviceRestored", false);
                bool svcPending = JsonHelper.Optional<bool>(svc, "restorePending", false);
                bool stoppedByTool = JsonHelper.Optional<bool>(svc, "stoppedByTool", false);
                if (svcDone || (!svcPending && !stoppedByTool)) continue;

                string svcName = (string)svc["serviceName"];
                string display = (string)svc["displayName"];
                ServiceEntry entry = SafeServiceController.FindByName(svcName);
                MatchedService live = entry == null ? null : SafeServiceController.Probe(entry, false);
                if (live != null && live.Exists && live.Readable && live.IsRunning)
                {
                    svc["serviceRestored"] = true;
                    svc["restorePending"] = false;
                    svc["restoreResult"] = "ServiceAlreadyRunning";
                    backups.Checkpoint(state);
                    operation.Report(display + " ServiceAlreadyRunning");
                    continue;
                }
                if (live != null && !live.Exists)
                {
                    pending = true;
                    svc["restoreResult"] = "ServiceNotFound";
                    RecordFailure(svc, "未找到该服务，请手动检查。");
                    backups.Checkpoint(state);
                    operation.Warn(display + " ServiceNotFound");
                    continue;
                }
                servicesToStart.Add(svc);
                serviceNamesToStart.Add(svcName);
            }

            if (serviceNamesToStart.Count > 0)
            {
                operation.Report("正在恢复已停止的后台服务（如需授权，请确认 Windows UAC 提示）...");
                Dictionary<string, ServiceOpItemResult> startResults = SafeServiceController.ExecuteBatch("start", serviceNamesToStart, directory);
                for (int i = 0; i < servicesToStart.Count; i++)
                {
                    JsonObject svc = servicesToStart[i];
                    string svcName = (string)svc["serviceName"];
                    string display = (string)svc["displayName"];
                    ServiceOpItemResult r;
                    startResults.TryGetValue(svcName, out r);
                    ServiceEntry entry = SafeServiceController.FindByName(svcName);
                    MatchedService live = entry == null ? null : SafeServiceController.Probe(entry, false);
                    if (live != null && live.Exists && live.Readable && live.IsRunning)
                    {
                        svc["serviceRestored"] = true;
                        svc["restorePending"] = false;
                        svc["restoreResult"] = "Started";
                        operation.Report(display + " Started");
                    }
                    else
                    {
                        pending = true;
                        string act = r != null ? r.Action : "Error";
                        string err = r != null ? r.Error : "未能确认服务已启动。";
                        svc["restoreResult"] = act;
                        RecordFailure(svc, err);
                        operation.Warn(display + " " + act + " " + err);
                    }
                    backups.Checkpoint(state);
                }
            }

            // Multiple windows of the same executable need only one launch, even on retries.
            AutoConfig config = null;
            try { config = Config.ReadForRestore(); }
            catch (Exception ex) { operation.Warn("无法确认自定义软件名单：" + ex.Message); }
            Dictionary<string, bool> running = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (JsonObject app in operation.Apps)
                if (BackupStore.AppDone(app)) running[(string)app["executablePath"]] = true;

            foreach (JsonObject app in operation.Apps)
            {
                string name = (string)app["name"];
                string close = (string)app["closeResult"];
                if (close != "ClosedGracefully")
                {
                    app["restoreResult"] = "SkippedNotClosed";
                    if (close == "CloseRequested" || close == "CloseUnconfirmed")
                        operation.Warn("退出结果未确认，请手动检查：" + name);
                    continue;
                }
                if (BackupStore.AppDone(app)) continue;
                string path = (string)app["executablePath"];
                bool relaunchElevated = JsonHelper.Optional<bool>(app, "relaunchElevated", false);
                string result;
                try
                {
                    result = running.ContainsKey(path) ? "SkippedAlreadyRunning"
                        : ProcessScanner.Restart((string)app["processName"], path, config, relaunchElevated);
                    if (result == "ManualMissingPath") RecordFailure(app, "无法验证程序路径，请手动检查。");
                }
                catch (Exception ex)
                {
                    result = "Error";
                    RecordFailure(app, ex.Message);
                }
                app["restoreResult"] = result;
                backups.Checkpoint(state);
                if (BackupStore.AppDone(app))
                {
                    running[path] = true;
                    operation.Report(name + " " + result);
                }
                else
                {
                    pending = true;
                    operation.Warn(name + " " + result + " " + app["restoreError"]);
                }
            }

            if (!pending)
            {
                state.Data["restored"] = true;
                state.Data["restoredAt"] = DateTime.Now.ToString("o");
            }
            backups.Checkpoint(state);
            operation.Result.Completed = !pending;
        }

        private sealed class Operation
        {
            private readonly Action<string> progress;
            private readonly List<string> lines = new List<string>();
            public readonly OperationResult Result = new OperationResult();
            public readonly JsonObject Proxy = new JsonObject {
                { "action", "Skipped" }, { "error", "" }, { "wininetNotified", false }, { "wininetError", "" }
            };
            public List<JsonObject> Apps;
            public List<JsonObject> Services = new List<JsonObject>();

            public Operation(Action<string> progress)
            {
                this.progress = progress;
            }

            public void Report(string message)
            {
                lines.Add(message);
                if (progress == null) return;
                try { progress(message); }
                catch (Exception) { /* A closed UI must not interrupt recovery. */ }
            }

            public void Warn(string message)
            {
                Result.HasIssues = true;
                Report("[注意] " + message);
            }

            public void ProxyError(string label, Exception ex)
            {
                Proxy["action"] = "Error";
                Proxy["error"] = ex.Message;
                Warn(label + ex.Message);
            }

            public void Notify()
            {
                string error = ProxyController.Notify();
                Proxy["wininetNotified"] = error.Length == 0;
                Proxy["wininetError"] = error;
                if (error.Length != 0) Warn(error);
            }

            public void SaveReports(string directory, string latest, bool restore)
            {
                string prefix = Path.Combine(directory, restore ? "last-restore-report" : "last-report");
                string now = DateTime.Now.ToString("o");
                lines.Insert(0, (restore ? "恢复 " : "切换 ") + now);
                if (lines.Count == 1) lines.Add("无需重复操作。");
                JsonHelper.WriteText(prefix + ".txt", string.Join(Environment.NewLine, lines.ToArray()));
                Result.ReportPath = prefix + ".txt";
                JsonHelper.WriteText(prefix + ".json", JsonHelper.Serialize(new JsonObject {
                    { "generatedAt", now }, { "backupPath", latest }, { "hasIssues", Result.HasIssues },
                    { "systemProxy", Proxy }, { "apps", Apps }, { "services", Services }
                }));
                if (!restore)
                {
                    string archive = Path.Combine(directory, "backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fffffff") + ".json");
                    JsonHelper.WriteAtomic(archive, File.ReadAllText(latest), null);
                }
            }
        }
    }
}
