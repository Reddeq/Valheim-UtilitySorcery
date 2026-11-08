"""Audit the installed candle prefab used by Dreams; requires UnityPy, exports no assets."""
import sys
from pathlib import Path
import UnityPy

base = Path(sys.argv[1]) / "valheim_Data/StreamingAssets/SoftRef"
lines = (base / "manifest_extended").read_text().splitlines()
asset_path = "Assets/GameElements/Pieces/Candle_resin.prefab"
index = next(i for i, line in enumerate(lines) if line.strip() == "path in bundle: " + asset_path)
bundle = lines[index - 1].split(":", 1)[1].strip()
env = UnityPy.load(str(base / "Bundles" / bundle))
root = next(pointer.read() for name, pointer in env.container.items() if name.lower() == asset_path.lower())

def children(obj):
    transform = next(entry.component.read() for entry in obj.m_Component if entry.component.type.name == "Transform")
    return {child.read().m_GameObject.read().m_Name: child.read().m_GameObject.read() for child in transform.m_Children}

branches = children(root)
assert {"full", "high"}.issubset(branches)
high = children(branches["high"])
fire = high["vfx"]
assert {entry.component.type.name for entry in fire.m_Component} == {"Transform", "ParticleSystem", "ParticleSystemRenderer"}
particle = next(e.component.read_typetree() for e in fire.m_Component if e.component.type.name == "ParticleSystem")
assert particle["looping"] and particle["playOnAwake"]
light = next(e.component.read_typetree() for e in high["Point Light"].m_Component if e.component.type.name == "Light")
assert light["m_Enabled"] and light["m_Intensity"] > 0 and light["m_Range"] > 0
assert "stack" in children(branches["full"])
print("Verified Candle_resin full mesh, looped vanilla flame (no scripts/colliders) and enabled vanilla point light.")
print("Light: intensity=" + str(light["m_Intensity"]) + ", range=" + str(light["m_Range"]))
