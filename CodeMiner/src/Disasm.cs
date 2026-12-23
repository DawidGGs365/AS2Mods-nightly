using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Iced.Intel;
using Decoder = Iced.Intel.Decoder;
using Il2CppInterop.Runtime;

namespace CodeMiner
{
    internal sealed class AsmLine
    {
        public string Text = "";
        public IntPtr Jump;        // MethodInfo* of a called method (clickable), or zero
    }

    internal sealed class MethodRef
    {
        public IntPtr Info;
        public TypeInfo Type = null!;
        public string Name = "";
        public long Code;          // runtime address of the native code
        public string FullName => Type.DisplayName + "." + Name;
    }

    /// <summary>
    /// Disassembles a method's native code from memory (Iced) and annotates it with what only the running game knows:
    ///   - call targets -> method names (clickable),
    ///   - [rip+X] metadata slots -> the class / method / string literal stored there,
    ///   - [reg+off] -> field names, by following register types: this / parameters, field loads, call return values,
    ///     and the static-fields pattern (mov reg,[klass slot]; mov reg,[reg+0xB8]; [reg+off]).
    /// Register tracking is linear (ignores branches), so treat annotations after a jump target as a strong hint.
    /// Addresses are printed as file VAs (0x180...), the same as Il2CppDumper's dump.cs and objdump.
    /// </summary>
    internal static unsafe class Disasm
    {
        private static Dictionary<long, MethodRef>? _byCode;
        private static Dictionary<long, MethodRef>? _byInfo;
        private static IntPtr _stringClass;
        private const int StaticFieldsOffset = 0xB8;   // Il2CppClass.static_fields (x64, metadata v29)

        public static MethodRef? ByInfo(IntPtr info) => _byInfo != null && _byInfo.TryGetValue((long)info, out var m) ? m : null;

        // ------------------------------------------------------------ address map

        public static void EnsureMap()
        {
            if (_byCode != null) return;
            _byCode = new Dictionary<long, MethodRef>();
            _byInfo = new Dictionary<long, MethodRef>();
            foreach (var t in Meta.AllTypes)
            {
                if (t.FullName == "System.String" && t.Assembly == "mscorlib.dll") _stringClass = t.Klass;
                IntPtr it = IntPtr.Zero, m;
                while ((m = IL2CPP.il2cpp_class_get_methods(t.Klass, ref it)) != IntPtr.Zero)
                {
                    var r = new MethodRef { Info = m, Type = t, Name = IL2CPP.il2cpp_method_get_name_(m) ?? "?", Code = (long)*(IntPtr*)m };
                    _byInfo[(long)m] = r;
                    if (r.Code != 0 && !_byCode.ContainsKey(r.Code)) _byCode[r.Code] = r;
                }
            }
            Plugin.Log.LogInfo($"Disassembler address map: {_byCode.Count} code addresses, {_byInfo.Count} methods.");
        }

        private static long ToRuntime(ulong va) => (long)(va - Meta.ImageBase) + Meta.ModuleBase;
        private static ulong ToVa(long runtime) => (ulong)(runtime - Meta.ModuleBase) + Meta.ImageBase;
        private static bool InModule(long p) => p >= Meta.ModuleBase && p < Meta.ModuleBase + Meta.ModuleSize;

        // ------------------------------------------------------------ memory safety

        [StructLayout(LayoutKind.Sequential)]
        private struct MBI
        {
            public IntPtr BaseAddress, AllocationBase;
            public uint AllocationProtect, Pad0;
            public UIntPtr RegionSize;
            public uint State, Protect, Type, Pad1;
        }

        [DllImport("kernel32")]
        private static extern UIntPtr VirtualQuery(IntPtr address, out MBI info, UIntPtr length);

        private static bool Readable(long p, int size)
        {
            if (p < 0x10000) return false;
            if (VirtualQuery((IntPtr)p, out var mbi, (UIntPtr)sizeof(MBI)) == UIntPtr.Zero) return false;
            if (mbi.State != 0x1000 || (mbi.Protect & 0x100) != 0 || (mbi.Protect & 0x01) != 0) return false;
            if ((mbi.Protect & 0xEE) == 0) return false;
            return p + size <= (long)mbi.BaseAddress + (long)(ulong)mbi.RegionSize;
        }

        // ------------------------------------------------------------ field tables

        private sealed class FieldDesc { public string Name = ""; public IntPtr Type; public IntPtr Owner; }
        private static readonly Dictionary<long, Dictionary<uint, FieldDesc>> InstanceFields = new();
        private static readonly Dictionary<long, Dictionary<uint, FieldDesc>> StaticFields = new();
        private static readonly Regex Backing = new(@"^<(.+)>k__BackingField$", RegexOptions.Compiled);

