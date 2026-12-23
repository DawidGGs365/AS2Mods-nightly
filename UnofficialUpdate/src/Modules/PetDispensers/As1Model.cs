using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnofficialUpdate.PetDispensers
{
    /// <summary>
    /// Swaps the bowl's body for the Animal Shelter 1 dispenser model. The bowl's own AS2 supply visuals
    /// (water surface / food models that scale with the fill level) are kept and moved into the AS1 tray.
    /// </summary>
    internal static class As1Model
    {
        // AS1 prefab layout (root space, +Z = front/tray, -Z = tank). From "Automatic water/food dispenser".
        private static readonly Quaternion BodyRot = new(-0.70710677f, 0f, 0f, 0.70710677f);
        private static readonly Vector3 LidPos = new(0f, 0.268f, 0.388f); // in body space
        /// <summary>Where AS1's water surface / food pile sit: centre of the tray.</summary>
        private static readonly Vector3 TrayCenter = new(0f, 0f, 0.072f);

        internal static void Apply(GameObject root, DispenserDef d)
        {
            if (Module.DumpHierarchy) Module.Log.LogInfo($"{d.Id}: bowl prefab before swap:\n{Tree(root.transform)}");

            // ---- what to keep: everything under the supply visuals (scaled water / spawned food)
            var keepRoots = new List<Transform>();
            foreach (var v in root.GetComponentsInChildren<AIInternalStateSupplyVisuals>(true))
                if (v._visualsToScale != null) keepRoots.Add(v._visualsToScale.transform);
            bool Kept(Transform t) { foreach (var k in keepRoots) if (t.IsChildOf(k)) return true; return false; }

            // ---- remove the bowl body renderers, remembering an opaque Lit material as template
            Material? template = null;
            var bowlBounds = new Bounds(); bool anyBowl = false;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r.TryCast<MeshRenderer>() == null && r.TryCast<SkinnedMeshRenderer>() == null) continue;
                if (Kept(r.transform)) continue;
                if (template == null)
                    foreach (var m in r.sharedMaterials)
                        if (m != null && m.shader != null && m.shader.name.Contains("Lit") && (!m.HasProperty("_SurfaceType") || m.GetFloat("_SurfaceType") == 0f)) { template = m; break; }
                var mf = r.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    var b = TransformBounds(mf.sharedMesh.bounds, root.transform.worldToLocalMatrix * r.transform.localToWorldMatrix);
                    if (!anyBowl) { bowlBounds = b; anyBowl = true; } else bowlBounds.Encapsulate(b);
                }
                if (mf != null) Object.DestroyImmediate(mf);
                Object.DestroyImmediate(r);
            }

            // ---- AS1 body + lid
            int layer = root.layer;
            var mat = As1Assets.BodyMaterial(template, d.Kind);
            var body = Part("AS1 Dispenser Body", root.transform, Vector3.zero, BodyRot, As1Assets.LoadMesh("body"), mat, layer);
            // live under Visuals/Models like the bowl did, so hover outline / visibility services include it
            var models = root.transform.Find("Visuals/Models");
            if (models != null) body.transform.SetParent(models, true);
            var lid = Part("AS1 Dispenser Lid", body.transform, LidPos, Quaternion.identity, As1Assets.LoadMesh("lid"), mat, layer);
            var newRenderers = new[] { body.GetComponent<Renderer>(), lid.GetComponent<Renderer>() };

            // ---- move the AS2 fill visuals from the bowl centre into the AS1 tray
            var bowlCenter = anyBowl ? new Vector3(bowlBounds.center.x, 0f, bowlBounds.center.z) : Vector3.zero;
            var shift = TrayCenter - bowlCenter;
            foreach (var k in keepRoots)
            {
                k.position += root.transform.TransformVector(shift);
                Module.Log.LogDebug($"{d.Id}: moved fill visual '{k.name}' by {shift}");
            }

            // ---- LODs: drop the destroyed bowl renderers, show the AS1 model at every level
            foreach (var lg in root.GetComponentsInChildren<LODGroup>(true))
            {
                var lods = lg.GetLODs();
                for (int i = 0; i < lods.Length; i++)
                {
                    var list = new List<Renderer>();
                    foreach (var r in lods[i].renderers) if (r != null) list.Add(r);
                    list.AddRange(newRenderers);
                    lods[i].renderers = list.ToArray();
                }
                lg.SetLODs(lods);
                lg.RecalculateBounds();
            }

            // ---- collider: AS1 box instead of the bowl's
            ReplaceCollider(root, d);

            if (Module.DumpHierarchy) Module.Log.LogInfo($"{d.Id}: dispenser prefab after swap:\n{Tree(root.transform)}");
        }

        private static GameObject Part(string name, Transform parent, Vector3 pos, Quaternion rot, Mesh mesh, Material mat, int layer)
        {
            var go = new GameObject(name) { layer = layer };
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            return go;
        }

        private static void ReplaceCollider(GameObject root, DispenserDef d)
        {
            Collider? first = null;
            foreach (var c in root.GetComponentsInChildren<Collider>(true))
            {
                if (c.isTrigger) continue;
                first ??= c;
                c.enabled = false;
            }
            var host = first != null ? first.gameObject : root;
            var box = host.AddComponent<BoxCollider>();
            if (first != null) box.sharedMaterial = first.sharedMaterial;
            var t = host.transform;
            box.center = t.InverseTransformPoint(root.transform.TransformPoint(d.ColliderCenter));
            var ls = t.lossyScale; var rs = root.transform.lossyScale;
            box.size = new Vector3(d.ColliderSize.x * rs.x / ls.x, d.ColliderSize.y * rs.y / ls.y, d.ColliderSize.z * rs.z / ls.z);
        }

        private static Bounds TransformBounds(Bounds b, Matrix4x4 m)
        {
            var res = new Bounds(m.MultiplyPoint3x4(b.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                var c = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                res.Encapsulate(m.MultiplyPoint3x4(c));
            }
            return res;
        }

        private static string Tree(Transform t)
        {
            var sb = new StringBuilder();
            void Walk(Transform x, int depth)
            {
                sb.Append(' ', depth * 2).Append(x.name).Append(" pos=").Append(x.localPosition).Append(" scl=").Append(x.localScale).Append(" [");
                foreach (var c in x.GetComponents<Component>())
                {
                    if (c == null) continue;
                    var n = c.GetIl2CppType().Name;
                    if (n == "Transform") continue;
                    sb.Append(n).Append(' ');
                }
                sb.Append("]\n");
                for (int i = 0; i < x.childCount; i++) Walk(x.GetChild(i), depth + 1);
            }
            Walk(t, 0);
            return sb.ToString();
        }
    }
}
