using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BepInEx.Logging;
using I2.Loc;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.SceneManagement;
using BF = Il2CppSystem.Reflection.BindingFlags;
using Object = UnityEngine.Object;

namespace CodeMiner
{
    /// <summary>
    /// Dumps every loaded ScriptableObject and the I2 localization table to BepInEx/DataMiner (for the save editor).
    /// Runs on F10, and 15 s after each scene load unless AutoDump is off.
    /// </summary>
    public class DataDumpBehaviour : MonoBehaviour
    {
        public DataDumpBehaviour(IntPtr ptr) : base(ptr) { }

        private float _dueAt = -1f;
        private string _lastScene = "";

        private void Update()
        {
            var scene = SceneManager.GetActiveScene().name ?? "";
            if (scene != _lastScene) { _lastScene = scene; _dueAt = Plugin.AutoDump.Value ? Time.realtimeSinceStartup + 15f : -1f; }
            if (Input.GetKeyDown(KeyCode.F10)) _dueAt = 0f;
            if (_dueAt >= 0f && Time.realtimeSinceStartup >= _dueAt)
            {
                _dueAt = -1f;
                try { Dumper.Run(scene); }
                catch (Exception e) { Plugin.Log.LogError("Dump failed: " + e); }
            }
        }
    }

    internal static class Dumper
    {
        private const BF Fields = BF.Instance | BF.Public | BF.NonPublic | BF.DeclaredOnly;

        internal static void Run(string scene)
        {
            var t0 = DateTime.Now;
            DumpI2();
            int n = DumpAssets(scene);
            Plugin.Log.LogInfo($"Dumped {n} assets for scene '{scene}' in {(DateTime.Now - t0).TotalSeconds:0.0}s.");
        }

        // ------------------------------------------------------------------ I2

        private static void DumpI2()
        {
            if (LocalizationManager.Sources == null || LocalizationManager.Sources.Count == 0) LocalizationManager.UpdateSources();
            var sb = new StringBuilder();
            sb.Append("{\"sources\":[");
            for (int s = 0; s < LocalizationManager.Sources.Count; s++)
            {
                var src = LocalizationManager.Sources[s];
                if (s > 0) sb.Append(',');
                sb.Append("{\"languages\":[");
                for (int i = 0; i < src.mLanguages.Count; i++)
                {
                    var l = src.mLanguages[i];
                    if (i > 0) sb.Append(',');
                    sb.Append("{\"name\":").Append(J(l.Name)).Append(",\"code\":").Append(J(l.Code)).Append('}');
                }
                sb.Append("],\"terms\":{");
                bool first = true;
                for (int i = 0; i < src.mTerms.Count; i++)
                {
                    var td = src.mTerms[i];
                    if (td == null) continue;
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append(J(td.Term)).Append(":[");
                    var langs = td.Languages;
                    for (int k = 0; langs != null && k < langs.Length; k++)
                    {
                        if (k > 0) sb.Append(',');
                        sb.Append(J(langs[k]));
                    }
                    sb.Append(']');
                }
                sb.Append("}}");
            }
            sb.Append("]}");
            File.WriteAllText(Path.Combine(Plugin.DumpDir, "i2.json"), sb.ToString());
        }

        // ------------------------------------------------------------------ assets

        private static int DumpAssets(string scene)
        {
            var all = Resources.FindObjectsOfTypeAll(Il2CppType.Of<ScriptableObject>());
            var sb = new StringBuilder();
            sb.Append('[');
            int n = 0;
            foreach (var o in all)
            {
                if (o == null) continue;
                string? entry = null;
                try { entry = DumpObject(o); }
                catch (Exception e) { entry = "{\"err\":" + J(e.Message) + ",\"name\":" + J(SafeName(o)) + "}"; }
                if (entry == null) continue;
                if (n++ > 0) sb.Append(",\n");
                sb.Append(entry);
            }
            sb.Append(']');
            var safe = string.IsNullOrEmpty(scene) ? "none" : scene;
            File.WriteAllText(Path.Combine(Plugin.DumpDir, $"assets_{safe}.json"), sb.ToString());
            return n;
        }

        private static string SafeName(Object o) { try { return o.name; } catch { return "?"; } }

