using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Xml;

namespace KeyKeyPreferences
{
    public sealed class PlistDocument
    {
        public Dictionary<string, string> Strings { get; private set; }
        public Dictionary<string, List<string>> Arrays { get; private set; }

        public PlistDocument()
        {
            Strings = new Dictionary<string, string>(StringComparer.Ordinal);
            Arrays = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        }

        public string GetString(string key, string defaultValue = "")
        {
            string val;
            return Strings.TryGetValue(key, out val) ? val : defaultValue;
        }

        public bool GetBool(string key, bool defaultValue = false)
        {
            string val;
            if (!Strings.TryGetValue(key, out val))
                return defaultValue;
            return string.Equals(val, "true", StringComparison.OrdinalIgnoreCase) || val == "1";
        }

        public int GetInt(string key, int defaultValue)
        {
            string val;
            int parsed;
            if (Strings.TryGetValue(key, out val) && int.TryParse(val, out parsed))
                return parsed;
            return defaultValue;
        }

        public void SetString(string key, string value)
        {
            Arrays.Remove(key);
            Strings[key] = value ?? string.Empty;
        }

        public void SetBool(string key, bool value)
        {
            SetString(key, value ? "true" : "false");
        }

        public List<string> GetArray(string key)
        {
            List<string> list;
            if (Arrays.TryGetValue(key, out list))
                return new List<string>(list);
            return new List<string>();
        }

        public void SetArray(string key, IEnumerable<string> values)
        {
            Strings.Remove(key);
            var clean = new List<string>();
            if (values != null)
            {
                foreach (var v in values)
                {
                    if (!string.IsNullOrWhiteSpace(v) && !clean.Contains(v))
                        clean.Add(v.Trim());
                }
            }
            Arrays[key] = clean;
        }
    }

    public sealed class CannedCategoryEntry
    {
        public string Name;
        public bool IsButtonList;
        public List<string> Items;
        public bool IsBuiltIn;
        public string DisplayPrefix;

        public CannedCategoryEntry(string name, bool isButtonList, IEnumerable<string> items = null)
        {
            Name = name ?? string.Empty;
            IsButtonList = isButtonList;
            Items = new List<string>();
            if (items != null)
            {
                foreach (string s in items)
                {
                    if (!string.IsNullOrEmpty(s))
                        Items.Add(s);
                }
            }
        }

        public override string ToString()
        {
            return string.IsNullOrEmpty(DisplayPrefix) ? Name : (DisplayPrefix + Name);
        }
    }

    public static class PlistStore
    {
        public const string VendorId = "com.keykeywin.KeyKey";
        public const string DefaultPrimaryInputMethod = "SmartCantonese";
        public const string ReloadEventName = @"Local\KeyKeyWinConfigReloadEvent";

        public static string ResolveUserConfigDir(string overrideDir = null)
        {
            if (!string.IsNullOrWhiteSpace(overrideDir))
            {
                Directory.CreateDirectory(overrideDir);
                return overrideDir;
            }
            string envDir = Environment.GetEnvironmentVariable("KEYKEYWIN_USER_DIR");
            if (!string.IsNullOrWhiteSpace(envDir))
            {
                Directory.CreateDirectory(envDir);
                return envDir;
            }
            string appData = WinFormsDpiHelper.ResolveCanonicalRoamingAppData();
            string dir = Path.Combine(appData, "KeyKey");
            Directory.CreateDirectory(dir);
            return dir;
        }

        public static string ResolveSystemDbPath()
        {
            string envData = Environment.GetEnvironmentVariable("KEYKEYWIN_DATA_DIR");
            if (!string.IsNullOrWhiteSpace(envData))
            {
                string klmCand = Path.Combine(envData, "Databases", "KeyKeyLexicon.klm");
                if (File.Exists(klmCand)) return klmCand;
                string dbCand = Path.Combine(envData, "Databases", "KeyKey.db");
                if (File.Exists(dbCand)) return dbCand;
            }
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            string[] probes = new[]
            {
                Path.Combine(exeDir, "Databases", "KeyKeyLexicon.klm"),
                Path.Combine(exeDir, "..", "Databases", "KeyKeyLexicon.klm"),
                Path.Combine(exeDir, "data", "KeyKeyLexicon.klm"),
                Path.Combine(exeDir, "..", "data", "KeyKeyLexicon.klm"),
                Path.Combine(exeDir, "Databases", "KeyKey.db"),
                Path.Combine(exeDir, "..", "Databases", "KeyKey.db"),
                Path.Combine(exeDir, "data", "KeyKey.db"),
                Path.Combine(exeDir, "..", "data", "KeyKey.db"),
            };
            foreach (string p in probes)
            {
                string full = Path.GetFullPath(p);
                if (File.Exists(full)) return full;
            }
            return Path.Combine(exeDir, "Databases", "KeyKeyLexicon.klm");
        }

