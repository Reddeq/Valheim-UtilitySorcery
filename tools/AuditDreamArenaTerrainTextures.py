"""Optional developer preview export. Requires UnityPy; no game assets are committed."""
import re
import sys
from pathlib import Path
import UnityPy
from UnityPy.helpers.ResourceReader import get_resource_data

base = Path(sys.argv[1]) / "valheim_Data/StreamingAssets/SoftRef"
entries = re.findall(r"- asset ID: (\w+)\s+bundle: (\w+)\s+path in bundle: ([^\r\n]+)", (base / "manifest_extended").read_text())
bundle = next(bundle for _, bundle, path in entries if path.endswith("/Heightmap_basematerial.mat"))
env = UnityPy.load(str(base / "Bundles" / bundle))
output = Path(__file__).resolve().parents[1] / ".tools/DreamArenaGroundPreview/NativeTextures"
output.mkdir(parents=True, exist_ok=True)
for obj in env.objects:
    if obj.type.name != "Texture2DArray":
        continue
    array = obj.read()
    if array.m_Name != "terrain_d_array":
        continue
    if (array.m_Width, array.m_Height, array.m_Depth) != (256, 256, 16):
        raise ValueError("Native terrain array changed; audit its layers before use")
    if not array.image_data:
        array.image_data = get_resource_data(array.m_StreamData.path, obj.assets_file, array.m_StreamData.offset, array.m_StreamData.size)
    for index, image in enumerate(array.images):
        image.save(output / f"layer-{index}.png")
    print("Exported native terrain_d_array: 0=grass, 3=dirt, 4=rock;", output)
    break
else:
    raise ValueError("Native terrain array not found")
