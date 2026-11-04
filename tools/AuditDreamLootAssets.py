"""Read installed vanilla metadata; never export or commit game assets. Requires UnityPy."""
import re
import sys
from pathlib import Path
import UnityPy

base = Path(sys.argv[1]) / "valheim_Data/StreamingAssets/SoftRef"
names = set(sys.argv[2:])
entries = re.findall(r"- asset ID: (\w+)\s+bundle: (\w+)\s+path in bundle: ([^\r\n]+)", (base / "manifest_extended").read_text())
found = {}
for _, bundle, path in entries:
    if Path(path).stem in names and path.endswith(".prefab"):
        found[Path(path).stem] = (bundle, path)
missing = names - found.keys()
if missing:
    raise ValueError("Missing vanilla prefabs: " + ", ".join(sorted(missing)))
environment = None
last_bundle = None
for name in sorted(names, key=lambda n: (found[n][0], n)):
    bundle, path = found[name]
    if bundle != last_bundle:
        environment = UnityPy.load(str(base / "Bundles" / bundle))
        last_bundle = bundle
    env = environment
    root = next(p.read() for key, p in env.container.items() if key.lower() == path.lower())
    tree = root.m_Component
    components = []
    for component in tree:
        obj = component.component.read()
        if component.component.type.name == "MonoBehaviour":
            data = component.component.read_typetree()
            if "m_itemData" in data:
                shared = data["m_itemData"]["m_shared"]
                components.append({k: shared.get(k) for k in ("m_name", "m_itemType", "m_maxQuality", "m_maxStackSize", "m_food", "m_maxDurability", "m_durabilityPerLevel")})
            if "m_items" in data and "m_name" in data:
                components.append({"trader": data["m_name"]})
    print(name, path, components, flush=True)
