using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using JsonObject = System.Collections.Generic.Dictionary<string, object>;

namespace GameModeSwitchApp
{
    internal static class JsonHelper
    {
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        private static readonly Regex JsonString = new Regex(
            @"""(?>[^""\\\x00-\x1f]+|\\(?:[""\\/bfnrt]|u[0-9a-fA-F]{4}))*""");

        public static string Serialize(object data)
        {
            return new JavaScriptSerializer().Serialize(data);
        }

        public static JsonObject Parse(string source)
        {
            JsonObject data = new JavaScriptSerializer().DeserializeObject(source) as JsonObject;
            Require(data != null, "JSON");
            // The framework parser accepts non-JSON keys and silently keeps the last
            // duplicate. A second "restored" must never hide a pending backup.
            string shape = JsonString.Replace(source, "#");
            shape = Regex.Replace(shape, @"\b(true|false|null)\b|-?(0|[1-9][0-9]*)(\.[0-9]+)?([eE][+-]?([0-9]+))?", "_");
            Require(!Regex.IsMatch(shape, @"[^#_\s,:{}\[\]]|,\s*[\]}]|__"), "JSON");
            int fields = CountFields(data);
            Require(Regex.Matches(shape, @"#\s*:").Count == fields &&
                Regex.Matches(shape, ":").Count == fields, "JSON keys");
            return data;
        }

        private static int CountFields(object value)
        {
            int count = 0;
            JsonObject dict = value as JsonObject;
            if (dict != null)
            {
                count = dict.Count;
                foreach (object field in dict.Values) count += CountFields(field);
            }
            else if (value is IList)
                foreach (object item in (IList)value) count += CountFields(item);
            return count;
        }

        // Access denied, sharing violations and invalid encoding must never look like absence.
        public static string ReadOptional(string path)
        {
            try { return File.ReadAllText(path, Utf8); }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
        }

        public static void WriteText(string path, string content)
        {
            WriteAtomic(path, content, ReadOptional(path));
        }

        // With no prior file only Move is allowed. Re-check the exact revision after flushing.
        public static void WriteAtomic(string path, string content, string expected)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            bool created = false;
            try
            {
                byte[] bytes = Utf8.GetBytes(content);
                using (FileStream stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    created = true;
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                if (expected == null)
                    File.Move(temp, path);
                else
                {
                    if (!string.Equals(ReadOptional(path), expected, StringComparison.Ordinal))
                        throw new IOException("文件已更改，已中止写入。");
                    File.Replace(temp, path, null);
                }
                created = false;
            }
            catch (UnauthorizedAccessException ex)
            {
                throw new IOException("没有权限原子写入 " + path, ex);
            }
            catch (IOException ex)
            {
                throw new IOException("原子写入失败 " + path + " — " + ex.Message, ex);
            }
            finally
            {
                if (created)
                {
                    try { File.Delete(temp); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }

        public static void Require(bool valid, string key)
        {
            if (!valid) throw new InvalidDataException("数据格式无效或缺少字段 " + key);
        }

        public static object Field(JsonObject data, string key)
        {
            object value;
            Require(data.TryGetValue(key, out value), key);
            return value;
        }

        public static T Required<T>(JsonObject data, string key)
        {
            object value = Field(data, key);
            Require(value is T, key);
            return (T)value;
        }

        public static T Optional<T>(JsonObject data, string key, T fallback)
        {
            return data.ContainsKey(key) ? Required<T>(data, key) : fallback;
        }

        public static long Integer(object value)
        {
            if (value is int || value is long) return Convert.ToInt64(value);
            if (value is decimal && decimal.Truncate((decimal)value) == (decimal)value)
                return Convert.ToInt64(value);
            long number;
            if (long.TryParse(value as string, NumberStyles.Integer, CultureInfo.InvariantCulture, out number))
                return number;
            throw new InvalidDataException("需要整数。");
        }

        public static List<JsonObject> Objects(JsonObject data, string key)
        {
            List<JsonObject> items = new List<JsonObject>();
            foreach (object item in Required<IList>(data, key))
            {
                Require(item is JsonObject, key);
                items.Add((JsonObject)item);
            }
            return items;
        }
    }
}
