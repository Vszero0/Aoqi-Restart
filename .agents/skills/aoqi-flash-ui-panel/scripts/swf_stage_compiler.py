# -*- coding: utf-8 -*-
"""Reusable 2-Frame Stage-Space 0.00px SWF-to-UGUI Calibration Compiler for Aoqi-Restart.

Preserves 100% of official Flash container scale/flip matrices and extracts exact
tight-cropped 2x PNG sprites (on 1920x1120 canvas = 2x 960x560 Flash stage) with
exact (x, y, w, h) coordinates.
"""
import copy
import pathlib
import shutil
import subprocess
import xml.etree.ElementTree as ET
from PIL import Image, ImageDraw

ROOT = pathlib.Path(__file__).resolve().parents[4]
FFDEC = ROOT / "LocalAssets" / "tools" / "ffdec" / "ffdec.jar"

STAGE_W_TWIPS = 960 * 20
STAGE_H_TWIPS = 560 * 20
STAGE_W_2X = 1920
STAGE_H_2X = 1120


def trim_rgba(im):
    bb = im.getbbox()
    return im.crop(bb) if bb else im


def make_calib_shape_xml(shape_id):
    return ET.fromstring(f'''
    <item type="DefineShape3Tag" shapeId="{shape_id}">
      <shapeBounds type="RECT" Xmin="0" Xmax="{STAGE_W_TWIPS}" Ymin="0" Ymax="{STAGE_H_TWIPS}" nbits="16"/>
      <shapes type="SHAPEWITHSTYLE" numFillBits="1" numLineBits="0">
        <fillStyles type="FILLSTYLEARRAY">
          <fillStyles>
            <item type="FILLSTYLE" fillStyleType="0">
              <color type="RGBA" red="1" green="1" blue="1" alpha="1"/>
            </item>
          </fillStyles>
        </fillStyles>
        <lineStyles type="LINESTYLEARRAY"><lineStyles/></lineStyles>
        <shapeRecords>
          <item type="StyleChangeRecord" stateNewStyles="false" stateLineStyle="false" stateFillStyle1="true" stateFillStyle0="false" stateMoveTo="true" moveDeltaX="0" moveDeltaY="0" fillStyle1="1"/>
          <item type="StraightEdgeRecord" generalLineFlag="false" vertLineFlag="false" deltaX="10" deltaY="0"/>
          <item type="StraightEdgeRecord" generalLineFlag="false" vertLineFlag="true" deltaX="0" deltaY="10"/>
          <item type="StraightEdgeRecord" generalLineFlag="false" vertLineFlag="false" deltaX="-10" deltaY="0"/>
          <item type="StraightEdgeRecord" generalLineFlag="false" vertLineFlag="true" deltaX="0" deltaY="-10"/>
          <item type="StyleChangeRecord" stateNewStyles="false" stateLineStyle="false" stateFillStyle1="false" stateFillStyle0="false" stateMoveTo="true" moveDeltaX="{STAGE_W_TWIPS - 10}" moveDeltaY="{STAGE_H_TWIPS - 10}"/>
          <item type="StraightEdgeRecord" generalLineFlag="false" vertLineFlag="false" deltaX="10" deltaY="0"/>
          <item type="StraightEdgeRecord" generalLineFlag="false" vertLineFlag="true" deltaX="0" deltaY="10"/>
          <item type="StraightEdgeRecord" generalLineFlag="false" vertLineFlag="false" deltaX="-10" deltaY="0"/>
          <item type="StraightEdgeRecord" generalLineFlag="false" vertLineFlag="true" deltaX="0" deltaY="-10"/>
          <item type="EndShapeRecord"/>
        </shapeRecords>
      </shapes>
    </item>''')


