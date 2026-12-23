using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using UnityEngine;

namespace CodeMiner
{
    /// <summary>
    /// IMGUI window. Lists are virtualized (only visible rows are drawn) so 50k types stay smooth.
    /// Anything that changes what is drawn is queued and applied on the next Layout event, so the
    /// Layout and Repaint passes always see the same controls.
    /// </summary>
    internal sealed class MinerUi
    {
        private const float RowH = 18f, LineH = 16f;

        private bool _show;
        private Rect _win = new(40, 40, 1280, 760);
        private bool _resizing;
        private GUI.WindowFunction? _winFn;
        private readonly List<Action> _pending = new();

        // left pane
        private string _query = "", _appliedQuery = "";
        private bool _searchMembers, _gameOnly = true, _appliedMembers, _appliedGameOnly = true;
        private readonly HashSet<string> _expanded = new();
        private readonly List<Row> _rows = new();
        private bool _rowsDirty = true;
        private Vector2 _leftScroll, _codeScroll;

        // member search job
        private int _memberScanIndex = -1;
        private string _memberNeedle = "";

        // selection
        private TypeInfo? _selected;
        private string[] _lines = Array.Empty<string>();
        private readonly List<(TypeInfo? Type, IntPtr Method)> _history = new();
        private IntPtr[] _lineMethods = Array.Empty<IntPtr>();
        private List<AsmLine>? _asm;          // non-null = disassembly view
        private string _asmTitle = "";
        private IntPtr _asmMethod;
        private GUIStyle? _link;

        // export job
        private IEnumerator<string>? _export;
        private string _status = "";

        // styles
        private GUIStyle? _row, _rowSel, _code, _comment, _dim, _title;

        private struct Row
        {
            public int Depth;
            public string Label;
            public string Key;
            public TypeInfo? Type;
            public bool HasChildren, Expanded;
        }

        private static string OutDir => Path.Combine(Paths.BepInExRootPath, "CodeMiner");

        // ================================================================ frame

        public void Tick()
        {
            if (_export != null)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    while (sw.ElapsedMilliseconds < 12)
                    {
                        if (!_export.MoveNext()) { _export = null; break; }
                        _status = _export.Current;
                    }
                }
                catch (Exception ex) { _status = "Export failed: " + ex.Message; Plugin.Log.LogError(ex); _export = null; }
            }

