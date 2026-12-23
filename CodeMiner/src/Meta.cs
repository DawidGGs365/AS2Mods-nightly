using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Il2CppInterop.Runtime;

namespace CodeMiner
{
    internal sealed class TypeInfo
    {
        public IntPtr Klass;
        public string Assembly = "";
        public string Namespace = "";
        public string Name = "";
        public string DisplayName = "";   // Outer.Inner for nested types
        public string Kind = "class";
        public TypeInfo? Declaring;
        public readonly List<TypeInfo> Nested = new();
        public string FullName => Namespace.Length > 0 ? Namespace + "." + DisplayName : DisplayName;

        public string[]? Lines;           // generated code, cached
        public IntPtr[]? LineMethods;     // MethodInfo* for the RVA comment line of each method, else zero
        public string[]? Members;         // member names for member search, cached
    }

    internal sealed class AssemblyInfo
    {
        public string Name = "";
        public readonly SortedDictionary<string, List<TypeInfo>> Namespaces = new(StringComparer.Ordinal);
        public readonly List<TypeInfo> All = new();
    }

    /// <summary>
    /// Reads the IL2CPP runtime metadata (same calls as runtime dumpers like Zygisk-Il2CppDumper):
    /// images -> classes -> fields / properties / methods. Method RVAs = methodPointer - GameAssembly base,
    /// so they match Il2CppDumper's dump.cs and a disassembly of GameAssembly.dll.
    /// Nothing here runs game code: no class constructors, no getters. Const values come from metadata.
    /// </summary>
    internal static unsafe class Meta
    {
        public static readonly List<AssemblyInfo> Assemblies = new();
        public static readonly List<TypeInfo> AllTypes = new();
        private static readonly Dictionary<IntPtr, TypeInfo> ByKlass = new();
        public static TypeInfo? Find(IntPtr klass) => ByKlass.TryGetValue(klass, out var t) ? t : null;

        public static long ModuleBase, ModuleSize;
        public static ulong ImageBase = 0x180000000;
        public static bool ShortNames = true;

