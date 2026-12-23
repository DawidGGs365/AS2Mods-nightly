using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace ExtraBreeds
{
    /// <summary>
    /// Natural bobtail: shrinks the tail from its second bone on, so only a short stub stays.
    /// Which pets get it comes from the pet's ID, so a dog keeps its tail type for life (puppy -> adult, save/load).
    /// </summary>
    internal static class Bobtail
    {
        /// <summary>Length kept from the second tail bone on (the first bone is untouched).</summary>
        private const float StubScale = 0.12f;
        private static bool _registered;

        internal static bool Has(BreedDef d, int petId)
        {
            if (d.BobtailChance <= 0f) return false;
            uint h = unchecked((uint)petId * 2654435761u);
            h ^= h >> 15;
            return (h % 1000) < d.BobtailChance * 1000f;
        }

        internal static void Apply(GameObject pet, BreedDef d, int petId)
        {
            if (!Has(d, petId)) return;
            var chain = FindTail(pet.transform);
            if (chain.Count < 2) return;

            if (!_registered) { ClassInjector.RegisterTypeInIl2Cpp<TailStub>(); _registered = true; }
            var bone = chain[1];
            var stub = bone.gameObject.GetComponent<TailStub>() ?? bone.gameObject.AddComponent<TailStub>();
            stub.Scale = StubScale;
            bone.localScale = Vector3.one * StubScale;
        }

        /// <summary>Tail chain from the root tail bone down, following the first tail child.</summary>
        private static List<Transform> FindTail(Transform root)
        {
            CollectBones(root);
            var all = root.GetComponentsInChildren<Transform>(true);
            Transform? first = null; int bestDepth = int.MaxValue;
            foreach (var t in all)
            {
                if (!IsTail(t)) continue;
                int depth = 0; for (var p = t.parent; p != null && p != root; p = p.parent) depth++;
                if (depth < bestDepth) { bestDepth = depth; first = t; }
            }
            var chain = new List<Transform>();
            for (var t = first; t != null; )
            {
                chain.Add(t);
                Transform? next = null;
                for (int i = 0; i < t.childCount; i++) { var c = t.GetChild(i); if (IsTail(c)) { next = c; break; } }
                t = next;
            }
            return chain;
        }

        private static HashSet<IntPtr>? _bones;

        /// <summary>Only real skin bones count (not objects like the "Idle Catch Own Tail" animation node).</summary>
        private static bool IsTail(Transform t)
        {
            var n = t.name;
            return n.IndexOf("tail", StringComparison.OrdinalIgnoreCase) >= 0 && _bones != null && _bones.Contains(t.Pointer);
        }

        private static void CollectBones(Transform root)
        {
            _bones = new HashSet<IntPtr>();
            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var bones = smr.bones;
                if (bones == null) continue;
                foreach (var b in bones) if (b != null) _bones.Add(b.Pointer);
            }
        }
    }

    /// <summary>Keeps the tail bone shrunk after animations and physics have run.</summary>
    public class TailStub : MonoBehaviour
    {
        public TailStub(IntPtr ptr) : base(ptr) { }
        public float Scale = 0.12f;

        private void LateUpdate()
        {
            var s = transform.localScale;
            if (Mathf.Abs(s.x - Scale) > 0.001f || Mathf.Abs(s.y - Scale) > 0.001f || Mathf.Abs(s.z - Scale) > 0.001f)
                transform.localScale = new Vector3(Scale, Scale, Scale);
        }
    }
}