            if (_memberScanIndex >= 0)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var all = Meta.AllTypes;
                while (_memberScanIndex < all.Count && sw.ElapsedMilliseconds < 10)
                {
                    var t = all[_memberScanIndex++];
                    if (_appliedGameOnly && !IsGame(t)) continue;
                    foreach (var m in Meta.GetMembers(t))
                        if (m.IndexOf(_memberNeedle, StringComparison.OrdinalIgnoreCase) >= 0)
                            _pending.Add(() => _rows.Add(new Row { Label = $"{t.FullName}  ::  {m}", Key = "", Type = t }));
                }
                if (_memberScanIndex >= all.Count) _memberScanIndex = -1;
            }
        }

        public void OnGUI()
        {
            var e = Event.current;
            if (e.type == EventType.KeyDown && e.keyCode == Plugin.Hotkey.Value)
            {
                _show = !_show;
                e.Use();
                if (_show && Meta.AllTypes.Count == 0)
                {
                    try { Meta.Build(); _status = $"{Meta.AllTypes.Count:N0} types in {Meta.Assemblies.Count} assemblies."; }
                    catch (Exception ex) { _status = "Indexing failed: " + ex.Message; Plugin.Log.LogError(ex); }
                }
                return;
            }
            if (!_show) return;

            if (e.type == EventType.Layout)
            {
                foreach (var a in _pending) a();
                _pending.Clear();
                if (_rowsDirty) { RebuildRows(); _rowsDirty = false; }
            }

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            EnsureStyles();
            _winFn ??= (GUI.WindowFunction)(Action<int>)DrawWindow;
            _win = GUI.Window(0x434D /* "CM" */, _win, _winFn, "Code Miner");
        }

        // ================================================================ window

        private void DrawWindow(int id)
        {
            float w = _win.width, h = _win.height;
            float leftW = Mathf.Clamp(w * 0.34f, 260f, 520f);
            float bodyH = h - 96f;

            // ---- top bar
            GUILayout.BeginHorizontal();
            GUILayout.Label("Search:", GUILayout.Width(52));
            var q = GUILayout.TextField(_query, GUILayout.Width(leftW - 60));
            bool members = GUILayout.Toggle(_searchMembers, " Members", GUILayout.Width(84));
            bool gameOnly = GUILayout.Toggle(_gameOnly, " Game code only", GUILayout.Width(124));
            bool shortNames = GUILayout.Toggle(Meta.ShortNames, " Short type names", GUILayout.Width(134));
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Close", GUILayout.Width(60))) _show = false;
            GUILayout.EndHorizontal();

            if (q != _query || members != _searchMembers || gameOnly != _gameOnly)
            {
                _query = q; _searchMembers = members; _gameOnly = gameOnly;
                _pending.Add(ApplySearch);
            }
            if (shortNames != Meta.ShortNames)
                _pending.Add(() => { Meta.ShortNames = shortNames; Meta.ClearCache(); if (_selected != null) _lines = Meta.GetLines(_selected); });

            GUILayout.BeginHorizontal();

            // ---- left: tree or search results
            GUILayout.BeginVertical(GUILayout.Width(leftW));
            DrawRows(leftW, bodyH);
            GUILayout.EndVertical();

            // ---- right: code
            GUILayout.BeginVertical();
            DrawCodeHeader();
            DrawCode(bodyH - 44f);
            GUILayout.EndVertical();

            GUILayout.EndHorizontal();

            // ---- status
            GUILayout.BeginHorizontal();
            string scan = _memberScanIndex >= 0 ? $"  Scanning members… {_memberScanIndex * 100 / Math.Max(1, Meta.AllTypes.Count)}%" : "";
            GUILayout.Label(_status + scan, _dim);
            GUILayout.FlexibleSpace();
            GUILayout.Label($"Hotkey: {Plugin.Hotkey.Value}   Files: BepInEx/CodeMiner", _dim);
            GUILayout.Space(18);
            GUILayout.EndHorizontal();

            HandleResize();
            GUI.DragWindow(new Rect(0, 0, w, 20));
        }

        private void HandleResize()
        {
            var r = new Rect(_win.width - 16, _win.height - 16, 16, 16);
            GUI.Box(r, "");
            var e = Event.current;
            if (e.type == EventType.MouseDown && r.Contains(e.mousePosition)) { _resizing = true; e.Use(); }
            else if (_resizing && e.type == EventType.MouseDrag)
            {
                _win.width = Mathf.Max(820, e.mousePosition.x + 8);
                _win.height = Mathf.Max(420, e.mousePosition.y + 8);
                e.Use();
            }
            else if (e.type == EventType.MouseUp) _resizing = false;
        }

        // ================================================================ left pane

        private void DrawRows(float width, float height)
        {
            _leftScroll = GUILayout.BeginScrollView(_leftScroll, GUILayout.Width(width), GUILayout.Height(height));
            int count = _rows.Count;
            int first = Mathf.Clamp((int)(_leftScroll.y / RowH) - 1, 0, Math.Max(0, count - 1));
            int last = Math.Min(count, first + (int)(height / RowH) + 3);
            GUILayout.Space(first * RowH);
            for (int i = first; i < last; i++)
            {
                var r = _rows[i];
                GUILayout.BeginHorizontal(GUILayout.Height(RowH));
                GUILayout.Space(r.Depth * 14f);
                string arrow = r.HasChildren ? (r.Expanded ? "-" : "+") : " ";
                var style = r.Type != null && r.Type == _selected ? _rowSel! : _row!;
                if (GUILayout.Button(arrow, _row, GUILayout.Width(14), GUILayout.Height(RowH)) && r.HasChildren)
                    Toggle(r.Key);
                if (GUILayout.Button(r.Label, style, GUILayout.Height(RowH)))
                {
                    if (r.Type != null) { var t = r.Type; _pending.Add(() => Select(t)); }
                    else if (r.HasChildren) Toggle(r.Key);
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.Space(Math.Max(0, count - last) * RowH);
            if (count == 0) GUILayout.Label(_query.Length > 0 ? "No matches." : "Nothing indexed.", _dim);
            GUILayout.EndScrollView();
        }

        private void Toggle(string key)
        {
            _pending.Add(() =>
            {
                if (!_expanded.Remove(key)) _expanded.Add(key);
                _rowsDirty = true;
            });
        }

        private static bool IsGame(TypeInfo t) => t.Assembly == "AnimalShelter.dll" || t.Assembly == "Assembly-CSharp.dll";

        private void ApplySearch()
        {
            _appliedQuery = _query.Trim();
            _appliedMembers = _searchMembers;
            _appliedGameOnly = _gameOnly;
            _memberScanIndex = -1;
            _leftScroll = Vector2.zero;
            _rowsDirty = true;
        }

        private void RebuildRows()
        {
            _rows.Clear();
            if (_appliedQuery.Length > 0)
            {
                // Type-name matches (exact name first), then members (scanned over several frames).
                var hits = Meta.AllTypes
                    .Where(t => (!_appliedGameOnly || IsGame(t)) && t.FullName.IndexOf(_appliedQuery, StringComparison.OrdinalIgnoreCase) >= 0)
                    .OrderBy(t => string.Equals(t.Name, _appliedQuery, StringComparison.OrdinalIgnoreCase) ? 0 : t.Name.StartsWith(_appliedQuery, StringComparison.OrdinalIgnoreCase) ? 1 : 2)
                    .ThenBy(t => t.FullName.Length)
                    .Take(5000);
                foreach (var t in hits)
                    _rows.Add(new Row { Label = $"{t.FullName}   [{t.Kind}, {t.Assembly}]", Type = t, Key = "" });
                if (_appliedMembers && _appliedQuery.Length >= 2)
                {
                    _memberNeedle = _appliedQuery;
                    _memberScanIndex = 0;
                }
                return;
            }

            foreach (var a in Meta.Assemblies)
            {
                if (_appliedGameOnly && a.Name != "AnimalShelter.dll" && a.Name != "Assembly-CSharp.dll") continue;
                string ak = "a:" + a.Name;
                bool aOpen = _expanded.Contains(ak);
                _rows.Add(new Row { Depth = 0, Label = $"{a.Name}  ({a.All.Count})", Key = ak, HasChildren = true, Expanded = aOpen });
                if (!aOpen) continue;
                foreach (var ns in a.Namespaces)
                {
                    string nk = "n:" + a.Name + "|" + ns.Key;
                    bool nOpen = _expanded.Contains(nk);
                    _rows.Add(new Row { Depth = 1, Label = $"{(ns.Key.Length > 0 ? ns.Key : "(global)")}  ({ns.Value.Count})", Key = nk, HasChildren = true, Expanded = nOpen });
                    if (!nOpen) continue;
                    foreach (var t in ns.Value) AddTypeRow(t, 2);
                }
            }
        }

        private void AddTypeRow(TypeInfo t, int depth)
        {
            string tk = "t:" + (long)t.Klass;
            bool open = _expanded.Contains(tk);
            _rows.Add(new Row { Depth = depth, Label = $"{t.Name}   ({t.Kind})", Key = tk, Type = t, HasChildren = t.Nested.Count > 0, Expanded = open });
            if (open) foreach (var n in t.Nested) AddTypeRow(n, depth + 1);
        }

        // ================================================================ right pane

        private void Remember()
        {
            if (_selected == null) return;
            _history.Add((_selected, _asm != null ? _asmMethod : IntPtr.Zero));
            if (_history.Count > 50) _history.RemoveAt(0);
        }

        private void Select(TypeInfo t, bool remember = true)
        {
            if (remember && (_selected != t || _asm != null)) Remember();
            _selected = t;
            _asm = null;
            try { _lines = Meta.GetLines(t); _lineMethods = Meta.GetLineMethods(t); }
            catch (Exception ex) { _lines = new[] { "// Failed to read type: " + ex.Message }; _lineMethods = new IntPtr[1]; Plugin.Log.LogError(ex); }
            _codeScroll = Vector2.zero;
        }

        private void OpenAsm(IntPtr method, bool remember = true)
        {
            if (remember) Remember();
            try
            {
                if (Disasm.ByInfo(method) == null) _status = "Building address map…";
                _asm = Disasm.Disassemble(method, out _asmTitle);
                _asmMethod = method;
                var owner = Disasm.ByInfo(method)?.Type;
                if (owner != null && owner != _selected) { _selected = owner; _lines = Meta.GetLines(owner); _lineMethods = Meta.GetLineMethods(owner); }
                _status = "Disassembled " + _asmTitle;
            }
            catch (Exception ex) { _asm = new List<AsmLine> { new AsmLine { Text = "; disassembly failed: " + ex.Message } }; Plugin.Log.LogError(ex); }
            _codeScroll = Vector2.zero;
        }

        private void DrawCodeHeader()
        {
            GUILayout.BeginHorizontal();
            GUI.enabled = _history.Count > 0;
            if (GUILayout.Button("< Back", GUILayout.Width(60)))
            {
                var prev = _history[^1];
                _pending.Add(() =>
                {
                    _history.RemoveAt(_history.Count - 1);
                    if (prev.Type != null) Select(prev.Type, false);
                    if (prev.Method != IntPtr.Zero) OpenAsm(prev.Method, false);
                });
            }
            GUI.enabled = _selected != null;
            if (GUILayout.Button("Show in tree", GUILayout.Width(96)) && _selected != null) { var t = _selected; _pending.Add(() => Reveal(t)); }
            if (GUILayout.Button("Copy", GUILayout.Width(52)) && _selected != null)
            {
                GUIUtility.systemCopyBuffer = _asm != null ? string.Join("\n", _asm.Select(a => a.Text)) : string.Join("\n", _lines);
                _status = $"Copied {(_asm != null ? _asmTitle : _selected.FullName)} to clipboard.";
            }
            GUILayout.Space(10);
            if (_asm != null)
            {
                if (GUILayout.Button("Save asm", GUILayout.Width(84))) StartExport(ExportAsm());
            }
            else if (GUILayout.Button("Save class", GUILayout.Width(84)) && _selected != null) StartExport(ExportClass(_selected));
            if (GUILayout.Button("Save namespace", GUILayout.Width(110)) && _selected != null) StartExport(ExportNamespace(_selected));
            if (GUILayout.Button("Save assembly", GUILayout.Width(104)) && _selected != null) StartExport(ExportAssembly(_selected.Assembly));
            GUI.enabled = true;
            GUI.enabled = _export == null;
            if (GUILayout.Button(_gameOnly ? "Save all game code" : "Save everything", GUILayout.Width(136))) StartExport(ExportAll(_gameOnly));
            GUI.enabled = true;
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            // title + parent chain (clickable)
            GUILayout.BeginHorizontal();
            if (_selected == null) GUILayout.Label("Pick a type on the left.", _title);
            else
            {
                if (_asm != null)
                {
                    GUILayout.Label(_asmTitle, _title);
                    if (GUILayout.Button("Back to class", GUILayout.ExpandWidth(false))) { var sel = _selected; _pending.Add(() => Select(sel)); }
                    GUILayout.FlexibleSpace();
                    GUILayout.EndHorizontal();
                    return;
                }
                GUILayout.Label(_selected.FullName, _title);
                var p = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_parent(_selected.Klass);
                int guard = 0;
                while (p != IntPtr.Zero && guard++ < 12)
                {
                    var pt = Meta.Find(p);
                    if (pt == null) break;
                    if (GUILayout.Button("→ " + pt.Name, GUILayout.ExpandWidth(false))) { var sel = pt; _pending.Add(() => Select(sel)); }
                    p = Il2CppInterop.Runtime.IL2CPP.il2cpp_class_get_parent(p);
                }
                if (_selected.Declaring != null && GUILayout.Button("↑ " + _selected.Declaring.Name, GUILayout.ExpandWidth(false)))
                { var d = _selected.Declaring; _pending.Add(() => Select(d)); }
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
        }

        private void DrawCode(float height)
        {
            _codeScroll = GUILayout.BeginScrollView(_codeScroll, GUILayout.Height(height));
            if (_asm != null) { DrawAsm(height); GUILayout.EndScrollView(); return; }
            int count = _lines.Length;
            int first = Mathf.Clamp((int)(_codeScroll.y / LineH) - 1, 0, Math.Max(0, count - 1));
            int last = Math.Min(count, first + (int)(height / LineH) + 3);
            GUILayout.Space(first * LineH);
            for (int i = first; i < last; i++)
            {
                var l = _lines[i];
                bool comment = l.TrimStart().StartsWith("//");
                var m = i < _lineMethods.Length ? _lineMethods[i] : IntPtr.Zero;
                if (m != IntPtr.Zero)
                {
                    GUILayout.BeginHorizontal(GUILayout.Height(LineH));
                    if (GUILayout.Button("asm", _link, GUILayout.Width(34), GUILayout.Height(LineH))) _pending.Add(() => OpenAsm(m));
                    GUILayout.Label(l.TrimStart('\t'), _comment, GUILayout.Height(LineH));
                    GUILayout.EndHorizontal();
                }
                else GUILayout.Label(l.Replace("\t", "    "), comment ? _comment : _code, GUILayout.Height(LineH));
            }
            GUILayout.Space(Math.Max(0, count - last) * LineH);
            GUILayout.EndScrollView();
        }

        private void DrawAsm(float height)
        {
            var a = _asm!;
            int count = a.Count;
            int first = Mathf.Clamp((int)(_codeScroll.y / LineH) - 1, 0, Math.Max(0, count - 1));
            int last = Math.Min(count, first + (int)(height / LineH) + 3);
            GUILayout.Space(first * LineH);
            for (int i = first; i < last; i++)
            {
                var l = a[i];
                if (l.Jump != IntPtr.Zero)
                {
                    if (GUILayout.Button(l.Text, _link, GUILayout.Height(LineH))) { var j = l.Jump; _pending.Add(() => OpenAsm(j)); }
                }
                else GUILayout.Label(l.Text, l.Text.StartsWith(";") ? _comment : _code, GUILayout.Height(LineH));
            }
            GUILayout.Space(Math.Max(0, count - last) * LineH);
        }

        private IEnumerable<string> ExportAsm()
        {
            var path = Path.Combine(OutDir, Safe(_asmTitle) + ".asm");
            File.WriteAllLines(path, _asm!.Select(x => x.Text));
            yield return "Saved " + path;
        }

        private void Reveal(TypeInfo t)
        {
            _query = ""; _appliedQuery = ""; _memberScanIndex = -1;
            if (!IsGame(t)) { _gameOnly = false; _appliedGameOnly = false; }
            var root = t;
            while (root.Declaring != null) { root = root.Declaring; _expanded.Add("t:" + (long)root.Klass); }
            _expanded.Add("a:" + t.Assembly);
            _expanded.Add("n:" + t.Assembly + "|" + root.Namespace);
            RebuildRows();
            _rowsDirty = false;
            int idx = _rows.FindIndex(r => r.Type == t);
            if (idx >= 0) _leftScroll.y = Math.Max(0, idx * RowH - 120);
        }

        // ================================================================ export

        private void StartExport(IEnumerable<string> job)
        {
            if (_export != null) { _status = "An export is already running."; return; }
            Directory.CreateDirectory(OutDir);
            _export = job.GetEnumerator();
        }

        private static string Safe(string s)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s.Replace('<', '_').Replace('>', '_').Replace('`', '_');
        }

        private static void WriteType(StreamWriter w, TypeInfo t)
        {
            foreach (var l in Meta.GetLines(t)) w.WriteLine(l);
            w.WriteLine();
            foreach (var n in t.Nested) WriteType(w, n);
        }

        private IEnumerable<string> ExportClass(TypeInfo t)
        {
            var path = Path.Combine(OutDir, Safe(t.FullName) + ".cs");
            using (var w = new StreamWriter(path)) WriteType(w, t);
            yield return "Saved " + path;
        }

        private IEnumerable<string> ExportNamespace(TypeInfo t)
        {
            var root = t; while (root.Declaring != null) root = root.Declaring;
            var asm = Meta.Assemblies.First(a => a.Name == t.Assembly);
            var list = asm.Namespaces[root.Namespace];
            var path = Path.Combine(OutDir, Safe(Path.GetFileNameWithoutExtension(t.Assembly) + "." + (root.Namespace.Length > 0 ? root.Namespace : "global")) + ".cs");
            using var w = new StreamWriter(path);
            int i = 0;
            foreach (var x in list)
            {
                WriteType(w, x);
                if (++i % 50 == 0) yield return $"Saving namespace… {i}/{list.Count}";
            }
            w.Flush();
            yield return $"Saved {list.Count} types to {path}";
        }

        private IEnumerable<string> ExportAssembly(string asmName, string? dir = null)
        {
            var asm = Meta.Assemblies.First(a => a.Name == asmName);
            var path = Path.Combine(dir ?? OutDir, Safe(Path.GetFileNameWithoutExtension(asmName)) + ".cs");
            using var w = new StreamWriter(path);
            int i = 0;
            foreach (var ns in asm.Namespaces)
            {
                w.WriteLine($"// ================= Namespace: {(ns.Key.Length > 0 ? ns.Key : "(global)")}");
                w.WriteLine();
                foreach (var x in ns.Value)
                {
                    WriteType(w, x);
                    if (++i % 50 == 0) yield return $"Saving {asmName}… {i}/{asm.All.Count}";
                }
            }
            w.Flush();
            yield return $"Saved {asmName} ({asm.All.Count} types) to {path}";
        }

        private IEnumerable<string> ExportAll(bool gameOnly)
        {
            var dir = Path.Combine(OutDir, "dump_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
            Directory.CreateDirectory(dir);
            var asms = Meta.Assemblies.Where(a => !gameOnly || a.Name == "AnimalShelter.dll" || a.Name == "Assembly-CSharp.dll").ToList();
            string last = "";
            foreach (var a in asms)
                foreach (var s in ExportAssembly(a.Name, dir)) { last = s; yield return s; }
            yield return $"Saved {asms.Count} assemblies to {dir}";
        }

        // ================================================================ styles

        private void EnsureStyles()
        {
            if (_row != null) return;
            _row = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleLeft, fontSize = 12, margin = new RectOffset(0, 0, 0, 0), padding = new RectOffset(2, 2, 0, 0), wordWrap = false, fixedHeight = RowH };
            _row.hover.textColor = new Color(1f, 0.85f, 0.4f);
            _rowSel = new GUIStyle(_row);
            _rowSel.normal.textColor = new Color(0.45f, 0.8f, 1f);
            _rowSel.hover.textColor = new Color(0.45f, 0.8f, 1f);

            Font? mono = null;
            try { mono = Font.CreateDynamicFontFromOSFont(new[] { "Consolas", "DejaVu Sans Mono", "Liberation Mono", "Courier New" }, 13); }
            catch { /* default font */ }
            _code = new GUIStyle(GUI.skin.label) { fontSize = 13, wordWrap = false, margin = new RectOffset(0, 0, 0, 0), padding = new RectOffset(4, 4, 0, 0), fixedHeight = LineH };
            if (mono != null) _code.font = mono;
            _code.normal.textColor = new Color(0.86f, 0.86f, 0.86f);
            _comment = new GUIStyle(_code);
            _comment.normal.textColor = new Color(0.42f, 0.66f, 0.35f);
            _link = new GUIStyle(_code) { alignment = TextAnchor.MiddleLeft };
            _link.normal.textColor = new Color(0.45f, 0.75f, 1f);
            _link.hover.textColor = new Color(1f, 0.85f, 0.4f);
            _dim = new GUIStyle(GUI.skin.label) { fontSize = 11 };
            _dim.normal.textColor = new Color(0.65f, 0.65f, 0.65f);
            _title = new GUIStyle(GUI.skin.label) { fontSize = 14, fontStyle = FontStyle.Bold };
            _title.normal.textColor = new Color(1f, 0.85f, 0.45f);
        }
    }
}
