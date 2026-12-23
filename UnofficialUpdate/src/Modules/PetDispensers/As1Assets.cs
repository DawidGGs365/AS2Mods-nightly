using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnofficialUpdate.PetDispensers
{
    /// <summary>
    /// Loads the Animal Shelter 1 dispenser model / textures / icons (meshes in a tiny custom format "PDM1", exported from
    /// AS1's resources.assets). They are embedded in UnofficialUpdate.dll as "PetDispensers/&lt;file&gt;" (see the csproj);
    /// an "assets" folder next to the dll, as the standalone mod shipped it, is used if a file isn't embedded.
    /// </summary>
    internal static class As1Assets
    {
        private static readonly Dictionary<string, Object> Cache = new();
        private const string ResourcePrefix = "PetDispensers/";

        private static Stream Open(string file)
        {
            var asm = typeof(Module).Assembly;
            return asm.GetManifestResourceStream(ResourcePrefix + file)
                ?? throw new FileNotFoundException($"Pet Dispensers asset '{file}' is not embedded in {asm.GetName().Name}.dll");
        }

        private static byte[] ReadAllBytes(string file)
        {
            using var s = Open(file);
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            return ms.ToArray();
        }

        private static T Keep<T>(string key, T obj) where T : Object
        {
            obj.hideFlags = HideFlags.HideAndDontSave;
            Cache[key] = obj;
            return obj;
        }

        private static bool TryCached<T>(string key, out T obj) where T : Object
        {
            obj = null!;
            if (!Cache.TryGetValue(key, out var o) || o == null) return false;
            obj = o.Cast<T>();
            return true;
        }

        internal static Mesh LoadMesh(string name)
        {
            if (TryCached<Mesh>("mesh:" + name, out var cached)) return cached;
            using var r = new BinaryReader(Open(name + ".pdm"));
            if (new string(r.ReadChars(4)) != "PDM1") throw new InvalidDataException(name + ".pdm: bad header");
            int nv = r.ReadInt32(), nn = r.ReadInt32(), nuv = r.ReadInt32(), nt = r.ReadInt32(), subs = r.ReadInt32();

            var v = new Vector3[nv];
            for (int i = 0; i < nv; i++) v[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            var n = new Vector3[nn];
            for (int i = 0; i < nn; i++) n[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            var uv = new Vector2[nuv];
            for (int i = 0; i < nuv; i++) uv[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
            var t = new Vector4[nt];
            for (int i = 0; i < nt; i++) t[i] = new Vector4(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

            var mesh = new Mesh { name = "AS1 " + name };
            mesh.vertices = v;
            if (nn == nv) mesh.normals = n;
            if (nuv == nv) mesh.uv = uv;
            mesh.subMeshCount = subs;
            for (int s = 0; s < subs; s++)
            {
                int count = r.ReadInt32();
                var idx = new int[count];
                for (int i = 0; i < count; i++) idx[i] = r.ReadInt32();
                mesh.SetTriangles(idx, s);
            }
            if (nn != nv) mesh.RecalculateNormals();
            if (nt == nv) mesh.tangents = t; else mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return Keep("mesh:" + name, mesh);
        }

        internal static Texture2D LoadTexture(string name, bool linear)
        {
            if (TryCached<Texture2D>("tex:" + name, out var cached)) return cached;
            var bytes = ReadAllBytes(name + ".png");
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear) { name = "AS1 " + name };
            if (!ImageConversion.LoadImage(tex, bytes, false)) throw new InvalidDataException(name + ".png: could not decode");
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.anisoLevel = 4;
            tex.Apply(true, true);
            return Keep("tex:" + name, tex);
        }

        internal static Sprite LoadSprite(string name)
        {
            if (TryCached<Sprite>("sprite:" + name, out var cached)) return cached;
            var bytes = ReadAllBytes(name + ".png");
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true, false) { name = "AS1 " + name };
            ImageConversion.LoadImage(tex, bytes, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.Apply(true, true);
            Keep("spritetex:" + name, tex);
            var sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
            sp.name = "AS1 " + name;
            return Keep("sprite:" + name, sp);
        }

        /// <summary>AS1 "Water distributor" / "Food distributor" material values.</summary>
        private sealed class MatSpec
        {
            public float BaseColor, NormalScale, MetallicMin, SmoothMin, SmoothMax, Coat;
        }

        private static readonly MatSpec WaterSpec = new() { BaseColor = 0.811f, NormalScale = 1.52f, MetallicMin = 0.116f, SmoothMin = 0.752f, SmoothMax = 0.873f, Coat = 0.653f };
        private static readonly MatSpec FoodSpec = new() { BaseColor = 0.802f, NormalScale = 1.0f, MetallicMin = 0f, SmoothMin = 0.654f, SmoothMax = 0.879f, Coat = 0.423f };

        /// <summary>AS1 dispenser material for <paramref name="kind"/> ("water"/"food"), rebuilt on a copy of an AS2 HDRP/Lit material.</summary>
        internal static Material BodyMaterial(Material? template, string kind)
        {
            if (TryCached<Material>("mat:" + kind, out var cached)) return cached;
            var spec = kind == "food" ? FoodSpec : WaterSpec;
            Material mat;
            if (template != null) mat = new Material(template);
            else mat = new Material(Shader.Find("HDRP/Lit"));
            mat.name = "AS1 Dispenser " + kind;

            foreach (var kw in new[] { "_DETAIL_MAP", "_EMISSIVE_COLOR_MAP", "_HEIGHTMAP", "_ALPHATEST_ON", "_SURFACE_TYPE_TRANSPARENT" })
                mat.DisableKeyword(kw);
            foreach (var kw in new[] { "_NORMALMAP", "_MASKMAP", "_NORMALMAP_TANGENT_SPACE", "_MATERIAL_FEATURE_CLEAR_COAT" })
                mat.EnableKeyword(kw);

            SetTex(mat, "_BaseColorMap", LoadTexture(kind + "_base", false));
            SetTex(mat, "_MaskMap", LoadTexture(kind + "_mask", true));
            SetTex(mat, "_NormalMap", LoadTexture(kind + "_normal", true));
            SetTex(mat, "_DetailMap", null);
            SetTex(mat, "_EmissiveColorMap", null);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(spec.BaseColor, spec.BaseColor, spec.BaseColor, 1f));
            if (mat.HasProperty("_EmissiveColor")) mat.SetColor("_EmissiveColor", Color.black);
            SetF(mat, "_NormalScale", spec.NormalScale);
            SetF(mat, "_Metallic", 0f);
            SetF(mat, "_MetallicRemapMin", spec.MetallicMin);
            SetF(mat, "_MetallicRemapMax", 1f);
            SetF(mat, "_Smoothness", 0.5f);
            SetF(mat, "_SmoothnessRemapMin", spec.SmoothMin);
            SetF(mat, "_SmoothnessRemapMax", spec.SmoothMax);
            SetF(mat, "_AORemapMin", 0f);
            SetF(mat, "_AORemapMax", 1f);
            SetF(mat, "_CoatMask", spec.Coat);
            SetF(mat, "_MaterialID", 1f);
            SetF(mat, "_SurfaceType", 0f);
            SetF(mat, "_AlphaCutoffEnable", 0f);
            SetF(mat, "_DoubleSidedEnable", 0f);
            if (mat.HasProperty("_BaseColorMap_ST")) mat.SetVector("_BaseColorMap_ST", new Vector4(1, 1, 0, 0));
            return Keep("mat:" + kind, mat);
        }

        private static void SetTex(Material m, string prop, Texture? t) { if (m.HasProperty(prop)) m.SetTexture(prop, t); }
        private static void SetF(Material m, string prop, float v) { if (m.HasProperty(prop)) m.SetFloat(prop, v); }
    }
}