        private static Dictionary<uint, FieldDesc> Fields(IntPtr klass, bool statics)
        {
            var cache = statics ? StaticFields : InstanceFields;
            if (cache.TryGetValue((long)klass, out var d)) return d;
            d = new Dictionary<uint, FieldDesc>();
            for (var k = klass; k != IntPtr.Zero; k = statics ? IntPtr.Zero : IL2CPP.il2cpp_class_get_parent(k))
            {
                IntPtr it = IntPtr.Zero, f;
                while ((f = IL2CPP.il2cpp_class_get_fields(k, ref it)) != IntPtr.Zero)
                {
                    int ff = IL2CPP.il2cpp_field_get_flags(f);
                    if ((ff & 0x40) != 0) continue;                         // const
                    if (((ff & 0x10) != 0) != statics) continue;
                    uint off = IL2CPP.il2cpp_field_get_offset(f);
                    if (off == 0xFFFFFFFF || d.ContainsKey(off)) continue;
                    var name = IL2CPP.il2cpp_field_get_name_(f) ?? "?";
                    var m = Backing.Match(name);
                    d[off] = new FieldDesc { Name = m.Success ? m.Groups[1].Value : name, Type = IL2CPP.il2cpp_field_get_type(f), Owner = k };
                }
            }
            cache[(long)klass] = d;
            return d;
        }

        private static string ClassName(IntPtr klass) => Meta.Find(klass)?.DisplayName ?? IL2CPP.il2cpp_class_get_name_(klass) ?? "?";

        /// <summary>Reference-type class of an Il2CppType*, or zero for value types / unknown.</summary>
        private static IntPtr RefClass(IntPtr type)
        {
            if (type == IntPtr.Zero) return IntPtr.Zero;
            var k = IL2CPP.il2cpp_class_from_type(type);
            if (k == IntPtr.Zero || IL2CPP.il2cpp_class_is_valuetype(k)) return IntPtr.Zero;
            return k;
        }

        // ------------------------------------------------------------ register state

        private enum RegKind : byte { None, Obj, Klass, Statics }
        private struct RegState { public RegKind Kind; public IntPtr Klass; }

        private static readonly Register[] Volatile =
            { Register.RAX, Register.RCX, Register.RDX, Register.R8, Register.R9, Register.R10, Register.R11 };

        // ------------------------------------------------------------ main

