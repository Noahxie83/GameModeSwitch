using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32;
using JsonObject = System.Collections.Generic.Dictionary<string, object>;

namespace GameModeSwitchApp
{
    internal sealed class ProxyValueInfo
    {
        public bool exists;
        public string kind;
        public object value;

        internal static object TypedValue(string kind, object value)
        {
            switch (kind)
            {
                case "DWord": return checked((int)JsonHelper.Integer(value));
                case "QWord": return JsonHelper.Integer(value);
                case "String":
                case "ExpandString":
                    JsonHelper.Require(value is string, kind);
                    return (string)value;
                case "MultiString":
                    IList strings = value as IList;
                    JsonHelper.Require(strings != null, kind);
                    string[] result = new string[strings.Count];
                    for (int i = 0; i < result.Length; i++)
                    {
                        JsonHelper.Require(strings[i] is string, kind);
                        result[i] = (string)strings[i];
                    }
                    return result;
                case "Binary":
                case "None":
                    if (value is byte[]) return value;
                    IList numbers = value as IList;
                    JsonHelper.Require(numbers != null, kind);
                    byte[] bytes = new byte[numbers.Count];
                    for (int i = 0; i < bytes.Length; i++)
                        bytes[i] = checked((byte)JsonHelper.Integer(numbers[i]));
                    return bytes;
                default: throw new InvalidDataException("不支持的注册表值类型 " + kind);
            }
        }

        public bool SameAs(ProxyValueInfo other)
        {
            return exists == other.exists && (!exists ||
                (kind == other.kind && JsonHelper.Serialize(value) == JsonHelper.Serialize(other.value)));
        }
    }

    internal sealed class ProxySnapshot
    {
        public bool readable;
        public readonly Dictionary<string, ProxyValueInfo> values = new Dictionary<string, ProxyValueInfo>();
        internal bool Enabled
        {
            get
            {
                ProxyValueInfo enabled = values["ProxyEnable"];
                return enabled.exists && JsonHelper.Integer(enabled.value) != 0;
            }
        }
        internal bool HasPac
        {
            get { return !string.IsNullOrWhiteSpace(values["AutoConfigURL"].value as string); }
        }

        public bool IsActive()
        {
            return readable && (Enabled || HasPac);
        }

        public string GetSummaryText()
        {
            if (!readable) return "无法读取";
            if (!Enabled) return HasPac ? "已配置自动脚本 (AutoConfigURL)" : "已关闭";
            string server = values["ProxyServer"].value as string;
            return "已开启" + (string.IsNullOrEmpty(server) ? "" : " " + server) + (HasPac ? " + 自动脚本" : "");
        }

        internal bool SameAs(ProxySnapshot other)
        {
            if (!readable || !other.readable) return false;
            foreach (string name in ProxyController.Names)
                if (!values[name].SameAs(other.values[name])) return false;
            return true;
        }

        internal static ProxySnapshot Parse(JsonObject before)
        {
            ProxySnapshot snapshot = new ProxySnapshot();
            snapshot.readable = JsonHelper.Required<bool>(before, "readable");
            JsonObject values = JsonHelper.Required<JsonObject>(before, "values");
            if (!snapshot.readable) return snapshot;
            foreach (string name in ProxyController.Names)
            {
                JsonObject saved = JsonHelper.Required<JsonObject>(values, name);
                ProxyValueInfo info = new ProxyValueInfo();
                info.exists = JsonHelper.Required<bool>(saved, "exists");
                info.kind = JsonHelper.Required<string>(saved, "kind");
                object raw = JsonHelper.Field(saved, "value");
                if (info.exists) info.value = ProxyValueInfo.TypedValue(info.kind, raw);
                else JsonHelper.Require(raw == null, name);
                snapshot.values.Add(name, info);
            }
            return snapshot;
        }
    }

    internal static class ProxyController
    {
        private const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Internet Settings";
        // Restore address and bypass settings before turning the proxy back on.
        internal static readonly string[] Names = { "ProxyServer", "ProxyOverride", "AutoConfigURL", "ProxyEnable" };

        private static ProxySnapshot Read(RegistryKey key)
        {
            ProxySnapshot snapshot = new ProxySnapshot();
            string[] present = key == null ? new string[0] : key.GetValueNames();
            foreach (string name in Names)
            {
                ProxyValueInfo info = new ProxyValueInfo();
                info.kind = name == "ProxyEnable" ? "DWord" : "String";
                foreach (string existing in present)
                {
                    if (!string.Equals(name, existing, StringComparison.OrdinalIgnoreCase)) continue;
                    info.exists = true;
                    info.kind = key.GetValueKind(name).ToString();
                    object raw = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                    info.value = ProxyValueInfo.TypedValue(info.kind, raw);
                    break;
                }
                snapshot.values.Add(name, info);
            }
            snapshot.readable = true;
            return snapshot;
        }

        public static ProxySnapshot Scan()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(KeyPath, false))
                {
                    ProxySnapshot snapshot = Read(key);
                    if (snapshot.values["ProxyEnable"].exists)
                        JsonHelper.Integer(snapshot.values["ProxyEnable"].value);
                    if (snapshot.values["AutoConfigURL"].exists)
                        JsonHelper.Require(snapshot.values["AutoConfigURL"].value is string, "AutoConfigURL");
                    return snapshot;
                }
            }
            catch (Exception) { return new ProxySnapshot(); }
        }

        public static void Disable(ProxySnapshot before, out bool attempted)
        {
            attempted = false;
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(KeyPath, true))
            {
                if (key == null || !before.SameAs(Read(key)))
                    throw new IOException("系统代理设置已更改，已停止切换。");
                attempted = true;
                if (before.Enabled) key.SetValue("ProxyEnable", 0, RegistryValueKind.DWord);
                if (before.HasPac) key.DeleteValue("AutoConfigURL", false);
                if (Read(key).IsActive()) throw new IOException("未能关闭系统代理。");
            }
        }

        public static void Restore(ProxySnapshot before)
        {
            if (!before.readable) throw new InvalidDataException("缺少原始代理设置。");
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(KeyPath))
            {
                if (key == null) throw new IOException("无法写入系统代理。");
                ProxySnapshot current = Read(key);
                foreach (string name in Names)
                {
                    ProxyValueInfo item = before.values[name];
                    if (item.SameAs(current.values[name])) continue;
                    if (!item.exists) key.DeleteValue(name, false);
                    else key.SetValue(name, item.value, (RegistryValueKind)Enum.Parse(typeof(RegistryValueKind), item.kind));
                }
                if (!before.SameAs(Read(key))) throw new IOException("系统代理恢复校验失败。");
            }
        }

        public static string Notify()
        {
            try
            {
                bool changed = NativeMethods.InternetSetOption(IntPtr.Zero, NativeMethods.INTERNET_OPTION_SETTINGS_CHANGED, IntPtr.Zero, 0);
                bool refreshed = NativeMethods.InternetSetOption(IntPtr.Zero, NativeMethods.INTERNET_OPTION_REFRESH, IntPtr.Zero, 0);
                return changed && refreshed ? "" : "Windows 未确认代理刷新通知。";
            }
            catch (Exception ex) { return ex.Message; }
        }
    }
}
