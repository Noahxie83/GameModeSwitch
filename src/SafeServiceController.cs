using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.ServiceProcess;
using System.Windows.Forms;
using JsonObject = System.Collections.Generic.Dictionary<string, object>;

namespace GameModeSwitchApp
{
    internal sealed class ServiceEntry
    {
        public string key;
        public string serviceName;
        public string displayName;
        public string type;

        public ServiceEntry(string key, string serviceName, string displayName, string type)
        {
            this.key = key;
            this.serviceName = serviceName;
            this.displayName = displayName;
            this.type = type;
        }
    }

    internal sealed class MatchedService
    {
        public readonly ServiceEntry Entry;
        public readonly bool Excluded;
        public bool Exists;
        public bool Readable;
        public string Status = "Unknown";
        public bool IsRunning;
        public string Error = "";

        public MatchedService(ServiceEntry entry, bool excluded)
        {
            Entry = entry;
            Excluded = excluded;
        }
    }

    internal sealed class RestoreServiceItem
    {
        public string Key;
        public string ServiceName;
        public string DisplayName;
        public string LastError;
    }

    internal sealed class ServiceOpItemResult
    {
        public string ServiceName = "";
        public string Action = "Error";
        public string Error = "";
    }

    // Strict allowlist controller for user-installed streaming / KVM Windows services ONLY.
    // Never modifies StartType, never kills processes, and never touches any other service.
    internal static class SafeServiceController
    {
        private const int WaitSeconds = 15;
        private const int UacCancelledErrorCode = 1223;

        private static readonly ServiceEntry[] Allowlist = new ServiceEntry[]
        {
            new ServiceEntry("service:sunshineservice", "SunshineService", "Sunshine 串流服务", "remote"),
            new ServiceEntry("service:deskflow", "Deskflow", "Deskflow 键鼠共享服务", "remote")
        };

        public static List<ServiceEntry> Presets()
        {
            return new List<ServiceEntry>(Allowlist);
        }

        public static ServiceEntry FindByName(string serviceName)
        {
            if (string.IsNullOrEmpty(serviceName)) return null;
            for (int i = 0; i < Allowlist.Length; i++)
                if (string.Equals(Allowlist[i].serviceName, serviceName, StringComparison.OrdinalIgnoreCase))
                    return Allowlist[i];
            return null;
        }

        public static bool IsAllowed(string serviceName)
        {
            return FindByName(serviceName) != null;
        }

