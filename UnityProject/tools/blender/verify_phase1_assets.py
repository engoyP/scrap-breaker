"""Validate exported single-mesh GLBs, binary attributes and source media."""
import hashlib
import json
import struct
from pathlib import Path

project = Path(__file__).resolve().parents[2]
assets = project / "Assets/_Project"
source = project.parent / "ArtAudio"
models = assets / "Art/Models"
expected = """Tool_Hammer Tool_CircularSaw Vehicle_DumpTrike Hub_RecyclingStation
Scrap_WoodCrate Scrap_TireStack Scrap_OilDrum Scrap_CarWreck Scrap_Generator
Pickup_MetalChunk Pickup_CircuitCore Pickup_RareGold""".split()
palette = json.loads((source / "textures/palette_map.json").read_text(encoding="utf-8-sig"))
centers = {(e["uvCenter"][0], 1 - e["uvCenter"][1]) for e in palette["entries"]}
assert len(centers) == 64


def check_model(name):
    data = (models / (name + ".glb")).read_bytes()
    magic, version, size, length, kind = struct.unpack_from("<4sIII4s", data)
    assert (magic, version, size, kind) == (b"glTF", 2, len(data), b"JSON")
    doc = json.loads(data[20:20+length])
    assert len(doc["nodes"]) == 1 and doc["nodes"][0]["mesh"] == 0
    primitive, = doc["meshes"][0]["primitives"]
    attrs = primitive["attributes"]
    pos = doc["accessors"][attrs["POSITION"]]
    low, high = pos["min"], pos["max"]
    assert all(a < b for a, b in zip(low, high))
    if name.startswith("Tool_"):
        assert all(a < 0 < b for a, b in zip(low, high))
    else:
        assert abs(low[1]) < .0001 and all(abs(low[i]+high[i]) < .0001 for i in (0, 2))
    tex = doc["accessors"][attrs["TEXCOORD_0"]]
    assert tex["count"] == pos["count"] == doc["accessors"][attrs["NORMAL"]]["count"]
    view = doc["bufferViews"][tex["bufferView"]]
    start = 28 + length + view.get("byteOffset", 0) + tex.get("byteOffset", 0)
    colors = {struct.unpack_from("<ff", data, start + i*view.get("byteStride", 8))
              for i in range(tex["count"])}
    assert len(colors) >= 2 and colors <= centers, name
    count = doc["accessors"][primitive["indices"]]["count"]
    assert count > 0 and count % 3 == 0
    print(name, count // 3, "triangles,", len(colors), "palette cells")


for model in expected:
    check_model(model)
for folder, dest in [("textures", "Art/Textures"), ("audio", "Audio")]:
    for original in (source / folder).rglob("*"):
        if original.is_file():
            copy = assets / dest / original.relative_to(source / folder)
            assert hashlib.sha256(original.read_bytes()).digest() == hashlib.sha256(copy.read_bytes()).digest()
print("Verified 12 models and byte-for-byte copies of all approved textures/audio.")