def make_stage_wrapper_sprite(sprite_id, calib_shape_id, target_cid, stage_x, stage_y):
    tx = int(round(stage_x * 20))
    ty = int(round(stage_y * 20))
    return ET.fromstring(f'''
    <item type="DefineSpriteTag" spriteId="{sprite_id}" frameCount="2">
      <subTags>
        <item type="PlaceObject2Tag" placeFlagHasClipActions="false" placeFlagHasClipDepth="false" placeFlagHasName="false" placeFlagHasRatio="false" placeFlagHasColorTransform="false" placeFlagHasMatrix="true" placeFlagHasCharacter="true" placeFlagMove="false" depth="1" characterId="{calib_shape_id}">
          <matrix type="MATRIX" hasScale="false" hasRotate="false" translateX="0" translateY="0"/>
        </item>
        <item type="ShowFrameTag"/>
        <item type="RemoveObject2Tag" depth="1"/>
        <item type="PlaceObject2Tag" placeFlagHasClipActions="false" placeFlagHasClipDepth="false" placeFlagHasName="false" placeFlagHasRatio="false" placeFlagHasColorTransform="false" placeFlagHasMatrix="true" placeFlagHasCharacter="true" placeFlagMove="false" depth="2" characterId="{target_cid}">
          <matrix type="MATRIX" hasScale="false" hasRotate="false" translateX="{tx}" translateY="{ty}"/>
        </item>
        <item type="ShowFrameTag"/>
        <item type="EndTag"/>
      </subTags>
    </item>''')


def find_sprite(root, sprite_id):
    for el in root.iter():
        if el.attrib.get("type") == "DefineSpriteTag" and int(el.attrib["spriteId"]) == sprite_id:
            return el
    return None


def strip_sprite_children(root, sprite_id, strip_names=(), strip_cids=(), keep_only_names=None,
                          strip_edit_text=True, keep_only_frame=None, remap_cids=None):
    edit_text_ids = set()
    if strip_edit_text:
        for el in root.iter():
            if el.attrib.get("type") == "DefineEditTextTag":
                cid = el.attrib.get("characterID") or el.attrib.get("characterId")
                if cid:
                    edit_text_ids.add(str(cid))

    el = find_sprite(root, sprite_id)
    if el is None:
        return
    sub = el.find("subTags")
    if sub is None:
        return

    if keep_only_frame is not None:
        active = {}
        cur_frame = 1
        for child in list(sub):
            t = child.attrib.get("type", "")
            if t in ("PlaceObject2Tag", "PlaceObject3Tag"):
                d = int(child.attrib["depth"])
                move = child.attrib.get("placeFlagMove") == "true"
                has_ch = child.attrib.get("placeFlagHasCharacter") == "true"
                if move and not has_ch and d in active:
                    mat = child.find("matrix")
                    if mat is not None:
                        old_m = active[d].find("matrix")
                        if old_m is not None:
                            active[d].remove(old_m)
                        active[d].append(copy.deepcopy(mat))
                else:
                    c = copy.deepcopy(child)
                    c.attrib["placeFlagMove"] = "false"
                    active[d] = c
            elif t in ("RemoveObject2Tag", "RemoveObjectTag"):
                d = int(child.attrib["depth"])
                active.pop(d, None)
            elif t == "ShowFrameTag":
                if cur_frame == keep_only_frame:
                    break
                cur_frame += 1
        sub.clear()
        for d in sorted(active.keys()):
            sub.append(active[d])
        sub.append(ET.fromstring('<item type="ShowFrameTag"/>'))
        sub.append(ET.fromstring('<item type="EndTag"/>'))
        el.attrib["frameCount"] = "1"

    for child in list(sub):
        if child.attrib.get("type") in ("PlaceObject2Tag", "PlaceObject3Tag"):
            nm = child.attrib.get("name", "")
            ch = child.attrib.get("characterId", "")
            if keep_only_names is not None:
                if nm not in keep_only_names:
                    sub.remove(child)
                    continue
            elif (nm and nm in strip_names) or (ch and int(ch) in strip_cids) or (ch in edit_text_ids):
                sub.remove(child)
                continue
            if remap_cids and ch and int(ch) in remap_cids:
                child.attrib["characterId"] = str(remap_cids[int(ch)])