        public static bool IsElevated()
        {
            try
            {
                using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                {
                    if (identity == null) return false;
                    WindowsPrincipal principal = new WindowsPrincipal(identity);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch (Exception) { return false; }
        }

        public static MatchedService Probe(ServiceEntry entry, bool excluded)
        {
            MatchedService result = new MatchedService(entry, excluded);
            if (!IsAllowed(entry.serviceName))
            {
                result.Error = "不在允许的服务白名单内。";
                return result;
            }
            try
            {
                using (ServiceController sc = new ServiceController(entry.serviceName))
                {
                    ServiceControllerStatus status = sc.Status;
                    result.Exists = true;
                    result.Readable = true;
                    result.Status = status.ToString();
                    result.IsRunning = status == ServiceControllerStatus.Running ||
                        status == ServiceControllerStatus.StartPending ||
                        status == ServiceControllerStatus.ContinuePending ||
                        status == ServiceControllerStatus.Paused;
                }
            }
            catch (InvalidOperationException)
            {
                result.Exists = false;
                result.Readable = true;
                result.Status = "NotInstalled";
            }
            catch (Exception ex)
            {
                result.Exists = true;
                result.Readable = false;
                result.Status = "Unreadable";
                result.Error = ex.Message;
            }
            return result;
        }

        public static void Populate(ScanResult scan, AutoConfig config)
        {
            for (int i = 0; i < Allowlist.Length; i++)
            {
                ServiceEntry entry = Allowlist[i];
                MatchedService svc = Probe(entry, config.IsExcluded(entry.key));
                scan.Services.Add(svc);
                if (svc.Exists && svc.Readable && svc.IsRunning && !svc.Excluded)
                    scan.IncludedServices.Add(svc);
            }
        }

        public static Dictionary<string, ServiceOpItemResult> ExecuteBatch(string action, List<string> serviceNames, string stateDirectory)
        {
            Dictionary<string, ServiceOpItemResult> map = new Dictionary<string, ServiceOpItemResult>(StringComparer.OrdinalIgnoreCase);
            if ((action != "stop" && action != "start") || serviceNames == null || serviceNames.Count == 0)
                return map;

            List<string> safeNames = new List<string>();
            for (int i = 0; i < serviceNames.Count; i++)
            {
                ServiceEntry entry = FindByName(serviceNames[i]);
                if (entry == null)
                {
                    ServiceOpItemResult rejected = new ServiceOpItemResult();
                    rejected.ServiceName = serviceNames[i] ?? "";
                    rejected.Action = "Error";
                    rejected.Error = "服务不在白名单内。";
                    map[rejected.ServiceName] = rejected;
                    continue;
                }
                if (!safeNames.Contains(entry.serviceName)) safeNames.Add(entry.serviceName);
            }
            if (safeNames.Count == 0) return map;

            if (IsElevated())
                return RunInProcess(action, safeNames);

            string resultPath = Path.Combine(stateDirectory, "service-op-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                string args = "--service-op " + action + " \"" + resultPath + "\"";
                for (int i = 0; i < safeNames.Count; i++)
                    args += " \"" + safeNames[i] + "\"";

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = Application.ExecutablePath;
                psi.Arguments = args;
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                psi.WindowStyle = ProcessWindowStyle.Hidden;

                using (Process helper = Process.Start(psi))
                {
                    if (helper == null)
                    {
                        FillAll(map, safeNames, "Error", "无法启动提权辅助操作。");
                        return map;
                    }
                    if (!helper.WaitForExit((WaitSeconds * safeNames.Count + 20) * 1000))
                    {
                        FillAll(map, safeNames, "Error", "等待服务操作超时，请刷新检查当前状态。");
                        return map;
                    }
                }

                ReadResults(resultPath, map);
                foreach (string name in safeNames)
                {
                    if (!map.ContainsKey(name))
                    {
                        ServiceOpItemResult missing = new ServiceOpItemResult();
                        missing.ServiceName = name;
                        missing.Action = "Error";
                        missing.Error = "未收到服务操作结果，请检查当前服务状态。";
                        map[name] = missing;
                    }
                }
            }
            catch (Win32Exception ex)
            {
                if (ex.NativeErrorCode == UacCancelledErrorCode)
                    FillAll(map, safeNames, "UserCancelledUac", "已取消管理员授权（UAC）。");
                else
                    FillAll(map, safeNames, "Error", ex.Message);
            }
            catch (Exception ex)
            {
                FillAll(map, safeNames, "Error", ex.Message);
            }
            finally
            {
                try
                {
                    if (File.Exists(resultPath)) File.Delete(resultPath);
                }
                catch (Exception) { }
            }
            return map;
        }

        // Entry point when invoked as "--service-op <stop|start> <resultJsonPath> <service1> ..."
        public static int RunHelperCommand(string[] args)
        {
            if (args == null || args.Length < 4) return 2;
            string action = args[1];
            if (action != "stop" && action != "start") return 2;
            string resultPath = args[2];
            try
            {
                string expectedDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "state")).TrimEnd('\\') + "\\";
                string fullResult = Path.GetFullPath(resultPath);
                string fileName = Path.GetFileName(fullResult);
                if (!fullResult.StartsWith(expectedDir, StringComparison.OrdinalIgnoreCase) ||
                    !fileName.StartsWith("service-op-", StringComparison.OrdinalIgnoreCase) ||
                    !fileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                    return 4;
                resultPath = fullResult;
            }
            catch (Exception)
            {
                return 4;
            }
            List<string> safeNames = new List<string>();
            for (int i = 3; i < args.Length; i++)
            {
                ServiceEntry entry = FindByName(args[i]);
                if (entry == null) return 3;
                if (!safeNames.Contains(entry.serviceName)) safeNames.Add(entry.serviceName);
            }
            if (safeNames.Count == 0) return 2;

            Dictionary<string, ServiceOpItemResult> results = RunInProcess(action, safeNames);
            bool anyError = false;
            List<JsonObject> rows = new List<JsonObject>();
            foreach (ServiceOpItemResult item in results.Values)
            {
                if (item.Action == "Error" || item.Action == "StopTimeout" || item.Action == "StartTimeout")
                    anyError = true;
                rows.Add(new JsonObject {
                    { "serviceName", item.ServiceName },
                    { "action", item.Action },
                    { "error", item.Error }
                });
            }
            try
            {
                JsonObject doc = new JsonObject { { "action", action }, { "services", rows } };
                JsonHelper.WriteText(resultPath, JsonHelper.Serialize(doc));
            }
            catch (Exception)
            {
                return 4;
            }
            return anyError ? 1 : 0;
        }

        private static Dictionary<string, ServiceOpItemResult> RunInProcess(string action, List<string> serviceNames)
        {
            Dictionary<string, ServiceOpItemResult> map = new Dictionary<string, ServiceOpItemResult>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < serviceNames.Count; i++)
            {
                string name = serviceNames[i];
                ServiceOpItemResult res = new ServiceOpItemResult();
                res.ServiceName = name;
                if (!IsAllowed(name))
                {
                    res.Action = "Error";
                    res.Error = "不在允许的服务白名单内。";
                    map[name] = res;
                    continue;
                }
                try
                {
                    using (ServiceController sc = new ServiceController(name))
                    {
                        ServiceControllerStatus status = sc.Status;
                        if (action == "stop")
                        {
                            if (status == ServiceControllerStatus.Stopped)
                            {
                                res.Action = "AlreadyStopped";
                            }
                            else
                            {
                                if (status != ServiceControllerStatus.StopPending)
                                    sc.Stop();
                                sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(WaitSeconds));
                                res.Action = "Stopped";
                            }
                        }
                        else
                        {
                            if (status == ServiceControllerStatus.Running)
                            {
                                res.Action = "ServiceAlreadyRunning";
                            }
                            else
                            {
                                if (status == ServiceControllerStatus.StopPending)
                                    sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(WaitSeconds));
                                sc.Refresh();
                                if (sc.Status != ServiceControllerStatus.Running && sc.Status != ServiceControllerStatus.StartPending)
                                    sc.Start();
                                sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(WaitSeconds));
                                res.Action = "Started";
                            }
                        }
                    }
                }
                catch (System.ServiceProcess.TimeoutException)
                {
                    res.Action = action == "stop" ? "StopTimeout" : "StartTimeout";
                    res.Error = "等待服务状态变更超时（" + WaitSeconds + " 秒）。";
                }
                catch (InvalidOperationException ex)
                {
                    res.Action = "ServiceNotFound";
                    res.Error = ex.Message;
                }
                catch (Exception ex)
                {
                    res.Action = "Error";
                    res.Error = ex.Message;
                }
                map[name] = res;
            }
            return map;
        }

        private static void FillAll(Dictionary<string, ServiceOpItemResult> map, List<string> names, string action, string error)
        {
            for (int i = 0; i < names.Count; i++)
            {
                ServiceOpItemResult r = new ServiceOpItemResult();
                r.ServiceName = names[i];
                r.Action = action;
                r.Error = error;
                map[names[i]] = r;
            }
        }

        private static void ReadResults(string path, Dictionary<string, ServiceOpItemResult> map)
        {
            string raw = JsonHelper.ReadOptional(path);
            if (raw == null) return;
            JsonObject doc = JsonHelper.Parse(raw);
            foreach (JsonObject row in JsonHelper.Objects(doc, "services"))
            {
                ServiceOpItemResult r = new ServiceOpItemResult();
                r.ServiceName = JsonHelper.Optional<string>(row, "serviceName", "");
                r.Action = JsonHelper.Optional<string>(row, "action", "Error");
                r.Error = JsonHelper.Optional<string>(row, "error", "");
                if (r.ServiceName.Length > 0) map[r.ServiceName] = r;
            }
        }
    }
}
