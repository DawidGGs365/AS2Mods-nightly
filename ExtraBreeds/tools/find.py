import sys, UnityPy, re
pat = re.compile(sys.argv[2], re.I)
env = UnityPy.load(sys.argv[1])
for path, obj in env.container.items():
    if pat.search(path): print("C", obj.type.name, path)
for obj in env.objects:
    if obj.type.name in ("Material","Texture2D","Mesh","GameObject","SkinnedMeshRenderer"):
        try: n = obj.peek_name()
        except Exception: continue
        if n and pat.search(n): print(obj.type.name, obj.path_id, n)
