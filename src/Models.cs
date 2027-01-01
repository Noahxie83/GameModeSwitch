using System;
using System.Collections.Generic;

namespace GameModeSwitchApp
{
    internal class AppEntry
    {
        public string key;
        public string name;
        public string type;
        public string processName;
        public string exePathContains;
        public bool isCustom;
        public string[] aliases = new string[0];

        public AppEntry()
        {
            key = "";
            name = "";
            type = "proxy";
            processName = "";
            exePathContains = "";
            isCustom = false;
        }
    }

    internal class AutoConfig
    {
        public int version;
        public bool excludeSystemProxy;
        public int closeTimeoutSeconds;
        public List<string> excludedKeys;
        public List<string> includedServiceKeys;
        public List<AppEntry> customApps;

        public bool IsExcluded(string key)
        {
            foreach (string stored in excludedKeys)
                if (string.Equals(SafeCatalog.CanonicalKey(stored), SafeCatalog.CanonicalKey(key), StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        public void SetExcluded(string key, bool excluded)
        {
            key = SafeCatalog.CanonicalKey(key);
            excludedKeys.RemoveAll(delegate(string stored)
            {
                return string.Equals(SafeCatalog.CanonicalKey(stored), key, StringComparison.OrdinalIgnoreCase);
            });
            if (excluded) excludedKeys.Add(key);
        }

        public bool IsServiceIncluded(string key)
        {
            foreach (string stored in includedServiceKeys)
                if (string.Equals(stored, key, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        public void SetServiceIncluded(string key, bool included)
        {
            includedServiceKeys.RemoveAll(delegate(string stored)
            {
                return string.Equals(stored, key, StringComparison.OrdinalIgnoreCase);
            });
            if (included) includedServiceKeys.Add(key);
        }

        public AutoConfig()
        {
            version = 2;
            excludeSystemProxy = false;
            closeTimeoutSeconds = 8;
            excludedKeys = new List<string>();
            includedServiceKeys = new List<string>();
            customApps = new List<AppEntry>();
        }
    }

    internal class MatchedProcess
    {
        public string name;
        public string type;
        public string processName;
        public int pid;
        public long startTimeUtcTicks;
        public string executablePath;
        public bool hasMainWindow;

        public MatchedProcess()
        {
            name = "";
            type = "";
            processName = "";
            executablePath = "";
        }
    }

    internal class CandidateApp
    {
        public string displayName;
        public string processName;
        public string executablePath;

        public override string ToString()
        {
            return displayName;
        }
    }

    internal sealed class MatchedAppGroup
    {
        public readonly AppEntry Entry;
        public readonly bool Excluded;
        public readonly List<MatchedProcess> Processes = new List<MatchedProcess>();
        public int RunningCount { get { return Processes.Count; } }
        public int MainWindowCount { get; private set; }
        public int TrayOnlyCount { get { return RunningCount - MainWindowCount; } }
        public string ExecutablePath { get; private set; }

        internal MatchedAppGroup(AppEntry entry, bool excluded)
        {
            Entry = entry;
            Excluded = excluded;
            ExecutablePath = "";
        }

        internal void Add(MatchedProcess match)
        {
            Processes.Add(match);
            if (match.hasMainWindow) MainWindowCount++;
            if (ExecutablePath.Length == 0 || (match.hasMainWindow && MainWindowCount == 1))
                ExecutablePath = match.executablePath;
        }
    }

    internal sealed class ScanResult
    {
        public readonly List<MatchedAppGroup> Groups = new List<MatchedAppGroup>();
        public readonly List<MatchedProcess> Included = new List<MatchedProcess>();
        public readonly List<MatchedService> Services = new List<MatchedService>();
        public readonly List<MatchedService> IncludedServices = new List<MatchedService>();
        public ProxySnapshot Proxy;
        public bool ManageProxy;
        public int TimeoutSeconds;
        public bool DisableProxy { get { return ManageProxy && Proxy.IsActive(); } }
    }

    internal sealed class RestoreItem
    {
        public string Name;
        public string ExecutablePath;
        public string LastError;
    }

    internal sealed class BackupLoadResult
    {
        public bool exists;
        public bool readable;
        public bool restored;
        public string savedAt = "";
        public string Error = "";
        public bool RestoreProxy;
        public readonly List<RestoreItem> RemainingApps = new List<RestoreItem>();
        public readonly List<RestoreServiceItem> RemainingServices = new List<RestoreServiceItem>();
        public bool CanEnable { get { return !exists || (readable && restored); } }
        public bool CanRestore { get { return exists && readable && !restored; } }
        internal string Source;
        internal Dictionary<string, object> Data;
    }

    internal sealed class OperationResult
    {
        public bool Completed;
        public bool HasIssues;
        public string Message = "";
        public string ReportPath = "";
    }
}
