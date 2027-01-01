"""Export the single-player ball selector from Flash battle/catch_res (2016111199956718)."""
import os
import subprocess
import sys
import tempfile
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parents[4]
sys.path.insert(0, str(ROOT / ".agents/skills/aoqi-flash-ui-panel/scripts"))
import swf_stage_compiler as swf

SOURCE = ROOT / "LocalAssets/raw/aoqi-flash/ui_panels/collection_probe/battle__catch_res.swf"
OUT = ROOT / "ExternalData/packs/base/ui/collection/capture"


def prepare(root):
    def trim_shape(shape, first_text):
        records = root.find(f"./tags/item[@shapeId='{shape}']/shapes/shapeRecords")
        if records[first_text].get("stateNewStyles") != "true":
            raise ValueError(f"Unexpected catch_res shape {shape}")
        del records[first_text:-1]
        return records

    # CatchPanelRes. Remove the pickup title and the bottom tab under "pick all".
    # Close the same horizontal edge on the stroke and both fills, in twips.
    frame = trim_shape(60, 132)
    for start, length in ((85, 11308), (34, 11590), (9, 11590)):
        frame[start].set("deltaX", str(length))
        del frame[start + 1:start + 7]

    # Keep the original active card and gold footer, without pickup fields.
    trim_shape(100, 92)
    trim_shape(115, 50)
    swf.strip_sprite_children(root, 121, keep_only_frame=1)
    # Frame 2 contains the inactive card. Preserve its nested scale and edge glow.
    swf.strip_sprite_children(root, 129, strip_cids={128})
    swf.clone_sprite(root, 130, 150, frame_idx=2)
    swf.strip_sprite_children(root, 130, strip_cids={102, 104, 105, 107, 108, 110}, keep_only_frame=1)


def slice_panel(image, size, padding):
    """Resize only the plain spans between the original Flash decorations."""
    w, h = size
    side, top, bottom = padding
    result = Image.new("RGBA", size)

    def cell(width, height, ix, iy):
        x = (0, side, width - side, width)
        y = (0, top, height - bottom, height)
        return x[ix], y[iy], x[ix + 1], y[iy + 1]

    for ix in range(3):
        for iy in range(3):
            x, y, right, lower = cell(w, h, ix, iy)
            tile = image.crop(cell(*image.size, ix, iy))
            result.paste(tile.resize((right - x, lower - y), Image.Resampling.LANCZOS), (x, y))
    return result


def main():
    if sys.platform == "darwin":
        java = next((ROOT / "LocalAssets/tools/jdk").glob("*/Contents/Home/bin/java"), None)
        if java:
            os.environ["PATH"] = str(java.parent) + os.pathsep + os.environ["PATH"]
        options = os.environ.get("JAVA_TOOL_OPTIONS", "")
        if "-Dapple.awt.UIElement=true" not in options:
            os.environ["JAVA_TOOL_OPTIONS"] = (options + " -Dapple.awt.UIElement=true").strip()
    with tempfile.TemporaryDirectory() as tmp:
        xml = Path(tmp) / "catch.xml"
        subprocess.run(["java", "-jar", str(swf.FFDEC), "-swf2xml", str(SOURCE), str(xml)], check=True)
        parts = swf.export_stage_batch(xml, tmp, "capture", prepare, [
            ("frame", 60, 100, 0), ("selected", 130, 480, 280), ("idle", 150, 480, 280)
        ])
        OUT.mkdir(parents=True, exist_ok=True)
        for name, (image, rect) in parts.items():
            if name == "frame":
                image = slice_panel(image, (2080, 415), (110, 177, 98)).resize((1664, 332), Image.Resampling.LANCZOS)
            else:
                image = slice_panel(image, (225, 270), (62, 82, 85)).resize((180, 216), Image.Resampling.LANCZOS)
            image.save(OUT / f"{name}.png")
            print(name, rect, "->", image.size)


if __name__ == "__main__":
    main()