        [DllImport("kernel32", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandleW(string name);

        // ---------------------------------------------------------------- index

        public static void Build()
        {
            if (AllTypes.Count > 0) return;
            InitModule();

            var domain = IL2CPP.il2cpp_domain_get();
            uint count = 0;
            var asms = IL2CPP.il2cpp_domain_get_assemblies(domain, ref count);
            for (uint i = 0; i < count; i++)
            {
                var img = IL2CPP.il2cpp_assembly_get_image(asms[i]);
                if (img == IntPtr.Zero) continue;
                var ai = new AssemblyInfo { Name = IL2CPP.il2cpp_image_get_name_(img) ?? "?" };
                uint cc = IL2CPP.il2cpp_image_get_class_count(img);
                for (uint c = 0; c < cc; c++)
                {
                    var k = IL2CPP.il2cpp_image_get_class(img, c);
                    if (k == IntPtr.Zero || ByKlass.ContainsKey(k)) continue;
                    var t = new TypeInfo { Klass = k, Assembly = ai.Name, Name = IL2CPP.il2cpp_class_get_name_(k) ?? "?" };
                    ByKlass[k] = t; ai.All.Add(t); AllTypes.Add(t);
                }
                Assemblies.Add(ai);
            }

            foreach (var t in AllTypes)
            {
                var d = IL2CPP.il2cpp_class_get_declaring_type(t.Klass);
                if (d != IntPtr.Zero && ByKlass.TryGetValue(d, out var dt)) { t.Declaring = dt; dt.Nested.Add(t); }
            }
            foreach (var t in AllTypes)
            {
                var root = t; var name = t.Name;
                while (root.Declaring != null) { root = root.Declaring; name = root.Name + "." + name; }
                t.DisplayName = name;
                t.Namespace = IL2CPP.il2cpp_class_get_namespace_(root.Klass) ?? "";
                t.Kind = KindOf(t.Klass);
            }
            foreach (var a in Assemblies)
            {
                foreach (var t in a.All)
                {
                    t.Nested.Sort((x, y) => string.CompareOrdinal(x.Name, y.Name));
                    if (t.Declaring != null) continue;
                    if (!a.Namespaces.TryGetValue(t.Namespace, out var l)) a.Namespaces[t.Namespace] = l = new List<TypeInfo>();
                    l.Add(t);
                }
                foreach (var l in a.Namespaces.Values) l.Sort((x, y) => string.CompareOrdinal(x.Name, y.Name));
            }
            Assemblies.Sort((x, y) => Rank(x.Name) != Rank(y.Name) ? Rank(x.Name) - Rank(y.Name) : string.CompareOrdinal(x.Name, y.Name));
            Plugin.Log.LogInfo($"Indexed {AllTypes.Count} types in {Assemblies.Count} assemblies. GameAssembly base 0x{ModuleBase:X}, image base 0x{ImageBase:X}.");
        }

        private static int Rank(string asm) => asm switch
        {
            "AnimalShelter.dll" => 0,
            "Assembly-CSharp.dll" => 1,
            _ => asm.StartsWith("System") || asm.StartsWith("mscorlib") || asm.StartsWith("Mono.") ? 3 : 2,
        };

        private static void InitModule()
        {
            try
            {
                var b = GetModuleHandleW("GameAssembly.dll");
                if (b == IntPtr.Zero) return;
                ModuleBase = (long)b;
                byte* p = (byte*)b;
                int lfanew = *(int*)(p + 0x3C);
                byte* opt = p + lfanew + 24;
                ushort magic = *(ushort*)opt;
                if (magic == 0x20B) { ImageBase = *(ulong*)(opt + 24); ModuleSize = *(uint*)(opt + 56); }
                else { ImageBase = *(uint*)(opt + 28); ModuleSize = *(uint*)(opt + 56); }
            }
            catch (Exception ex) { Plugin.Log.LogWarning($"GameAssembly base lookup failed, RVAs unavailable: {ex.Message}"); }
        }

        public static string KindOf(IntPtr k)
        {
            if (IL2CPP.il2cpp_class_is_interface(k)) return "interface";
            if (IL2CPP.il2cpp_class_is_enum(k)) return "enum";
            if (IL2CPP.il2cpp_class_is_valuetype(k)) return "struct";
            return "class";
        }

        // ---------------------------------------------------------------- names

        private static readonly Regex Primitive = new(
            @"\bSystem\.(Void|Boolean|Byte|SByte|Int16|UInt16|Int32|UInt32|Int64|UInt64|Single|Double|String|Object|Char|Decimal)\b(?![\.\w`])",
            RegexOptions.Compiled);
        private static readonly Dictionary<string, string> PrimMap = new()
        {
            ["Void"] = "void", ["Boolean"] = "bool", ["Byte"] = "byte", ["SByte"] = "sbyte", ["Int16"] = "short",
            ["UInt16"] = "ushort", ["Int32"] = "int", ["UInt32"] = "uint", ["Int64"] = "long", ["UInt64"] = "ulong",
            ["Single"] = "float", ["Double"] = "double", ["String"] = "string", ["Object"] = "object",
            ["Char"] = "char", ["Decimal"] = "decimal",
        };
        private static readonly Regex Qualifier = new(@"(?<![\w`])(?:[A-Za-z_][\w`]*\.)+(?=[A-Za-z_<])", RegexOptions.Compiled);

        public static string Pretty(string? n)
        {
            if (string.IsNullOrEmpty(n)) return "?";
            n = Primitive.Replace(n, m => PrimMap[m.Groups[1].Value]);
            if (ShortNames) n = Qualifier.Replace(n, "");
            return n;
        }

        public static string TypeName(IntPtr type) => type == IntPtr.Zero ? "?" : Pretty(IL2CPP.il2cpp_type_get_name_(type));

        // ---------------------------------------------------------------- members

        private static string Access(int flags) => (flags & 7) switch
        {
            1 => "private ", 2 => "private protected ", 3 => "internal ", 4 => "protected ",
            5 => "protected internal ", 6 => "public ", _ => "",
        };

        private static string TypeAccess(int flags) => (flags & 7) switch
        {
            0 => "internal ", 1 => "public ", 2 => "public ", 3 => "private ", 4 => "protected ",
            5 => "internal ", 6 => "private protected ", 7 => "protected internal ", _ => "",
        };

        public static string[] GetMembers(TypeInfo t)
        {
            if (t.Members != null) return t.Members;
            var list = new List<string>();
            IntPtr it = IntPtr.Zero, f;
            while ((f = IL2CPP.il2cpp_class_get_fields(t.Klass, ref it)) != IntPtr.Zero) list.Add(IL2CPP.il2cpp_field_get_name_(f) ?? "");
            it = IntPtr.Zero;
            while ((f = IL2CPP.il2cpp_class_get_properties(t.Klass, ref it)) != IntPtr.Zero) list.Add(IL2CPP.il2cpp_property_get_name_(f) ?? "");
            it = IntPtr.Zero;
            while ((f = IL2CPP.il2cpp_class_get_methods(t.Klass, ref it)) != IntPtr.Zero) list.Add(IL2CPP.il2cpp_method_get_name_(f) ?? "");
            return t.Members = list.ToArray();
        }

        public static string[] GetLines(TypeInfo t)
        {
            if (t.Lines != null) return t.Lines;
            var marks = new Dictionary<int, IntPtr>();
            var lines = Generate(t, marks);
            var lm = new IntPtr[lines.Count];
            foreach (var kv in marks) lm[kv.Key] = kv.Value;
            t.LineMethods = lm;
            return t.Lines = lines.ToArray();
        }

        public static IntPtr[] GetLineMethods(TypeInfo t) { GetLines(t); return t.LineMethods!; }

        public static void ClearCache()
        {
            foreach (var t in AllTypes) t.Lines = null;
        }

        private static List<string> Generate(TypeInfo t, Dictionary<int, IntPtr> marks)
        {
            var o = new List<string>();
            var k = t.Klass;
            int cflags = IL2CPP.il2cpp_class_get_flags(k);
            o.Add($"// Assembly: {t.Assembly}   Namespace: {(t.Namespace.Length > 0 ? t.Namespace : "(global)")}");
            o.Add($"// TypeToken: 0x{IL2CPP.il2cpp_class_get_type_token(k):X8}   Klass: 0x{(long)k:X}");

            var head = new StringBuilder(TypeAccess(cflags));
            bool isEnum = t.Kind == "enum";
            if (t.Kind == "class")
            {
                bool abs = (cflags & 0x80) != 0, seal = (cflags & 0x100) != 0;
                head.Append(abs && seal ? "static " : abs ? "abstract " : seal ? "sealed " : "");
            }
            head.Append(t.Kind).Append(' ').Append(t.DisplayName);

            var bases = new List<string>();
            var parent = IL2CPP.il2cpp_class_get_parent(k);
            if (parent != IntPtr.Zero && t.Kind == "class")
            {
                var pn = TypeName(IL2CPP.il2cpp_class_get_type(parent));
                if (pn != "object") bases.Add(pn);
            }
            if (isEnum)
            {
                var under = IL2CPP.il2cpp_class_get_element_class(k);
                if (under != IntPtr.Zero) { var un = TypeName(IL2CPP.il2cpp_class_get_type(under)); if (un != "int") bases.Add(un); }
            }
            else
            {
                IntPtr it = IntPtr.Zero, iface;
                while ((iface = IL2CPP.il2cpp_class_get_interfaces(k, ref it)) != IntPtr.Zero)
                    bases.Add(TypeName(IL2CPP.il2cpp_class_get_type(iface)));
            }
            if (bases.Count > 0) head.Append(" : ").Append(string.Join(", ", bases));
            o.Add(head.ToString());
            o.Add("{");

            // Fields
            var fields = new List<string>();
            {
                IntPtr it = IntPtr.Zero, f;
                while ((f = IL2CPP.il2cpp_class_get_fields(k, ref it)) != IntPtr.Zero)
                {
                    int ff = IL2CPP.il2cpp_field_get_flags(f);
                    string name = IL2CPP.il2cpp_field_get_name_(f) ?? "?";
                    var ftype = IL2CPP.il2cpp_field_get_type(f);
                    bool isStatic = (ff & 0x10) != 0, literal = (ff & 0x40) != 0, readOnly = (ff & 0x20) != 0;
                    if (isEnum)
                    {
                        if (!isStatic) continue; // value__
                        fields.Add($"\t{name} = {ConstValue(f, ftype) ?? "?"},");
                        continue;
                    }
                    var sb = new StringBuilder("\t").Append(Access(ff));
                    if (literal) sb.Append("const ");
                    else { if (isStatic) sb.Append("static "); if (readOnly) sb.Append("readonly "); }
                    sb.Append(TypeName(ftype)).Append(' ').Append(name);
                    if (literal) { var v = ConstValue(f, ftype); if (v != null) sb.Append(" = ").Append(v); sb.Append(';'); }
                    else
                    {
                        uint off = IL2CPP.il2cpp_field_get_offset(f);
                        sb.Append("; // ").Append(off == 0xFFFFFFFF ? "thread static" : $"0x{off:X}");
                    }
                    fields.Add(sb.ToString());
                }
            }
            if (fields.Count > 0) { o.Add("\t// Fields"); o.AddRange(fields); }

            // Properties
            var props = new List<string>();
            {
                IntPtr it = IntPtr.Zero, p;
                while ((p = IL2CPP.il2cpp_class_get_properties(k, ref it)) != IntPtr.Zero)
                {
                    var get = IL2CPP.il2cpp_property_get_get_method(p);
                    var set = IL2CPP.il2cpp_property_get_set_method(p);
                    var any = get != IntPtr.Zero ? get : set;
                    if (any == IntPtr.Zero) continue;
                    uint iflags = 0;
                    int mf = (int)IL2CPP.il2cpp_method_get_flags(any, ref iflags);
                    string type = get != IntPtr.Zero ? TypeName(IL2CPP.il2cpp_method_get_return_type(get))
                        : IL2CPP.il2cpp_method_get_param_count(set) > 0 ? TypeName(IL2CPP.il2cpp_method_get_param(set, 0)) : "?";
                    props.Add($"\t{Access(mf)}{((mf & 0x10) != 0 ? "static " : "")}{type} {IL2CPP.il2cpp_property_get_name_(p)} {{ {(get != IntPtr.Zero ? "get; " : "")}{(set != IntPtr.Zero ? "set; " : "")}}}");
                }
            }
            if (props.Count > 0) { o.Add(""); o.Add("\t// Properties"); o.AddRange(props); }

            // Methods
            var methods = new List<string>();
            var methodMarks = new Dictionary<int, IntPtr>();
            {
                IntPtr it = IntPtr.Zero, m;
                while ((m = IL2CPP.il2cpp_class_get_methods(k, ref it)) != IntPtr.Zero)
                {
                    uint iflags = 0;
                    int mf = (int)IL2CPP.il2cpp_method_get_flags(m, ref iflags);
                    methods.Add("");
                    methodMarks[methods.Count] = m;
                    methods.Add("\t// " + Address(m));
                    var sb = new StringBuilder("\t").Append(Access(mf));
                    if ((mf & 0x10) != 0) sb.Append("static ");
                    if ((mf & 0x400) != 0) sb.Append("abstract ");
                    else if ((mf & 0x40) != 0) sb.Append((mf & 0x100) != 0 ? ((mf & 0x20) != 0 ? "" : "virtual ") : "override ");
                    sb.Append(TypeName(IL2CPP.il2cpp_method_get_return_type(m))).Append(' ')
                      .Append(IL2CPP.il2cpp_method_get_name_(m)).Append('(');
                    uint pc = IL2CPP.il2cpp_method_get_param_count(m);
                    for (uint j = 0; j < pc; j++)
                    {
                        if (j > 0) sb.Append(", ");
                        var pt = TypeName(IL2CPP.il2cpp_method_get_param(m, j));
                        if (pt.EndsWith("&")) pt = "ref " + pt.Substring(0, pt.Length - 1);
                        sb.Append(pt).Append(' ').Append(IL2CPP.il2cpp_method_get_param_name_(m, j));
                    }
                    sb.Append(") { }");
                    methods.Add(sb.ToString());
                }
            }
            if (methods.Count > 0)
            {
                o.Add(""); o.Add("\t// Methods");
                int baseIdx = o.Count;
                foreach (var kv in methodMarks) marks[baseIdx + kv.Key] = kv.Value;
                o.AddRange(methods);
            }

            if (t.Nested.Count > 0)
            {
                o.Add("");
                o.Add("\t// Nested types");
                foreach (var n in t.Nested) o.Add($"\t//   {n.Kind} {n.Name}");
            }
            o.Add("}");
            return o;
        }

        private static string Address(IntPtr method)
        {
            long ptr = (long)*(IntPtr*)method;   // MethodInfo.methodPointer is the first field
            if (ptr == 0) return "RVA: none (abstract / generic definition / stripped)";
            if (ModuleBase == 0 || ptr < ModuleBase || ptr >= ModuleBase + ModuleSize) return $"Ptr: 0x{ptr:X} (outside GameAssembly)";
            long rva = ptr - ModuleBase;
            return $"RVA: 0x{rva:X}  VA: 0x{(ulong)rva + ImageBase:X}";
        }

        /// <summary>Value of a const / enum member, read from metadata (il2cpp returns the default value for literal fields).</summary>
        private static string? ConstValue(IntPtr field, IntPtr ftype)
        {
            if ((IL2CPP.il2cpp_field_get_flags(field) & 0x40) == 0) return null;
            int tt = IL2CPP.il2cpp_type_get_type(ftype);
            if (tt == 0x11) // valuetype: enum -> underlying primitive
            {
                var ec = IL2CPP.il2cpp_class_from_type(ftype);
                if (ec == IntPtr.Zero || !IL2CPP.il2cpp_class_is_enum(ec)) return null;
                var under = IL2CPP.il2cpp_class_get_element_class(ec);
                if (under == IntPtr.Zero) return null;
                tt = IL2CPP.il2cpp_type_get_type(IL2CPP.il2cpp_class_get_type(under));
            }
            if (tt < 0x2 || tt > 0xE) return null;
            ulong buf = 0;
            IL2CPP.il2cpp_field_static_get_value(field, &buf);
            return tt switch
            {
                0x2 => (buf & 0xFF) != 0 ? "true" : "false",
                0x3 => $"'{(char)(ushort)buf}'",
                0x4 => ((sbyte)buf).ToString(),
                0x5 => ((byte)buf).ToString(),
                0x6 => ((short)buf).ToString(),
                0x7 => ((ushort)buf).ToString(),
                0x8 => ((int)buf).ToString(),
                0x9 => ((uint)buf).ToString(),
                0xA => ((long)buf).ToString(),
                0xB => buf.ToString(),
                0xC => BitConverter.Int32BitsToSingle((int)buf).ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "f",
                0xD => BitConverter.Int64BitsToDouble((long)buf).ToString("R", System.Globalization.CultureInfo.InvariantCulture),
                0xE => buf == 0 ? "null" : "\"" + IL2CPP.Il2CppStringToManaged((IntPtr)(long)buf) + "\"",
                _ => null,
            };
        }
    }
}
