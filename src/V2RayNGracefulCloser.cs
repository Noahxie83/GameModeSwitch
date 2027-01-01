using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace GameModeSwitchApp
{
    internal sealed class V2RayNExitResult
    {
        public int Pid;
        public string Action = "Error";
        public string Error = "";
        public bool WasElevated;
    }

    // Sends a targeted WM_QUERYENDSESSION + WM_ENDSESSION ONLY to v2rayN's own verified
    // WPF main window handle (never broadcast to the system). v2rayN handles this in
    // Current_SessionEnding -> AppExitAsync, cleanly shutting down sing-box/xray,
    // clearing system proxy, and removing the TUN adapter without any UI scraping or Process.Kill.
    internal static class V2RayNGracefulCloser
    {
        private const int MessageTimeoutMs = 5000;
        private const int ExitWaitSeconds = 15;
        private const int CoreDrainSeconds = 6;

        public static bool IsProcessElevated(int pid)
        {
            IntPtr hProc = IntPtr.Zero;
            IntPtr hToken = IntPtr.Zero;
            try
            {
                hProc = NativeMethods.OpenProcess(NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
                if (hProc == IntPtr.Zero) return false;
                if (!NativeMethods.OpenProcessToken(hProc, NativeMethods.TOKEN_QUERY, out hToken)) return false;
                NativeMethods.TOKEN_ELEVATION elev;
                int retLen;
                if (!NativeMethods.GetTokenInformation(hToken, NativeMethods.TokenElevation, out elev, 4, out retLen))
                    return false;
                return elev.TokenIsElevated != 0;
            }
            catch (Exception) { return false; }
            finally
            {
                if (hToken != IntPtr.Zero) NativeMethods.CloseHandle(hToken);
                if (hProc != IntPtr.Zero) NativeMethods.CloseHandle(hProc);
            }
        }

        public static V2RayNExitResult CloseByOfficialMenu(int pid, long expectedStartTicks, string expectedExePath)
        {
            V2RayNExitResult result = new V2RayNExitResult();
            result.Pid = pid;

            if (!ProcessScanner.IsAppPath("v2rayN", expectedExePath))
            {
                result.Action = "Error";
                result.Error = "v2rayN 路径校验未通过。";
                return result;
            }

            Process target = null;
            try
            {
                try { target = Process.GetProcessById(pid); }
                catch (ArgumentException)
                {
                    result.Action = "AlreadyExited";
                    return result;
                }

                using (Process self = Process.GetCurrentProcess())
                {
                    if (target.Id == self.Id || target.SessionId == 0 || target.SessionId != self.SessionId ||
                        !string.Equals(target.ProcessName, "v2rayN", StringComparison.OrdinalIgnoreCase))
                    {
                        result.Action = "PidReusedSkipped";
                        return result;
                    }
                }

                string actualPath = ProcessScanner.GetExecutablePathSafe(target);
                if (!string.Equals(actualPath, expectedExePath, StringComparison.OrdinalIgnoreCase))
                {
                    result.Action = "PidReusedSkipped";
                    return result;
                }

                long actualTicks = ProcessScanner.GetStartTicksSafe(target);
                if (expectedStartTicks != 0 && actualTicks != expectedStartTicks)
                {
                    result.Action = "PidReusedSkipped";
                    return result;
                }

                result.WasElevated = IsProcessElevated(pid);
                if (target.HasExited)
                {
                    result.Action = "AlreadyExited";
                    return result;
                }

                // Gather verified top-level windows belonging strictly to v2rayN's own PID.
                // Never uses HWND_BROADCAST; targets .NET-BroadcastEventWindow and v2rayN HwndWrappers
                // so v2rayN's built-in Current_SessionEnding -> AppExitAsync handler fires cleanly.
                List<IntPtr> targets = FindV2RayNSessionWindows(pid);
                if (targets.Count == 0)
                {
                    result.Action = "V2RayNWindowNotFound";
                    result.Error = "未找到 v2rayN 窗口，请从托盘右键退出。";
                    return result;
                }

                bool anyAccepted = false;
                bool anyResponded = false;
                for (int i = 0; i < targets.Count; i++)
                {
                    if (target.HasExited) break;
                    IntPtr hwnd = targets[i];

                    IntPtr queryResult;
                    IntPtr sentQuery = NativeMethods.SendMessageTimeout(
                        hwnd,
                        NativeMethods.WM_QUERYENDSESSION,
                        IntPtr.Zero,
                        IntPtr.Zero,
                        NativeMethods.SMTO_ABORTIFHUNG,
                        MessageTimeoutMs,
                        out queryResult);

                    if (sentQuery == IntPtr.Zero) continue;
                    anyResponded = true;
                    if (queryResult == IntPtr.Zero) continue;
                    anyAccepted = true;

                    IntPtr endResult;
                    NativeMethods.SendMessageTimeout(
                        hwnd,
                        NativeMethods.WM_ENDSESSION,
                        new IntPtr(1),
                        IntPtr.Zero,
                        NativeMethods.SMTO_ABORTIFHUNG,
                        MessageTimeoutMs,
                        out endResult);

                    if (target.WaitForExit(2500))
                    {
                        WaitForProxyCoresToDrain(Path.GetDirectoryName(expectedExePath), CoreDrainSeconds * 1000);
                        TryDeleteOldDump();
                        result.Action = "ClosedGracefully";
                        return result;
                    }
                }

                if (!anyResponded)
                {
                    result.Action = "V2RayNExitMenuNotFound";
                    result.Error = "v2rayN 未响应退出通知，请从托盘右键退出。";
                    return result;
                }
                if (!anyAccepted)
                {
                    result.Action = "CloseRejected";
                    result.Error = "v2rayN 拒绝了退出请求，请从托盘右键退出。";
                    return result;
                }

                if (target.WaitForExit(ExitWaitSeconds * 1000))
                {
                    WaitForProxyCoresToDrain(Path.GetDirectoryName(expectedExePath), CoreDrainSeconds * 1000);
                    TryDeleteOldDump();
                    result.Action = "ClosedGracefully";
                    return result;
                }

                result.Action = "TimeoutStillRunning";
                result.Error = "已向 v2rayN 发送官方会话退出通知，但仍未退出，请从托盘右键退出。";
                return result;
            }
            catch (Exception ex)
            {
                result.Action = "Error";
                result.Error = ex.Message;
                return result;
            }
            finally
            {
                if (target != null) target.Dispose();
            }
        }

        private static List<IntPtr> FindV2RayNSessionWindows(int pid)
        {
            List<IntPtr> broadcast = new List<IntPtr>();
            List<IntPtr> notifyOrApp = new List<IntPtr>();
            List<IntPtr> mainWnd = new List<IntPtr>();

            NativeMethods.EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                uint wndPid;
                NativeMethods.GetWindowThreadProcessId(hWnd, out wndPid);
                if (wndPid != (uint)pid) return true;

                StringBuilder cls = new StringBuilder(256);
                StringBuilder title = new StringBuilder(256);
                NativeMethods.GetClassName(hWnd, cls, cls.Capacity);
                NativeMethods.GetWindowText(hWnd, title, title.Capacity);
                string c = cls.ToString();
                string t = title.ToString();

                if (c.StartsWith(".NET-BroadcastEventWindow", StringComparison.OrdinalIgnoreCase))
                    broadcast.Add(hWnd);
                else if (c.StartsWith("HwndWrapper[v2rayN", StringComparison.OrdinalIgnoreCase) &&
                         t.StartsWith("v2rayN", StringComparison.OrdinalIgnoreCase))
                    mainWnd.Add(hWnd);
                else if (c.StartsWith("HwndWrapper[v2rayN", StringComparison.OrdinalIgnoreCase))
                    notifyOrApp.Add(hWnd);
                return true;
            }, IntPtr.Zero);

            List<IntPtr> ordered = new List<IntPtr>();
            ordered.AddRange(broadcast);
            ordered.AddRange(notifyOrApp);
            ordered.AddRange(mainWnd);
            return ordered;
        }

        private static void WaitForProxyCoresToDrain(string v2rayNDir, int waitMs)
        {
            if (string.IsNullOrEmpty(v2rayNDir)) return;
            string prefix = v2rayNDir.TrimEnd('\\') + "\\";
            string[] coreNames = new string[] { "sing-box", "xray" };
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(waitMs);
            while (DateTime.UtcNow < deadline)
            {
                bool anyAlive = false;
                for (int i = 0; i < coreNames.Length; i++)
                {
                    Process[] procs;
                    try { procs = Process.GetProcessesByName(coreNames[i]); }
                    catch (Exception) { continue; }
                    for (int j = 0; j < procs.Length; j++)
                    {
                        using (Process p = procs[j])
                        {
                            string exe = ProcessScanner.GetExecutablePathSafe(p);
                            if (exe.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                                anyAlive = true;
                        }
                    }
                }
                if (!anyAlive) return;
                Thread.Sleep(250);
            }
        }

        private static void TryDeleteOldDump()
        {
            try
            {
                string dumpPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "state", "v2rayn-ui-dump.txt");
                if (File.Exists(dumpPath)) File.Delete(dumpPath);
            }
            catch (Exception) { }
        }
    }
}
