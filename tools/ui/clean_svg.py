#!/usr/bin/env python3
"""Clean Penpot SVG exports so Godot (ThorVG) renders them like Penpot does.

Usage: python tools/ui/clean_svg.py [icon dir ...]
Default dirs: client/assets/icons/goods and client/assets/icons/ui (relative to the repo root).

What it does, in place:
- removes the `frame-background` rect (no fill, renders black in ThorVG)
- removes elements hidden with `display: none`
- inlines CSS `style="..."` declarations as presentation attributes
- converts rgb(r, g, b) colours to #rrggbb
- drops invisible leaf shapes (no fill and no stroke after inheritance) and empty groups
- strips Penpot ids and classes
- UI icons (files named ui_*.svg): every non-black paint becomes #FFFFFF so the client can tint
  them by colour replacement or modulate. Goods icons keep their colours.

Also writes a `<file>.import` next to each SVG with importer "keep", so Godot exports the SVG
source as is and the client rasterises it at the exact pixel size it needs (UiIcons.cs).
The script is idempotent.
"""

from __future__ import annotations

import re
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

SVG_NS = "http://www.w3.org/2000/svg"
XLINK_NS = "http://www.w3.org/1999/xlink"
ET.register_namespace("", SVG_NS)
ET.register_namespace("xlink", XLINK_NS)

SHAPES = {"path", "rect", "circle", "ellipse", "line", "polyline", "polygon"}
PAINT_ATTRS = ("fill", "stroke")
DROP_ATTRS = {"id", "class", "width", "height", "rx", "ry"}  # width/height/rx/ry only dropped on <g>
RGB_RE = re.compile(r"rgba?\(\s*(\d+)\s*,\s*(\d+)\s*,\s*(\d+)\s*(?:,\s*([\d.]+)\s*)?\)")

IMPORT_KEEP = '[remap]\n\nimporter="keep"\n'


def local(tag: str) -> str:
    return tag.split("}", 1)[1] if "}" in tag else tag


def to_hex(value: str) -> str:
    m = RGB_RE.fullmatch(value.strip())
    if not m:
        return value.strip()
    r, g, b = (int(m.group(i)) for i in (1, 2, 3))
    return f"#{r:02x}{g:02x}{b:02x}"


def inline_style(el: ET.Element) -> None:
    style = el.attrib.pop("style", None)
    if not style:
        return
    for decl in style.split(";"):
        if ":" not in decl:
            continue
        key, val = (s.strip() for s in decl.split(":", 1))
        if key:
            el.set(key, val)


def is_hidden(el: ET.Element) -> bool:
    return el.get("display", "").strip() == "none" or "frame-background" in el.get("class", "").split()


def clean(el: ET.Element, inherited: dict[str, str], ui_icon: bool) -> bool:
    """Cleans el in place. Returns False when el should be removed."""
    inline_style(el)
    if is_hidden(el):
        return False
    tag = local(el.tag)
    for attr in PAINT_ATTRS:
        if attr in el.attrib:
            el.set(attr, to_hex(el.get(attr, "")))
            if ui_icon and el.get(attr) not in ("none", "#000000", "transparent"):
                el.set(attr, "#ffffff")
    for attr in list(el.attrib):
        if attr in ("id", "class"):
            del el.attrib[attr]
        elif tag == "g" and attr in DROP_ATTRS:
            del el.attrib[attr]

    state = dict(inherited)
    for attr in PAINT_ATTRS:
        if attr in el.attrib:
            state[attr] = el.get(attr, "")

    if tag in SHAPES:
        fill = state.get("fill", "#000000")
        stroke = state.get("stroke", "none")
        invisible = fill in ("none", "transparent") and stroke in ("none", "transparent", "")
        return not invisible

    for child in list(el):
        if not clean(child, state, ui_icon):
            el.remove(child)
    if tag == "g" and len(el) == 0:
        return False
    return True


def collapse_groups(el: ET.Element) -> None:
    """Replaces attribute-free <g> wrappers by their children (keeps paint inheritance intact)."""
    for child in list(el):
        collapse_groups(child)
    i = 0
    while i < len(el):
        child = el[i]
        if local(child.tag) == "g" and not child.attrib:
            el.remove(child)
            for j, grand in enumerate(list(child)):
                el.insert(i + j, grand)
            continue
        i += 1


def process(path: Path) -> None:
    ui_icon = path.name.startswith("ui_")
    tree = ET.parse(path)
    root = tree.getroot()
    for attr in ("id", "class"):
        root.attrib.pop(attr, None)
    for child in list(root):
        if not clean(child, {"fill": root.get("fill", "#000000")}, ui_icon):
            root.remove(child)
    collapse_groups(root)
    text = ET.tostring(root, encoding="unicode", short_empty_elements=True)
    # The identity matrix Penpot writes on every shape is noise.
    text = text.replace(' transform="matrix(1.000000, 0.000000, 0.000000, 1.000000, 0.000000, 0.000000)"', "")
    path.write_text(text + "\n", encoding="utf-8")
    path.with_name(path.name + ".import").write_text(IMPORT_KEEP, encoding="utf-8")


def main(argv: list[str]) -> int:
    repo = Path(__file__).resolve().parents[2]
    dirs = [Path(a) for a in argv] or [repo / "client/assets/icons/goods", repo / "client/assets/icons/ui"]
    count = 0
    for d in dirs:
        for svg in sorted(d.glob("*.svg")):
            process(svg)
            count += 1
    print(f"cleaned {count} svg files")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