def clone_sprite(root, src_cid, new_cid, frame_idx=None, strip_names=(), strip_cids=(),
                 keep_only_names=None, strip_edit_text=True, remap_cids=None):
    tags = root.find("tags")
    src_el = None
    insert_idx = 0
    for idx, el in enumerate(list(tags)):
        if el.attrib.get("type") == "DefineSpriteTag" and int(el.attrib["spriteId"]) == src_cid:
            src_el = el
            insert_idx = idx + 1
            break
    if src_el is None:
        raise RuntimeError(f"Sprite {src_cid} not found")
    cloned = copy.deepcopy(src_el)
    cloned.attrib["spriteId"] = str(new_cid)
    tags.insert(insert_idx, cloned)
    strip_sprite_children(
        root, new_cid,
        strip_names=strip_names,
        strip_cids=strip_cids,
        keep_only_names=keep_only_names,
        strip_edit_text=strip_edit_text,
        keep_only_frame=frame_idx,
        remap_cids=remap_cids,
    )


def export_stage_batch(xml_path, work_dir, batch_name, prepare_fn, specs, zoom=2):
    """Place each spec (key, target_cid, stage_x, stage_y) on 2-frame calibrated 960x560 stage,
    export via FFDec at zoom=2 (1920x1120), and return {key: (cropped_PIL, {'x','y','w','h'})}."""
    work_dir = pathlib.Path(work_dir)
    work_dir.mkdir(parents=True, exist_ok=True)
    tree = ET.parse(xml_path)
    root = tree.getroot()
    if prepare_fn:
        prepare_fn(root)

    tags = root.find("tags")
    max_id = 2000
    for el in tags:
        for attr in ("spriteId", "shapeId", "characterId", "characterID", "buttonId"):
            v = el.attrib.get(attr)
            if v and v.isdigit():
                max_id = max(max_id, int(v))

    calib_id = max_id + 10
    end_idx = len(tags) - 1
    for i, el in enumerate(tags):
        if el.attrib.get("type") == "EndTag":
            end_idx = i
            break
    tags.insert(end_idx, make_calib_shape_xml(calib_id))
    end_idx += 1

    wrapper_ids = {}
    next_id = calib_id + 1
    for key, cid, sx, sy in specs:
        wid = next_id
        next_id += 1
        wrapper_ids[key] = wid
        tags.insert(end_idx, make_stage_wrapper_sprite(wid, calib_id, cid, sx, sy))
        end_idx += 1

    out_xml = work_dir / f"batch_{batch_name}.xml"
    out_swf = work_dir / f"batch_{batch_name}.swf"
    out_dir = work_dir / f"out_{batch_name}"
    if out_dir.exists():
        shutil.rmtree(out_dir)
    out_dir.mkdir(parents=True, exist_ok=True)

    tree.write(out_xml, encoding="utf-8", xml_declaration=True)
    res = subprocess.run(
        ["java", "-Xmx1024m", "-jar", str(FFDEC), "-xml2swf", str(out_xml), str(out_swf)],
        stdout=subprocess.PIPE, stderr=subprocess.PIPE,
    )
    if res.returncode != 0:
        raise RuntimeError(f"xml2swf failed for {batch_name}: {res.stderr.decode('utf-8', 'replace')[:500]}")

    sel = ",".join(str(w) for w in wrapper_ids.values())
    res2 = subprocess.run(
        ["java", "-Xmx1024m", "-jar", str(FFDEC), "-zoom", str(zoom), "-format", "sprite:png",
         "-selectid", sel, "-export", "sprite", str(out_dir), str(out_swf)],
        stdout=subprocess.PIPE, stderr=subprocess.PIPE,
    )
    if res2.returncode != 0:
        raise RuntimeError(f"ffdec export failed for {batch_name}: {res2.stderr.decode('utf-8', 'replace')[:500]}")

    results = {}
    for key, wid in wrapper_ids.items():
        fp1 = out_dir / f"DefineSprite_{wid}" / "1.png"
        fp2 = out_dir / f"DefineSprite_{wid}" / "2.png"
        if not fp1.exists() or not fp2.exists():
            raise FileNotFoundError(f"Missing exported {key} -> {fp1} / {fp2}")
        calib_im = Image.open(fp1).convert("RGBA")
        cbb = calib_im.getbbox()
        ox, oy = (cbb[0], cbb[1]) if cbb else (0, 0)
        im = Image.open(fp2).convert("RGBA")
        bb = im.getbbox()
        if bb is None:
            results[key] = (Image.new("RGBA", (4, 4), (0, 0, 0, 0)), {"x": 0, "y": 0, "w": 4, "h": 4})
        else:
            x0, y0, x1, y1 = bb
            results[key] = (im.crop(bb), {"x": x0 - ox, "y": y0 - oy, "w": x1 - x0, "h": y1 - y0})
    return results