        public static string PathForModule(string userDir, string moduleSuffix = null)
        {
            string fileName = string.IsNullOrEmpty(moduleSuffix)
                ? VendorId + ".plist"
                : VendorId + "." + moduleSuffix + ".plist";
            return Path.Combine(userDir, fileName);
        }

        public static PlistDocument Load(string path)
        {
            var doc = new PlistDocument();
            if (!File.Exists(path))
                return doc;

            try
            {
                var settings = new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Ignore,
                    XmlResolver = null,
                    IgnoreComments = true,
                    IgnoreWhitespace = true
                };
                var xmlDoc = new XmlDocument { XmlResolver = null };
                using (var reader = XmlReader.Create(path, settings))
                {
                    xmlDoc.Load(reader);
                }

                XmlNode dictNode = xmlDoc.SelectSingleNode("/plist/dict");
                if (dictNode != null)
                {
                    string currentKey = null;
                    foreach (XmlNode child in dictNode.ChildNodes)
                    {
                        if (child.NodeType != XmlNodeType.Element)
                            continue;

                        if (child.Name == "key")
                        {
                            currentKey = (child.InnerText ?? string.Empty).Trim();
                        }
                        else if (child.Name == "string" && !string.IsNullOrEmpty(currentKey))
                        {
                            doc.SetString(currentKey, child.InnerText ?? string.Empty);
                            currentKey = null;
                        }
                        else if (child.Name == "array" && !string.IsNullOrEmpty(currentKey))
                        {
                            var items = new List<string>();
                            foreach (XmlNode arrChild in child.ChildNodes)
                            {
                                if (arrChild.NodeType == XmlNodeType.Element && arrChild.Name == "string")
                                {
                                    items.Add(arrChild.InnerText ?? string.Empty);
                                }
                            }
                            doc.SetArray(currentKey, items);
                            currentKey = null;
                        }
                        else if (!string.IsNullOrEmpty(currentKey))
                        {
                            currentKey = null;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("[KeyKeyPreferences] Failed to parse plist '" + path + "': " + ex.Message);
            }
            return doc;
        }

        public static void SaveAtomic(string path, PlistDocument doc)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            string tmp = path + "." + Process.GetCurrentProcess().Id + "." + Environment.TickCount + ".tmp";
            try
            {
                var settings = new XmlWriterSettings
                {
                    Encoding = new UTF8Encoding(false),
                    Indent = true,
                    NewLineChars = "\n"
                };
                using (var writer = XmlWriter.Create(tmp, settings))
                {
                    writer.WriteStartDocument();
                    writer.WriteStartElement("plist");
                    writer.WriteAttributeString("version", "1.0");
                    writer.WriteStartElement("dict");

                    var keys = new List<string>(doc.Strings.Keys);
                    keys.AddRange(doc.Arrays.Keys);
                    keys.Sort(StringComparer.Ordinal);

                    foreach (string k in keys)
                    {
                        writer.WriteElementString("key", k);
                        if (doc.Arrays.ContainsKey(k))
                        {
                            writer.WriteStartElement("array");
                            foreach (string item in doc.Arrays[k])
                            {
                                writer.WriteElementString("string", item);
                            }
                            writer.WriteEndElement();
                        }
                        else
                        {
                            writer.WriteElementString("string", doc.Strings[k] ?? string.Empty);
                        }
                    }

                    writer.WriteEndElement(); // dict
                    writer.WriteEndElement(); // plist
                    writer.WriteEndDocument();
                }

                for (int attempt = 0; attempt <= 10; ++attempt)
                {
                    try
                    {
                        if (File.Exists(path))
                        {
                            File.Replace(tmp, path, null);
                        }
                        else
                        {
                            File.Move(tmp, path);
                        }
                        break;
                    }
                    catch (IOException)
                    {
                        if (attempt == 10)
                            throw;
                        Thread.Sleep(10);
                    }
                    catch (UnauthorizedAccessException)
                    {
                        if (attempt == 10)
                            throw;
                        Thread.Sleep(10);
                    }
                }
            }
            catch
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                throw;
            }
        }

        public static string PathForUserCannedMessages(string userDir)
        {
            return Path.Combine(userDir, "UserCannedMessages.plist");
        }

