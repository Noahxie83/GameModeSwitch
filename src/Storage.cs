using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using JsonObject = System.Collections.Generic.Dictionary<string, object>;

namespace GameModeSwitchApp
{
    internal sealed class ConfigStore
    {
        private readonly string path;
        private string source;

        public ConfigStore(string directory)
        {
            path = Path.Combine(directory, "auto-config.json");
        }

        public AutoConfig Load()
        {
            string raw = JsonHelper.ReadOptional(path);
            AutoConfig config = Parse(raw);
            source = raw;
            return config;
        }

        internal AutoConfig ReadForRestore()
        {
            return Parse(JsonHelper.ReadOptional(path));
        }

        private static AutoConfig Parse(string raw)
        {
            AutoConfig config = new AutoConfig();
            if (raw != null)
            {
                JsonObject data = JsonHelper.Parse(raw);
                if (data.ContainsKey("version"))
                    JsonHelper.Require(JsonHelper.Integer(data["version"]) == 2, "version");
                config.excludeSystemProxy = JsonHelper.Optional<bool>(data, "excludeSystemProxy", false);
                if (data.ContainsKey("closeTimeoutSeconds"))
                {
                    long seconds = JsonHelper.Integer(data["closeTimeoutSeconds"]);
                    if (seconds >= 1 && seconds <= int.MaxValue / 1000) config.closeTimeoutSeconds = (int)seconds;
                }
                foreach (object key in JsonHelper.Optional<System.Collections.IList>(data, "excludedKeys", new object[0]))
                {
                    JsonHelper.Require(key is string, "excludedKeys");
                    config.SetExcluded(((string)key).Trim(), true);
                }
                foreach (object key in JsonHelper.Optional<System.Collections.IList>(data, "includedServiceKeys", new object[0]))
                {
                    JsonHelper.Require(key is string, "includedServiceKeys");
                    config.SetServiceIncluded(((string)key).Trim(), true);
                }
                if (data.ContainsKey("customApps"))
                {
                    List<AppEntry> presets = SafeCatalog.Presets();
                    foreach (JsonObject saved in JsonHelper.Objects(data, "customApps"))
                    {
                        AppEntry entry = new AppEntry();
                        entry.key = JsonHelper.Required<string>(saved, "key");
                        entry.name = JsonHelper.Required<string>(saved, "name");
                        entry.processName = JsonHelper.Required<string>(saved, "processName").Trim();
                        if (entry.processName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                            entry.processName = entry.processName.Substring(0, entry.processName.Length - 4);
                        entry.exePathContains = JsonHelper.Optional<string>(saved, "exePathContains", "");
                        entry.type = "custom";
                        entry.isCustom = true;
                        // Never let duplicate v2 entries bypass a previous exclusion.
                        foreach (AppEntry preset in presets)
                            if (SafeCatalog.Matches(preset, entry.processName) && config.IsExcluded(entry.key))
                                config.SetExcluded(preset.key, true);
                        config.customApps.Add(entry);
                    }
                }
            }
            return config;
        }

        public void Save(AutoConfig config)
        {
            List<JsonObject> custom = new List<JsonObject>();
            foreach (AppEntry entry in config.customApps)
                custom.Add(new JsonObject {
                    { "key", entry.key }, { "name", entry.name }, { "processName", entry.processName },
                    { "exePathContains", entry.exePathContains }
                });
            string next = JsonHelper.Serialize(new JsonObject {
                { "version", config.version }, { "excludeSystemProxy", config.excludeSystemProxy },
                { "closeTimeoutSeconds", config.closeTimeoutSeconds },
                { "excludedKeys", config.excludedKeys },
                { "includedServiceKeys", config.includedServiceKeys },
                { "customApps", custom }
            });
            JsonHelper.WriteAtomic(path, next, source);
            source = next;
        }
    }

    internal sealed class BackupStore
    {
        private readonly string directory;
        public readonly string LatestPath;

        public BackupStore(string directory)
        {
            this.directory = directory;
            LatestPath = Path.Combine(directory, "backup-latest.json");
        }

        // Held for the entire operation, including retries, across desktop sessions.
        public FileStream Acquire()
        {
            Directory.CreateDirectory(directory);
            return new FileStream(Path.Combine(directory, "switch.lock"), FileMode.OpenOrCreate,
                FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
        }

        public BackupLoadResult Load()
        {
            try
            {
                string source = JsonHelper.ReadOptional(LatestPath);
                return source == null ? new BackupLoadResult() : Decode(source);
            }
            catch (Exception ex)
            {
                return new BackupLoadResult { exists = true, Error = ex.Message };
            }
        }

        public static bool AppDone(JsonObject app)
        {
            string result = JsonHelper.Optional<string>(app, "restoreResult", "");
            return result == "Started" || result == "SkippedAlreadyRunning";
        }

        private static bool IsTimestamp(string value)
        {
            DateTimeOffset parsed;
            return DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed);
        }

        private static readonly string[] CloseResults = {
            "Pending", "CloseRequested", "NoMainWindow", "PidReusedSkipped", "AlreadyExited",
            "CloseRejected", "ClosedGracefully", "TimeoutStillRunning", "CloseUnconfirmed", "Error",
            "V2RayNWindowNotFound", "V2RayNExitMenuNotFound", "UserCancelledUac"
        };

