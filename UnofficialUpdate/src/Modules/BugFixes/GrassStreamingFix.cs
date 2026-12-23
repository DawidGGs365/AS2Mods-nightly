using System;
using System.Runtime.InteropServices;
using BepInEx.Unity.IL2CPP.Hook;
using Il2CppInterop.Common;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Runtime;
using VisualDesignCafe.Rendering.Instancing;
using VisualDesignCafe.Rendering.Nature;

namespace UnofficialUpdate.BugFixes
{
    /// <summary>
    /// Nature Renderer grass: TerrainGrassStreamer.GetBuffersForCellsInRange pops cell indices from its load queue
    /// (_sortedCellsToLoad, a SortedList&lt;distance, cellIndex&gt; also touched by async loading) and indexes Cells with them.
    /// An index outside the grid throws IndexOutOfRangeException, which aborts drawing that grass patch for the frame
    /// (grass flicker/pop-in) and floods the log. Fix: drop out-of-range indices from the queue before the method runs.
    /// Done with a raw native detour (pointer reads only, no allocations): the method runs every frame.
    /// </summary>
    internal static unsafe class GrassStreamingFix
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void GetBuffersFn(IntPtr self, IntPtr camera, int frameId, double range, IntPtr cullingSettings, IntPtr buffers, IntPtr method);

        private static GetBuffersFn? _original;
        private static GetBuffersFn? _detour;   // kept alive: the native side only holds a function pointer
        private static INativeDetour? _hook;
        private static int _cellsOffset, _queueOffset, _queueValuesOffset, _queueSizeOffset;

        internal static void Apply()
        {
            _cellsOffset = FieldOffset(Il2CppClassPointerStore<InstanceStreamer>.NativeClassPtr, "Cells");
            _queueOffset = FieldOffset(Il2CppClassPointerStore<TerrainGrassStreamer>.NativeClassPtr, "_sortedCellsToLoad");

            _queueValuesOffset = 0x18; // SortedList<double,int> (il2cpp.h): keys 0x10, values 0x18, _size 0x20
            _queueSizeOffset = 0x20;

            var method = typeof(TerrainGrassStreamer).GetMethod(nameof(TerrainGrassStreamer.GetBuffersForCellsInRange));
            var infoField = Il2CppInteropUtils.GetIl2CppMethodInfoPointerFieldForGeneratedMethod(method!);
            var methodInfo = (IntPtr)infoField!.GetValue(null)!;
            var fnPtr = *(IntPtr*)methodInfo; // Il2CppMethodInfo.methodPointer is the first field

            _detour = Detour;
            _hook = INativeDetour.CreateAndApply(fnPtr, _detour, out _original);
        }

        private static int FieldOffset(IntPtr klass, string name)
        {
            var field = IL2CPP.il2cpp_class_get_field_from_name(klass, name);
            if (field == IntPtr.Zero) throw new MissingFieldException(name);
            return (int)IL2CPP.il2cpp_field_get_offset(field);
        }

        private static void Detour(IntPtr self, IntPtr camera, int frameId, double range, IntPtr cullingSettings, IntPtr buffers, IntPtr method)
        {
            try { Sanitize(self); } catch { /* never break rendering */ }
            _original!(self, camera, frameId, range, cullingSettings, buffers, method);
        }

        private static void Sanitize(IntPtr self)
        {
            if (self == IntPtr.Zero) return;
            var cells = *(IntPtr*)(self + _cellsOffset);
            var queue = *(IntPtr*)(self + _queueOffset);
            if (cells == IntPtr.Zero || queue == IntPtr.Zero) return;
            int cellCount = *(int*)(cells + 0x18);                  // Il2CppArray: max_length at 0x18, data at 0x20
            int size = *(int*)(queue + _queueSizeOffset);
            var values = *(IntPtr*)(queue + _queueValuesOffset);
            if (size <= 0 || values == IntPtr.Zero) return;
            int capacity = *(int*)(values + 0x18);
            if (size > capacity) return;                             // list is being modified right now; leave it

            int* v = (int*)(values + 0x20);
            bool bad = false;
            for (int i = 0; i < size; i++) if ((uint)v[i] >= (uint)cellCount) { bad = true; break; }
            if (!bad) return;

            // Rare: go through the managed API to remove the bad entries properly.
            var list = new TerrainGrassStreamer(self)._sortedCellsToLoad;
            for (int i = list.Count - 1; i >= 0; i--)
                if ((uint)list.Values[i] >= (uint)cellCount) list.RemoveAt(i);
        }
    }
}