        private static string DumpObject(Object o)
        {
            var type = o.GetIl2CppType();
            var sb = new StringBuilder();
            sb.Append("{\"cls\":").Append(J(type.Name)).Append(",\"ns\":").Append(J(type.Namespace))
              .Append(",\"name\":").Append(J(o.name)).Append(",\"id\":").Append(o.GetInstanceID());
            var guid = GuidOf(o);
            if (guid != null) sb.Append(",\"guid\":").Append(J(guid));
            sb.Append(",\"f\":{");
            bool first = true;
            for (var t = type; t != null && t.FullName != "UnityEngine.ScriptableObject" && t.FullName != "UnityEngine.Object"; t = t.BaseType)
            {
                foreach (var f in t.GetFields(Fields))
                {
                    if (f.IsStatic || f.IsLiteral) continue;
                    string? v = null;
                    try { v = FieldValue(f.FieldType, f.GetValue(o), 0); } catch { }
                    if (v == null) continue;
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append(J(f.Name)).Append(':').Append(v);
                }
            }
            sb.Append('}');
            sb.Append('}');
            return sb.ToString();
        }

        /// <summary>Guid property (IGuidable / DatabaseElement / ElementAddressable) via reflection.</summary>
        private static string? GuidOf(Il2CppSystem.Object o)
        {
            try
            {
                var p = o.GetIl2CppType().GetProperty("Guid", BF.Instance | BF.Public);
                if (p == null) return null;
                var v = p.GetValue(o, null);
                return v?.ToString();
            }
            catch { return null; }
        }

        private static string? FieldValue(Il2CppSystem.Type ft, Il2CppSystem.Object? v, int depth)
        {
            if (v == null) return null;
            var fn = ft.FullName ?? "";
            if (fn == "I2.Loc.LocalizedString")
            {
                var term = ft.GetField("mTerm", BF.Instance | BF.Public | BF.NonPublic)?.GetValue(v)?.ToString();
                return string.IsNullOrEmpty(term) ? null : "{\"term\":" + J(term) + "}";
            }
            if (fn == "System.String") return J(v.ToString());
            if (ft.IsEnum) return "{\"enum\":" + J(v.ToString()) + ",\"v\":" + J(EnumInt(v)) + "}";
            if (ft.IsPrimitive) return J(v.ToString());
            if (Il2CppType.Of<Object>().IsAssignableFrom(ft))
            {
                var uo = v.TryCast<Object>();
                if (uo == null) return null;
                var g = GuidOf(uo);
                return "{\"ref\":" + J(uo.name) + ",\"cls\":" + J(uo.GetIl2CppType().Name) + (g != null ? ",\"guid\":" + J(g) : "") + "}";
            }
            if (depth > 0) return null;
            // dictionaries (database Entries): key -> element
            var dict = v.TryCast<Il2CppSystem.Collections.IDictionary>();
            if (dict != null)
            {
                var sb = new StringBuilder("{\"dict\":[");
                var e = dict.GetEnumerator();
                var it = e.Cast<Il2CppSystem.Collections.IEnumerator>();
                int n = 0;
                while (it.MoveNext() && n < 5000)
                {
                    if (n++ > 0) sb.Append(',');
                    var k = e.Key;
                    var val = e.Value;
                    sb.Append("[").Append(J(k?.ToString())).Append(',');
                    var vs = val == null ? null : FieldValue(val.GetIl2CppType(), val, depth + 1);
                    sb.Append(vs ?? "null").Append(']');
                }
                return sb.Append("]}").ToString();
            }
            // lists / arrays
            var list = v.TryCast<Il2CppSystem.Collections.IList>();
            if (list != null)
            {
                var sb = new StringBuilder("[");
                int n = 0;
                int count = v.Cast<Il2CppSystem.Collections.ICollection>().Count;
                for (int i = 0; i < count && i < 500; i++)
                {
                    var item = list[i];
                    var s = item == null ? "null" : FieldValue(item.GetIl2CppType(), item, depth + 1) ?? "null";
                    if (n++ > 0) sb.Append(',');
                    sb.Append(s);
                }
                return sb.Append(']').ToString();
            }
            return null;
        }

        private static string EnumInt(Il2CppSystem.Object v)
        {
            try { return Il2CppSystem.Convert.ToInt64(v).ToString(); } catch { return ""; }
        }

        private static string J(string? s)
        {
            if (s == null) return "null";
            var sb = new StringBuilder(s.Length + 2);
            sb.Append('"');
            foreach (var c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.Append('"').ToString();
        }
    }
}
