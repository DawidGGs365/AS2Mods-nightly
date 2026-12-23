# Usage: prefab_tree.py <bundle> <container path regex> -> prints GameObject tree + components of matching prefabs
import sys, re, UnityPy
env = UnityPy.load(sys.argv[1]); pat = re.compile(sys.argv[2], re.I)
def comp_names(go):
    out = []
    for c in go.m_Components:
        try:
            o = c.deref() if hasattr(c, "deref") else c.component.deref()
            t = o.type.name
            if t == "MonoBehaviour":
                try:
                    mb = o.read(); s = mb.m_Script.read(); t = s.m_ClassName
                except Exception: t = "MB?"
            if t not in ("Transform",): out.append(t)
        except Exception: pass
    return out
def walk(tr, depth):
    go = tr.m_GameObject.read()
    print("  " * depth + go.m_Name, comp_names(go))
    for ch in tr.m_Children: walk(ch.read(), depth + 1)
for path, obj in env.container.items():
    if not pat.search(path): continue
    print("=====", path, obj.type.name)
    if obj.type.name == "GameObject":
        go = obj.read()
        for c in go.m_Components:
            o = (c.deref() if hasattr(c, "deref") else c.component.deref())
            if o.type.name == "Transform": walk(o.read(), 0); break