        public static List<AsmLine> Disassemble(IntPtr methodInfo, out string title)
        {
            EnsureMap();
            var me = ByInfo(methodInfo);
            title = me?.FullName ?? "method";
            var lines = new List<AsmLine>();
            long code = (long)*(IntPtr*)methodInfo;
            if (code == 0) { lines.Add(new AsmLine { Text = "; no native code (abstract, generic definition or stripped)" }); return lines; }
            if (!InModule(code)) { lines.Add(new AsmLine { Text = $"; code at 0x{code:X} is outside GameAssembly" }); return lines; }

            // ---- decode (stop at ret/jmp/int3 once no forward branch is pending)
            int max = (int)Math.Min(0x10000, Meta.ModuleBase + Meta.ModuleSize - code);
            var bytes = new byte[max];
            Marshal.Copy((IntPtr)code, bytes, 0, max);
            ulong startVa = ToVa(code);
            var decoder = Decoder.Create(64, new ByteArrayCodeReader(bytes), startVa);
            var list = new List<Instruction>();
            ulong furthest = startVa;
            while (list.Count < 8000 && decoder.IP < startVa + (ulong)max)
            {
                decoder.Decode(out var ins);
                if (ins.IsInvalid) break;
                list.Add(ins);
                if (ins.FlowControl == FlowControl.ConditionalBranch || (ins.FlowControl == FlowControl.UnconditionalBranch && ins.Op0Kind == OpKind.NearBranch64))
                {
                    ulong tgt = ins.NearBranchTarget;
                    if (tgt > furthest && tgt < startVa + (ulong)max && !_byCode!.ContainsKey(ToRuntime(tgt))) furthest = tgt;
                }
                bool end = ins.Mnemonic == Mnemonic.Ret || ins.Mnemonic == Mnemonic.Int3 ||
                           (ins.FlowControl == FlowControl.UnconditionalBranch) || ins.FlowControl == FlowControl.IndirectBranch;
                if (end && ins.NextIP > furthest) break;
            }
            ulong endVa = list.Count > 0 ? list[^1].NextIP : startVa;

            // ---- branch targets inside the function get labels
            var labels = new HashSet<ulong>();
            foreach (var ins in list)
                if (ins.FlowControl is FlowControl.ConditionalBranch or FlowControl.UnconditionalBranch && IsNear(ins) &&
                    ins.NearBranchTarget >= startVa && ins.NearBranchTarget < endVa)
                    labels.Add(ins.NearBranchTarget);

            var formatter = new IntelFormatter(new Resolver(startVa, endVa));
            formatter.Options.HexPrefix = "0x";
            formatter.Options.HexSuffix = null;
            formatter.Options.UppercaseHex = false;
            formatter.Options.FirstOperandCharIndex = 8;
            formatter.Options.SpaceAfterOperandSeparator = true;
            formatter.Options.RipRelativeAddresses = false;
            formatter.Options.ShowBranchSize = false;

            // ---- initial register types from the signature
            var regs = new Dictionary<Register, RegState>();
            if (me != null)
            {
                uint iflags = 0;
                bool isStatic = (IL2CPP.il2cpp_method_get_flags(methodInfo, ref iflags) & 0x10) != 0;
                var argRegs = new[] { Register.RCX, Register.RDX, Register.R8, Register.R9 };
                int slot = 0;
                if (!isStatic)
                {
                    if (!IL2CPP.il2cpp_class_is_valuetype(me.Type.Klass)) regs[Register.RCX] = new RegState { Kind = RegKind.Obj, Klass = me.Type.Klass };
                    slot = 1;
                }
                uint pc = IL2CPP.il2cpp_method_get_param_count(methodInfo);
                for (uint j = 0; j < pc && slot < 4; j++, slot++)
                {
                    var k = RefClass(IL2CPP.il2cpp_method_get_param(methodInfo, j));
                    if (k != IntPtr.Zero) regs[argRegs[slot]] = new RegState { Kind = RegKind.Obj, Klass = k };
                }
                lines.Add(new AsmLine { Text = $"; {me.FullName}   RVA 0x{code - Meta.ModuleBase:X}   {list.Count} instructions" });
                if (regs.Count > 0)
                {
                    var sb = new StringBuilder("; entry:");
                    foreach (var kv in regs) sb.Append($" {kv.Key.ToString().ToLower()}={ClassName(kv.Value.Klass)}");
                    lines.Add(new AsmLine { Text = sb.ToString() });
                }
                lines.Add(new AsmLine());
            }

            var infoFactory = new InstructionInfoFactory();
            var output = new StringOutput();
            foreach (var ins in list)
            {
                if (labels.Contains(ins.IP)) lines.Add(new AsmLine { Text = $"  loc_{ins.IP - startVa:X}:" });

                output.Reset();
                formatter.Format(ins, output);
                string text = output.ToString();
                var notes = new List<string>();
                IntPtr jump = IntPtr.Zero;
                RegState? dest = null;

                // memory operand
                for (int op = 0; op < ins.OpCount; op++)
                {
                    if (ins.GetOpKind(op) != OpKind.Memory) continue;
                    if (ins.IsIPRelativeMemoryOperand)
                    {
                        var slotAddr = ToRuntime(ins.IPRelativeMemoryAddress);
                        var n = DescribeSlot(slotAddr, out var slotState);
                        if (n != null) notes.Add(n);
                        if (slotState.Kind != RegKind.None && ins.Mnemonic == Mnemonic.Mov) dest = slotState;
                    }
                    else if (ins.MemoryBase != Register.None && ins.MemoryIndex == Register.None &&
                             regs.TryGetValue(ins.MemoryBase.GetFullRegister(), out var bs))
                    {
                        uint disp = (uint)ins.MemoryDisplacement64;
                        if (bs.Kind == RegKind.Obj && Fields(bs.Klass, false).TryGetValue(disp, out var fd))
                        {
                            notes.Add($"{ClassName(fd.Owner)}.{fd.Name}");
                            if (ins.Mnemonic == Mnemonic.Mov) { var fk = RefClass(fd.Type); if (fk != IntPtr.Zero) dest = new RegState { Kind = RegKind.Obj, Klass = fk }; }
                        }
                        else if (bs.Kind == RegKind.Klass && disp == StaticFieldsOffset)
                        {
                            notes.Add($"{ClassName(bs.Klass)} static fields");
                            if (ins.Mnemonic == Mnemonic.Mov) dest = new RegState { Kind = RegKind.Statics, Klass = bs.Klass };
                        }
                        else if (bs.Kind == RegKind.Statics && Fields(bs.Klass, true).TryGetValue(disp, out var sf))
                        {
                            notes.Add($"static {ClassName(bs.Klass)}.{sf.Name}");
                            if (ins.Mnemonic == Mnemonic.Mov) { var fk = RefClass(sf.Type); if (fk != IntPtr.Zero) dest = new RegState { Kind = RegKind.Obj, Klass = fk }; }
                        }
                    }
                }

                // calls
                MethodRef? callee = null;
                if (ins.IsCallNear && _byCode!.TryGetValue(ToRuntime(ins.NearBranchTarget), out callee))
                    jump = callee.Info;

                // register bookkeeping: copy, clear written, then apply the new state
                RegState? copy = null;
                if (ins.Mnemonic == Mnemonic.Mov && ins.Op0Kind == OpKind.Register && ins.Op1Kind == OpKind.Register &&
                    regs.TryGetValue(ins.Op1Register.GetFullRegister(), out var src))
                    copy = src;
                foreach (var u in infoFactory.GetInfo(ins).GetUsedRegisters())
                    if (u.Access is OpAccess.Write or OpAccess.ReadWrite or OpAccess.CondWrite or OpAccess.ReadCondWrite)
                        regs.Remove(u.Register.GetFullRegister());
                if (ins.FlowControl is FlowControl.Call or FlowControl.IndirectCall)
                {
                    foreach (var r in Volatile) regs.Remove(r);
                    if (callee != null)
                    {
                        var rk = RefClass(IL2CPP.il2cpp_method_get_return_type(callee.Info));
                        if (rk != IntPtr.Zero) regs[Register.RAX] = new RegState { Kind = RegKind.Obj, Klass = rk };
                    }
                }
                if (ins.Op0Kind == OpKind.Register && ins.Op0Register.GetSize() == 8)
                {
                    var full = ins.Op0Register.GetFullRegister();
                    if (copy != null) regs[full] = copy.Value;
                    else if (dest != null) regs[full] = dest.Value;
                }

                var line = $"{ins.IP:x}:  {text}";
                if (notes.Count > 0) line = line.PadRight(64) + "; " + string.Join(", ", notes);
                lines.Add(new AsmLine { Text = line, Jump = jump });
            }
            return lines;
        }