        public static List<CannedCategoryEntry> LoadUserCannedCategories(string userDir)
        {
            var result = new List<CannedCategoryEntry>();
            string path = PathForUserCannedMessages(userDir);
            if (!File.Exists(path))
                return result;

            try
            {
                var settings = new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Ignore,
                    XmlResolver = null,
                    IgnoreComments = true,
                    IgnoreWhitespace = true
                };
                var xmlDoc = new XmlDocument { XmlResolver = null };
                using (var reader = XmlReader.Create(path, settings))
                {
                    xmlDoc.Load(reader);
                }

                XmlNode rootDict = xmlDoc.SelectSingleNode("/plist/dict");
                if (rootDict == null)
                    return result;

                string curKey = null;
                foreach (XmlNode child in rootDict.ChildNodes)
                {
                    if (child.NodeType != XmlNodeType.Element)
                        continue;
                    if (child.Name == "key")
                    {
                        curKey = (child.InnerText ?? string.Empty).Trim();
                    }
                    else if (child.Name == "array" && curKey == "CannedMessages")
                    {
                        foreach (XmlNode catNode in child.ChildNodes)
                        {
                            if (catNode.NodeType != XmlNodeType.Element || catNode.Name != "dict")
                                continue;
                            string catName = string.Empty;
                            bool isBtn = false;
                            var items = new List<string>();
                            string fieldKey = null;
                            foreach (XmlNode f in catNode.ChildNodes)
                            {
                                if (f.NodeType != XmlNodeType.Element)
                                    continue;
                                if (f.Name == "key")
                                {
                                    fieldKey = (f.InnerText ?? string.Empty).Trim();
                                }
                                else if (f.Name == "string" && !string.IsNullOrEmpty(fieldKey))
                                {
                                    if (fieldKey == "Name")
                                        catName = f.InnerText ?? string.Empty;
                                    else if (fieldKey == "IsSymbolButtonList" || fieldKey == "IsButtonList")
                                        isBtn = string.Equals(f.InnerText, "true", StringComparison.OrdinalIgnoreCase);
                                    fieldKey = null;
                                }
                                else if (f.Name == "array" && (fieldKey == "Messages" || fieldKey == "Buttons"))
                                {
                                    foreach (XmlNode itemNode in f.ChildNodes)
                                    {
                                        if (itemNode.NodeType == XmlNodeType.Element && itemNode.Name == "string")
                                        {
                                            string val = itemNode.InnerText ?? string.Empty;
                                            if (!string.IsNullOrEmpty(val))
                                                items.Add(val);
                                        }
                                    }
                                    fieldKey = null;
                                }
                                else
                                {
                                    fieldKey = null;
                                }
                            }
                            if (!string.IsNullOrEmpty(catName))
                            {
                                result.Add(new CannedCategoryEntry(catName, isBtn, items));
                            }
                        }
                        curKey = null;
                    }
                    else
                    {
                        curKey = null;
                    }
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("[KeyKeyPreferences] Failed to parse UserCannedMessages.plist: " + ex.Message);
            }
            return result;
        }

        public static void SaveUserCannedCategoriesAtomic(string userDir, IList<CannedCategoryEntry> categories)
        {
            string path = PathForUserCannedMessages(userDir);
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            string tmp = path + "." + Process.GetCurrentProcess().Id + "." + Environment.TickCount + ".tmp";
            try
            {
                var settings = new XmlWriterSettings
                {
                    Encoding = new UTF8Encoding(false),
                    Indent = true,
                    NewLineChars = "\n"
                };
                using (var writer = XmlWriter.Create(tmp, settings))
                {
                    writer.WriteStartDocument();
                    writer.WriteStartElement("plist");
                    writer.WriteAttributeString("version", "1.0");
                    writer.WriteStartElement("dict");
                    writer.WriteElementString("key", "CannedMessages");
                    writer.WriteStartElement("array");

                    if (categories != null)
                    {
                        for (int i = 0; i < categories.Count; ++i)
                        {
                            CannedCategoryEntry cat = categories[i];
                            if (cat == null || cat.IsBuiltIn || string.IsNullOrWhiteSpace(cat.Name))
                                continue;
                            writer.WriteStartElement("dict");
                            writer.WriteElementString("key", "Name");
                            writer.WriteElementString("string", cat.Name.Trim());
                            writer.WriteElementString("key", "IsSymbolButtonList");
                            writer.WriteElementString("string", cat.IsButtonList ? "true" : "false");
                            writer.WriteElementString("key", "Messages");
                            writer.WriteStartElement("array");
                            if (cat.Items != null)
                            {
                                for (int j = 0; j < cat.Items.Count; ++j)
                                {
                                    if (!string.IsNullOrEmpty(cat.Items[j]))
                                        writer.WriteElementString("string", cat.Items[j]);
                                }
                            }
                            writer.WriteEndElement(); // Messages array
                            writer.WriteEndElement(); // category dict
                        }
                    }

                    writer.WriteEndElement(); // CannedMessages array
                    writer.WriteEndElement(); // root dict
                    writer.WriteEndElement(); // plist
                    writer.WriteEndDocument();
                }

                for (int attempt = 0; attempt <= 10; ++attempt)
                {
                    try
                    {
                        if (File.Exists(path))
                            File.Replace(tmp, path, null);
                        else
                            File.Move(tmp, path);
                        break;
                    }
                    catch (IOException)
                    {
                        if (attempt == 10)
                            throw;
                        Thread.Sleep(10);
                    }
                    catch (UnauthorizedAccessException)
                    {
                        if (attempt == 10)
                            throw;
                        Thread.Sleep(10);
                    }
                }
            }
            catch
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                throw;
            }
        }

        public static void SignalConfigReload()
        {
            try
            {
                using (var ev = new EventWaitHandle(false, EventResetMode.ManualReset, ReloadEventName))
                {
                    ev.Set();
                }
            }
            catch
            {
            }
        }
    }
}
