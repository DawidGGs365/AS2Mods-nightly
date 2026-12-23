import sys, os, re, json, UnityPy
env = UnityPy.load(sys.argv[1]); out = sys.argv[2]; pat = re.compile(sys.argv[3], re.I)
os.makedirs(out, exist_ok=True)
mats = {}
for obj in env.objects:
    t = obj.type.name
    if t not in ("Texture2D","Material"): continue
    n = obj.peek_name()
    if not n or not pat.search(n): continue
    d = obj.read()
    if t == "Texture2D":
        d.image.save(f"{out}/{n}.png"); print("tex", n, d.m_Width, d.m_Height, d.m_TextureFormat)
    elif n in ("Border Collie A Fur","Border Collie A Skin","Border Collie A Hair Cards"):
        tt = obj.read_typetree()
        props = tt["m_SavedProperties"]
        texs = {k: v["m_Texture"]["m_PathID"] for k, v in props["m_TexEnvs"] if v["m_Texture"]["m_PathID"]}
        mats[n] = {"shader": tt["m_Shader"], "keywords": tt.get("m_ValidKeywords") or tt.get("m_ShaderKeywords"), "texs": texs,
                   "colors": {k: v for k, v in props["m_Colors"]}, "floats": {k: v for k, v in props["m_Floats"]}}
json.dump(mats, open(f"{out}/materials_A.json","w"), indent=1, default=str)