def dump_sprite_tree(xml_path, sprite_ids, max_frame=2):
    """Diagnostic helper: print exact child positions, scales, and DefineEditText rects."""
    root = ET.parse(xml_path).getroot()
    ed = {}
    for el in root.iter():
        if el.attrib.get("type") == "DefineEditTextTag":
            cid = el.attrib.get("characterID") or el.attrib.get("characterId")
            b = el.find("bounds")
            rect = (int(b.attrib["Xmin"]) / 20, int(b.attrib["Ymin"]) / 20,
                    int(b.attrib["Xmax"]) / 20, int(b.attrib["Ymax"]) / 20) if b is not None else None
            ed[cid] = (el.attrib.get("initialText", "")[:50], el.attrib.get("fontHeight", ""), rect)

    for sid in sprite_ids:
        print(f"=== Sprite {sid} ===")
        el = find_sprite(root, sid)
        if el is None:
            print("  (not found)")
            continue
        print("  frameCount=", el.attrib.get("frameCount"))
        f = 1
        for ch in el.find("subTags"):
            t = ch.attrib.get("type")
            if t == "ShowFrameTag":
                f += 1
                if f > max_frame:
                    break
            elif t in ("PlaceObject2Tag", "PlaceObject3Tag"):
                m = ch.find("matrix")
                tx = int(m.attrib.get("translateX", 0)) / 20.0 if m is not None else 0.0
                ty = int(m.attrib.get("translateY", 0)) / 20.0 if m is not None else 0.0
                sx = float(m.attrib.get("scaleX", 1.0)) if (m is not None and m.attrib.get("hasScale") == "true") else 1.0
                sy = float(m.attrib.get("scaleY", 1.0)) if (m is not None and m.attrib.get("hasScale") == "true") else 1.0
                cid = ch.attrib.get("characterId")
                nm = ch.attrib.get("name", "")
                extra = f" EDIT={ed[cid]}" if cid in ed else ""
                print(f"  F{f} d={ch.attrib.get('depth')} cid={cid} name={nm} pos=({tx:.2f},{ty:.2f}) sc=({sx:.3f},{sy:.3f}){extra}")


def paste_rect(canvas, img_path, rect, preserve_aspect=False):
    im = Image.open(img_path).convert("RGBA")
    tw, th = int(rect["w"]), int(rect["h"])
    if preserve_aspect:
        sc = min(tw / max(1, im.width), th / max(1, im.height))
        nw, nh = max(1, int(round(im.width * sc))), max(1, int(round(im.height * sc)))
        im = im.resize((nw, nh), Image.LANCZOS)
        canvas.paste(im, (int(rect["x"]) + (tw - nw) // 2, int(rect["y"]) + (th - nh) // 2), im)
    else:
        if im.size != (tw, th):
            im = im.resize((tw, th), Image.LANCZOS)
        canvas.paste(im, (int(rect["x"]), int(rect["y"])), im)