        private static BackupLoadResult Decode(string source)
        {
            JsonObject data = JsonHelper.Parse(source);
            JsonHelper.Require(JsonHelper.Integer(JsonHelper.Field(data, "version")) == 1, "version");
            BackupLoadResult state = new BackupLoadResult();
            state.exists = true;
            state.Source = source;
            state.Data = data;
            state.savedAt = JsonHelper.Required<string>(data, "savedAt");
            state.restored = JsonHelper.Required<bool>(data, "restored");
            string restoredAt = JsonHelper.Required<string>(data, "restoredAt");
            JsonHelper.Require(IsTimestamp(state.savedAt) &&
                (state.restored ? IsTimestamp(restoredAt) : restoredAt.Length == 0), "savedAt/restoredAt");
            JsonHelper.Require(!string.IsNullOrWhiteSpace(JsonHelper.Required<string>(data, "host")), "host");
            JsonHelper.Require(!string.IsNullOrWhiteSpace(JsonHelper.Required<string>(data, "user")), "user");

            JsonObject proxy = JsonHelper.Required<JsonObject>(data, "systemProxy");
            bool managed = JsonHelper.Required<bool>(proxy, "managed");
            JsonHelper.Required<bool>(proxy, "clearAutoConfigUrl");
            bool pending = JsonHelper.Required<bool>(proxy, "restorePending");
            bool modified = JsonHelper.Required<bool>(proxy, "modified");
            bool done = JsonHelper.Optional<bool>(proxy, "proxyRestored", false);
            JsonHelper.Optional<string>(proxy, "restoreError", "");
            ProxySnapshot before = ProxySnapshot.Parse(JsonHelper.Required<JsonObject>(proxy, "before"));
            JsonHelper.Require(!(pending || modified) || (managed && before.readable), "systemProxy.before");
            // Legacy completed backups retained both flags, without a proxyRestored field.
            if (proxy.ContainsKey("proxyRestored"))
                JsonHelper.Require(!(done && pending) && !(state.restored && (pending || (modified && !done))), "proxyRestored");
            state.RestoreProxy = !state.restored && !done && (pending || modified);

            foreach (JsonObject app in JsonHelper.Objects(data, "apps"))
            {
                string name = JsonHelper.Required<string>(app, "name");
                JsonHelper.Required<string>(app, "type");
                string processName = JsonHelper.Required<string>(app, "processName");
                string path = JsonHelper.Required<string>(app, "executablePath");
                long pid = JsonHelper.Integer(JsonHelper.Field(app, "pid"));
                JsonHelper.Require(pid > 0 && pid <= int.MaxValue && !string.IsNullOrWhiteSpace(processName), "pid/processName");
                if (app.ContainsKey("startTimeUtcTicks"))
                {
                    long ticks = JsonHelper.Integer(app["startTimeUtcTicks"]);
                    JsonHelper.Require(ticks >= 0 && ticks <= DateTime.MaxValue.Ticks, "startTimeUtcTicks");
                }
                string close = JsonHelper.Required<string>(app, "closeResult");
                JsonHelper.Require(Array.IndexOf(CloseResults, close) >= 0, "closeResult");
                JsonHelper.Optional<string>(app, "restoreError", "");
                string result = JsonHelper.Optional<string>(app, "restoreResult", "");
                JsonHelper.Require(result == "" || result == "Pending" || result == "SkippedNotClosed" ||
                    result == "ManualMissingPath" || result == "Error" || AppDone(app), "restoreResult");
                if (close != "ClosedGracefully")
                    JsonHelper.Require(result == "" || result == "Pending" || result == "SkippedNotClosed", "restoreResult");
                else JsonHelper.Require(result != "SkippedNotClosed", "restoreResult");
                if (close == "ClosedGracefully" && !AppDone(app))
                {
                    JsonHelper.Require(!state.restored || !app.ContainsKey("restoreResult"), "restoreResult");
                    if (!state.restored)
                        state.RemainingApps.Add(new RestoreItem {
                            Name = name, ExecutablePath = path, LastError = JsonHelper.Optional<string>(app, "restoreError", "")
                        });
                }
            }
            if (data.ContainsKey("services"))
            {
                foreach (JsonObject svc in JsonHelper.Objects(data, "services"))
                {
                    string key = JsonHelper.Required<string>(svc, "key");
                    string svcName = JsonHelper.Required<string>(svc, "serviceName");
                    string displayName = JsonHelper.Required<string>(svc, "displayName");
                    JsonHelper.Require(SafeServiceController.IsAllowed(svcName), "services.serviceName");
                    bool svcPending = JsonHelper.Required<bool>(svc, "restorePending");
                    bool stoppedByTool = JsonHelper.Optional<bool>(svc, "stoppedByTool", false);
                    bool svcDone = JsonHelper.Optional<bool>(svc, "serviceRestored", false);
                    string svcError = JsonHelper.Optional<string>(svc, "restoreError", "");
                    if (!state.restored && !svcDone && (svcPending || stoppedByTool))
                    {
                        state.RemainingServices.Add(new RestoreServiceItem {
                            Key = key, ServiceName = svcName, DisplayName = displayName, LastError = svcError
                        });
                    }
                }
            }
            state.readable = true;
            return state;
        }

        public BackupLoadResult Begin(JsonObject backup)
        {
            BackupLoadResult previous = Load();
            if (!previous.CanEnable) throw new IOException("现有备份未恢复或无法读取，已禁止覆盖。");
            string source = JsonHelper.Serialize(backup);
            BackupLoadResult state = Decode(source);
            if (!state.CanRestore) throw new InvalidDataException("新备份状态无效。");
            JsonHelper.WriteAtomic(LatestPath, source, previous.Source);
            return state;
        }

        public void Checkpoint(BackupLoadResult state)
        {
            if (!state.CanRestore) throw new InvalidOperationException("备份不可更新。");
            string next = JsonHelper.Serialize(state.Data);
            Decode(next);
            JsonHelper.WriteAtomic(LatestPath, next, state.Source);
            state.Source = next;
        }
    }
}