        private static bool IsNear(in Instruction ins) =>
            ins.Op0Kind is OpKind.NearBranch64 or OpKind.NearBranch32 or OpKind.NearBranch16;

        /// <summary>What a [rip+X] slot holds right now: Il2CppClass*, MethodInfo*, Il2CppString* or a raw value.</summary>
        private static string? DescribeSlot(long slotAddr, out RegState state)
        {
            state = default;
            if (!InModule(slotAddr) || !Readable(slotAddr, 8)) return null;
            long v = *(long*)slotAddr;
            if (v == 0) return null;
            if (Meta.Find((IntPtr)v) is { } t) { state = new RegState { Kind = RegKind.Klass, Klass = t.Klass }; return $"class {t.FullName}"; }
            if (_byInfo!.TryGetValue(v, out var m)) return $"method {m.FullName}";
            if (_byCode!.TryGetValue(v, out var c)) return $"&{c.FullName}";
            if (_stringClass != IntPtr.Zero && Readable(v, 0x18) && *(long*)v == (long)_stringClass)
            {
                var s = IL2CPP.Il2CppStringToManaged((IntPtr)v) ?? "";
                if (s.Length > 80) s = s.Substring(0, 80) + "…";
                return "\"" + s.Replace("\n", "\\n").Replace("\r", "\\r") + "\"";
            }
            return null;
        }

        /// <summary>Names branch targets: methods by name, local targets as loc_X.</summary>
        private sealed class Resolver : ISymbolResolver
        {
            private readonly ulong _start, _end;
            public Resolver(ulong start, ulong end) { _start = start; _end = end; }

            public bool TryGetSymbol(in Instruction instruction, int operand, int instructionOperand, ulong address, int addressSize, out SymbolResult symbol)
            {
                symbol = default;
                if (instructionOperand < 0) return false;
                var kind = instruction.GetOpKind(instructionOperand);
                if (kind is not (OpKind.NearBranch64 or OpKind.NearBranch32 or OpKind.NearBranch16)) return false;
                if (address >= _start && address < _end) { symbol = new SymbolResult(address, $"loc_{address - _start:X}"); return true; }
                if (_byCode != null && _byCode.TryGetValue(ToRuntime(address), out var m)) { symbol = new SymbolResult(address, m.FullName); return true; }
                return false;
            }
        }
    }
}
