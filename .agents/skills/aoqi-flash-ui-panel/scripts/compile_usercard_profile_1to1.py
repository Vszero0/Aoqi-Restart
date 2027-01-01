"""Export skin 1 profile, title and stage layers from the local user card library."""
import subprocess
import swf_stage_compiler as sc


def prepare(root, specs):
    ids = iter(range(5000, 6000))

    def isolate(parent, keep, remap=None, frame=None):
        clone = next(ids)
        sc.clone_sprite(root, parent, clone, frame_idx=frame, strip_edit_text=False)
        tags = sc.find_sprite(root, clone).find("subTags")
        for tag in list(tags):
            if not tag.get("type", "").startswith("PlaceObject"):
                continue
            cid = int(tag.get("characterId", "0"))
            if cid not in keep:
                tags.remove(tag)
            elif remap and cid in remap:
                tag.set("characterId", str(remap[cid]))
        return clone

    # MyDetailInfo_1. Preserve the parent matrices for buttons and multi-frame clips.
    def info(key, *keep, remap=None):
        specs.append((key, isolate(315, keep, remap), 567.8, 54.45))

    info("profile_card", 12, 21, 22, 25, 28, 31, 37, 74, 253, 255, 260, 261, 263, 267, 295, 298)
    info("zdl_mark", 305)
    info("view_hidden", 314)
    info("eye_closed", 276)
    info("eye_open", 276, remap={276: isolate(276, [275], frame=2)})
    info("view_team", 312)
    info("view_swap", 302)
    info("foot_stands", 83)
    info("foot_star", 123)
    info("foot_book", 246, remap={246: isolate(246, [223], frame=1)})
    info("medal_trophy", 295)
    info("medal_badge", 298)

    # Omit the radial animation (#429). Flatten the star's additive blend for uGUI.
    stage = isolate(816, [424, 426, 427, 431, 432, 434, 436, 437, 442, 443, 446, 448, 449, 453])
    for tag in sc.find_sprite(root, stage).find("subTags"):
        if tag.get("characterId") == "431":
            tag.set("blendMode", "1")
            tag.find("colorTransform").set("alphaMultTerm", "180")
    specs.append(("stage_calm", stage, 0, 0))

    # Independent title list states, without the network paging controls.
    for key, cid in {
        "title_list": isolate(1326, [334, 1141, 1162, 1155, 1156]),
        "title_header": isolate(1326, [334, 1141, 1162, 1142, 1163, 1155, 1156]),
        "title_arrow": isolate(1199, [1193]),
        "title_row": isolate(1199, [1190]),
        "title_tick": isolate(1198, [1017], frame=2),
        "title_empty": isolate(1198, [334], frame=1),
        "title_detail": isolate(1189, [1179, 1181]),
        "medal_add": isolate(292, [286]),
    }.items():
        specs.append((key, cid, 200, 200))

    for key, cid in (("info", 1476), ("clothes", 1431), ("title", 1453), ("bag", 1468)):
        for frame in (1, 2):
            clone = next(ids)
            sc.clone_sprite(root, cid, clone, frame_idx=frame, strip_cids=(1190,), strip_edit_text=False)
            specs.append((f"native_{key}{frame}", clone, 909.15, 62.8))


def main():
    work = sc.ROOT / "LocalAssets/work/usercard_1to1/profile_export"
    work.mkdir(parents=True, exist_ok=True)
    src = sc.ROOT / "LocalAssets/raw/aoqi-flash/paperdoll_all_versions/usercard/usercard__skin__usercard_skin_1.swf"
    dest = sc.ROOT / "ExternalData/packs/base/paperdoll/ui/usercard/skins/skin_1"
    xml = work / "source.xml"
    subprocess.run(["java", "-jar", str(sc.FFDEC), "-swf2xml", str(src), str(xml)], check=True)
    specs = []
    results = sc.export_stage_batch(xml, work, "profile", lambda root: prepare(root, specs), specs)
    if not (dest / "skin_manifest.json").is_file():
        raise FileNotFoundError("Install the base user card pack before exporting the profile.")
    if results["profile_card"][1] != {"x": 1164, "y": 141, "w": 596, "h": 911}:
        raise ValueError("Unexpected MyDetailInfo_1 layout. Check library version and calibration.")
    for key, (sprite, rect) in results.items():
        if sprite.width <= 4 or sprite.height <= 4:
            raise ValueError(f"Missing Flash symbol for {key}")
        if key == "stage_calm":
            # The stage symbol has bleed. Pack only the calibrated Flash viewport.
            x, y = -rect["x"], -rect["y"]
            sprite = sprite.crop((x, y, x + sc.STAGE_W_2X, y + sc.STAGE_H_2X))
        sprite.save(dest / f"{key}.png")
    print(f"Packed {len(results)} profile layers in {dest}")


if __name__ == "__main__":
    main()
