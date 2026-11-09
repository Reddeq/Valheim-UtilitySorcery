"""Inspect installed vanilla Dreams enemies/exit props without exporting game assets. Requires UnityPy."""
import json
import re
import sys
from pathlib import Path
import UnityPy

base = Path(sys.argv[1]) / "valheim_Data/StreamingAssets/SoftRef"
catalogs = Path(__file__).resolve().parents[1] / "assets/dreams"
names = {e["prefab"] for file in ("enemies.json", "exit_props.json")
         for e in json.loads((catalogs / file).read_text())["entries"]}
names.update(("Greyling_ragdoll", "Neck_Ragdoll"))
names.update(sys.argv[2:])
manifest_text = (base / "manifest_extended").read_text()
manifest = re.findall(r"- asset ID: (\w+)\s+bundle: (\w+)\s+path in bundle: ([^\r\n]+)",
                      manifest_text)
found = {Path(path).stem: (bundle, path) for _, bundle, path in manifest
         if path.endswith(".prefab") and Path(path).stem in names}
if names - found.keys():
    raise ValueError("Missing prefabs: " + str(sorted(names - found.keys())))
dependencies = set()
for bundle, _ in found.values():
    match = re.search(r"^- bundle: " + re.escape(bundle) + r"\n  dependencies: *\n(.*?)(?=^- bundle:|^assets:|\Z)", manifest_text, re.M | re.S)
    if match:
        dependencies.update(re.findall(r"^  - (\w+)", match[1], re.M))
scripts = {}
for dependency in sorted(dependencies, key=lambda b: (base / "Bundles" / b).stat().st_size):
    env = UnityPy.load(str(base / "Bundles" / dependency))
    scripts.update({o.path_id: o.read().m_ClassName for o in env.objects if o.type.name == "MonoScript"})
    if {"Humanoid", "CharacterDrop", "Piece", "Ragdoll", "MonsterAI"}.issubset(set(scripts.values())):
        break

for name in sorted(names):
    bundle, path = found[name]
    env = UnityPy.load(str(base / "Bundles" / bundle))
    root = next(p.read() for key, p in env.container.items() if key.lower() == path.lower())
    details, seen, effects = [], set(), []

    def visit(obj, prefix=""):
        key = (id(obj.object_reader.assets_file), obj.object_reader.path_id)
        if key in seen:
            return
        seen.add(key)
        for entry in obj.m_Component:
            component = entry.component.read()
            kind = entry.component.type.name
            if kind == "MonoBehaviour":
                data = entry.component.read_typetree()
                kind = scripts[data["m_Script"]["m_PathID"]]
                info = {"object": prefix + obj.m_Name, "script": kind}
                for field in ("m_name", "m_drops", "m_dropItems", "m_items", "m_health", "m_pathAgentType", "m_deathEffects"):
                    if field in data:
                        info[field] = str(data[field])[:1000]
                details.append(info)
                for effect in data.get("m_deathEffects", {}).get("m_effectPrefabs", []):
                    reference = effect["m_prefab"]
                    if reference["m_PathID"]:
                        if reference["m_FileID"]:
                            raise ValueError("Death effect requires an external bundle audit: " + name)
                        effects.append(component.object_reader.assets_file.objects[reference["m_PathID"]].read())
            elif kind == "MeshFilter":
                details.append({"object": prefix + obj.m_Name, "mesh": True})
        transform = next(e.component.read() for e in obj.m_Component if e.component.type.name == "Transform")
        for child in transform.m_Children:
            visit(child.read().m_GameObject.read(), prefix + obj.m_Name + "/")

    visit(root)
    for effect in effects:
        visit(effect, "death/")
    print(json.dumps({"prefab": name, "path": path, "details": details}, ensure_ascii=False), flush=True)

env = UnityPy.load(str(Path(sys.argv[1]) / "valheim_Data/globalgamemanagers"))
layers = next(o.read_typetree()["layers"] for o in env.objects if o.type.name == "TagManager")
physics = next(o.read_typetree() for o in env.objects if o.type.name == "PhysicsManager")
matrix = physics["m_LayerCollisionMatrix"]
assert all(not matrix[layers.index("piece_nonsolid")] & (1 << layers.index(character))
           for character in ("character", "character_net", "character_ghost", "character_noenv"))
print(json.dumps({"exit_layer": "piece_nonsolid", "blocks_characters": False,
                  "queries_hit_triggers": physics["m_QueriesHitTriggers"]}), flush=True)
