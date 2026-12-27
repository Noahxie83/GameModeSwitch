using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace GameModeSwitchApp
{
    internal static class ProcessScanner
    {
        private const StringComparison IgnoreCase = StringComparison.OrdinalIgnoreCase;

        internal static bool IsAppPath(string name, string path)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(path) ||
                    path.Length < 7 || path[1] != ':' || path[2] != '\\' || path.IndexOf(':', 2) >= 0)
                    return false;
                string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                return windows.Length > 0 && !path.StartsWith(windows.TrimEnd('\\') + "\\", IgnoreCase)
                    && string.Equals(Path.GetFullPath(path), path, IgnoreCase)
                    && string.Equals(Path.GetFileName(path), name + ".exe", IgnoreCase)
                    && !string.Equals(path, System.Reflection.Assembly.GetExecutingAssembly().Location, IgnoreCase);
            }
            catch (Exception) { return false; }
        }

        private static string ExecutablePath(Process process)
        {
            if (process == null) return "";
            IntPtr handle = IntPtr.Zero;
            try
            {
                handle = NativeMethods.OpenProcess(NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, process.Id);
                if (handle != IntPtr.Zero)
                {
                    StringBuilder buffer = new StringBuilder(32768);
                    int length = buffer.Capacity;
                    if (NativeMethods.QueryFullProcessImageName(handle, 0, buffer, ref length))
                        return buffer.ToString(0, length);
                }
            }
            catch (Exception) { }
            finally
            {
                if (handle != IntPtr.Zero) NativeMethods.CloseHandle(handle);
            }
            try
            {
                using (ProcessModule module = process.MainModule)
                    return module == null ? "" : module.FileName ?? "";
            }
            catch (Exception) { return ""; }
        }

        private static long StartTicks(Process process)
        {
            try { return process.StartTime.ToUniversalTime().Ticks; }
            catch (Exception) { return 0; }
        }

        private static bool HasWindow(Process process)
        {
            try { return process.MainWindowHandle != IntPtr.Zero; }
            catch (Exception) { return false; }
        }

        private static void VisitSession(Action<Process> visit)
        {
            using (Process self = Process.GetCurrentProcess())
            {
                int session = self.SessionId;
                if (session == 0) return;
                Process[] processes = Process.GetProcesses();
                try
                {
                    foreach (Process process in processes)
                    {
                        try
                        {
                            if (process.Id != self.Id && process.SessionId == session) visit(process);
                        }
                        catch (InvalidOperationException) { }
                        catch (System.ComponentModel.Win32Exception) { }
                        catch (NotSupportedException) { }
                    }
                }
                finally
                {
                    foreach (Process process in processes) process.Dispose();
                }
            }
        }

        public static List<CandidateApp> Candidates()
        {
            List<CandidateApp> items = new List<CandidateApp>();
            Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            VisitSession(delegate(Process process)
            {
                if (!HasWindow(process)) return;
                string name = process.ProcessName;
                string path = ExecutablePath(process);
                if (!IsAppPath(name, path) || seen.ContainsKey(path)) return;
                seen.Add(path, true);
                items.Add(new CandidateApp { processName = name, executablePath = path, displayName = name + " - " + path });
            });
            items.Sort(delegate(CandidateApp a, CandidateApp b)
            {
                return string.Compare(a.displayName, b.displayName, IgnoreCase);
            });
            return items;
        }

        public static void Populate(ScanResult scan, AutoConfig config)
        {
            List<AppEntry> entries = SafeCatalog.Presets();
            entries.AddRange(config.customApps);
            foreach (AppEntry entry in entries)
                scan.Groups.Add(new MatchedAppGroup(entry, config.IsExcluded(entry.key)));

            // A PID belongs to just one row. The v2 picker stored the full path as its filter.
            VisitSession(delegate(Process process)
            {
                string name = process.ProcessName;
                foreach (MatchedAppGroup group in scan.Groups)
                {
                    AppEntry entry = group.Entry;
                    if (!SafeCatalog.Matches(entry, name)) continue;
                    long ticks = StartTicks(process);
                    string path = ExecutablePath(process);
                    if (!IsAppPath(name, path)) return;
                    if (entry.isCustom && !string.Equals(path, entry.exePathContains, IgnoreCase)) continue;
                    MatchedProcess match = new MatchedProcess {
                        name = entry.name, type = entry.type, processName = name, pid = process.Id,
                        executablePath = path, startTimeUtcTicks = ticks, hasMainWindow = HasWindow(process)
                    };
                    group.Add(match);
                    if (!group.Excluded) scan.Included.Add(match);
                    return;
                }
            });
        }

        public static bool IsExecutableRunning(string processName, string executablePath)
        {
            if (!IsAppPath(processName, executablePath)) return false;
            bool found = false;
            bool uncertain = false;
            using (Process self = Process.GetCurrentProcess())
            {
                Process[] processes = Process.GetProcessesByName(processName);
                try
                {
                    foreach (Process process in processes)
                    {
                        if (process == null) continue;
                        try
                        {
                            if (process.SessionId != self.SessionId) continue;
                            string path = ExecutablePath(process);
                            if (path.Length == 0) uncertain = true;
                            if (string.Equals(path, executablePath, IgnoreCase)) found = true;
                        }
                        catch (Exception) { uncertain = true; }
                    }
                }
                finally
                {
                    foreach (Process process in processes)
                        if (process != null) process.Dispose();
                }
            }
            if (uncertain && !found) throw new IOException("无法确认是否已有实例运行。");
            return found;
        }

        public static string Close(MatchedProcess match, int timeoutSeconds, out string error)
        {
            error = "";
            if (!match.hasMainWindow) return "NoMainWindow";
            bool sent = false;
            try
            {
                using (Process process = Process.GetProcessById(match.pid))
                using (Process self = Process.GetCurrentProcess())
                {
                    if (process.Id == self.Id || process.SessionId == 0 || process.SessionId != self.SessionId ||
                        !string.Equals(process.ProcessName, match.processName, IgnoreCase) ||
                        !IsAppPath(match.processName, match.executablePath) ||
                        !string.Equals(ExecutablePath(process), match.executablePath, IgnoreCase) ||
                        (match.startTimeUtcTicks != 0 && StartTicks(process) != match.startTimeUtcTicks))
                        return "PidReusedSkipped";
                    if (!HasWindow(process)) return "NoMainWindow";
                    if (process.HasExited) return "AlreadyExited";
                    sent = process.CloseMainWindow();
                    if (!sent) return "CloseRejected";
                    return process.WaitForExit(checked(timeoutSeconds * 1000)) ? "ClosedGracefully" : "TimeoutStillRunning";
                }
            }
            catch (ArgumentException) { return sent ? "CloseUnconfirmed" : "AlreadyExited"; }
            catch (InvalidOperationException) { return sent ? "CloseUnconfirmed" : "AlreadyExited"; }
            catch (Exception ex)
            {
                error = ex.Message;
                return sent ? "CloseUnconfirmed" : "Error";
            }
        }

        public static string Restart(string processName, string path, AutoConfig config)
        {
            if (!IsAppPath(processName, path)) return "ManualMissingPath";
            if (IsExecutableRunning(processName, path)) return "SkippedAlreadyRunning";
            if (!File.Exists(path)) return "ManualMissingPath";
            if (!SafeCatalog.IsApproved(processName, path, config))
                throw new InvalidOperationException("程序未列入内置或自定义名单，请手动启动后重试。");
            ProcessStartInfo info = new ProcessStartInfo(path);
            info.WorkingDirectory = Path.GetDirectoryName(path);
            info.UseShellExecute = false;
            using (Process started = Process.Start(info))
            {
                if (started == null) throw new IOException("未能启动程序。");
            }
            return "Started";
        }
    }
}
