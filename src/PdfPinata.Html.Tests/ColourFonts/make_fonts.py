"""Writes the colour fonts of the tests beside itself. Needs fontTools: python make_fonts.py

Every glyph is a few rectangles. A glyph is 1000 units wide, and what it paints stands on the
baseline inside that width. U+E000 onwards have no meaning of their own.

PinataColourV0    COLR version 0, two CPAL palettes. Palette 0 is red, green, blue. Palette 1 is
                  yellow, magenta, cyan.
                  U+1F600  palette entry 0 as a square, with a smaller square in the text colour
                           (entry 0xFFFF) over it. The glyph itself has no outline.
                  U+1F601  two halves, entries 1 and 2. The glyph itself is a full square.
                  a        an ordinary glyph, in the same font
                  b        the two halves again, for words with a colour glyph in them
PinataColourV1    COLR version 1, one palette: red, green, blue.
                  U+1F600  linear gradient, red to blue from left to right
                  U+1F601  radial gradient, red at the middle to blue at the edge
                  U+1F602  a green square, moved right and shrunk by a transform
                  U+1F603  composite: blue multiplied over a red square
PinataSbix        sbix: U+1F600 is a red PNG of 16 by 16 pixels, and a blue one for half the size. No outline.
PinataCbdt        CBDT and CBLC, and no glyf: U+1F600 is the same PNG.
PinataSvg         OpenType SVG: U+1F600 is a blue square in SVG and a square outline.
PinataHostile     COLR version 1 that is too much to draw.
                  U+E000  layers that are their own list, 200 at each of the levels
                  U+E001  one glyph with 5000 layers of an outline of 200 lines (COLR version 0 records)
                  U+E002  composites that cut each other to shape, many levels deep
PinataHostileShapes   COLR version 1: U+E000 is a composite deep in a glyph, cut to a paint that is two of
                  itself at each of the 64 levels. U+E001 is 3000 squares, each moved 60 times, which is
                  nearly as much as one glyph may ask for.
PinataHostilePicture  sbix: U+E000 is a PNG whose header says 8000 by 8000 pixels.
PinataHostileSvg  OpenType SVG. Each glyph has a grey square outline.
                  U+E000  an SVG image in the drawing, with text in this font: U+E000 again
                  U+E001  a style of 100,000 brackets
                  U+E002  a path of 10,000 lines, 1000 times
                  U+E003  masks that each show the next one twice
                  U+E004  a blue square, a style sheet and an image that are elsewhere
PinataBroken      sbix: U+1F600 has data that is no image, and no outline.
PinataProfilePng, PinataProfileJpeg and PinataProfileSvg   U+1F600 is a red PNG, a JPEG in four inks or a blue
                  square in SVG, with a colour profile that says it has 32 million tags and has none.
"""
import struct
import zlib
from base64 import b64encode
from pathlib import Path

from fontTools.colorLib.builder import buildCOLR, buildCPAL
from fontTools.fontBuilder import FontBuilder
from fontTools.pens.ttGlyphPen import TTGlyphPen
from fontTools.ttLib import newTable
from fontTools.ttLib.tables import otTables as ot
from fontTools.ttLib.tables.sbixGlyph import Glyph as SbixGlyph
from fontTools.ttLib.tables.sbixStrike import Strike

HERE = Path(__file__).parent


def rectangle(*boxes):
    pen = TTGlyphPen(None)
    for left, bottom, right, top in boxes:
        pen.moveTo((left, bottom))
        pen.lineTo((left, top))
        pen.lineTo((right, top))
        pen.lineTo((right, bottom))
        pen.closePath()
    return pen.glyph()


FULL = (100, 0, 900, 800)


def build(name, outlines, cmap, outline_tables=True):
    order = [".notdef", "space", *outlines]
    builder = FontBuilder(1000, isTTF=True)
    builder.setupGlyphOrder(order)
    builder.setupCharacterMap({32: "space", **cmap})
    glyphs = {".notdef": rectangle((100, 0, 900, 700), (200, 100, 800, 600)), "space": rectangle()}
    glyphs.update({glyph: rectangle(*boxes) for glyph, boxes in outlines.items()})
    builder.setupGlyf(glyphs)
    metrics = {glyph: (1000, getattr(builder.font["glyf"][glyph], "xMin", 0)) for glyph in order}
    metrics["space"] = (500, 0)
    builder.setupHorizontalMetrics(metrics)
    builder.setupHorizontalHeader(ascent=800, descent=-200)
    family = "Pinata " + name
    builder.setupNameTable({"familyName": family, "styleName": "Regular", "psName": "Pinata" + name.replace(" ", ""),
                            "copyright": "Made for the tests of PdfPinata.Html. No rights reserved (CC0-1.0)."})
    builder.setupOS2(sTypoAscender=800, sTypoDescender=-200, sTypoLineGap=0, usWinAscent=800, usWinDescent=200)
    builder.setupPost()
    return builder


def save(builder, file):
    font = builder.font
    font.recalcTimestamp = False
    font["head"].created = font["head"].modified = 0
    font.save(HERE / file)


def png(width, height, rgba, profile=None):
    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data))
    rows = b"".join(b"\0" + bytes(rgba) * width for _ in range(height))
    header = struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0)
    described = b"" if profile is None else chunk(b"iCCP", b"p\0\0" + zlib.compress(profile))
    return b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header) + described + chunk(b"IDAT", zlib.compress(rows, 9)) + chunk(b"IEND", b"")


RED_PNG = png(16, 16, (255, 0, 0, 255))
PALETTE = [(1, 0, 0, 1), (0, 1, 0, 1), (0, 0, 1, 1)]


def version0():
    builder = build("Colour V0", {"smile": [], "halves": [FULL], "a": [(200, 0, 800, 500)], "square": [FULL],
                                  "small": [(300, 200, 700, 600)], "left": [(100, 0, 500, 800)], "right": [(500, 0, 900, 800)]},
                    {0x1F600: "smile", 0x1F601: "halves", ord("a"): "a", ord("b"): "halves"})
    builder.setupCOLR({"smile": [("square", 0), ("small", 0xFFFF)], "halves": [("left", 1), ("right", 2)]}, version=0)
    builder.setupCPAL([PALETTE, [(1, 1, 0, 1), (1, 0, 1, 1), (0, 1, 1, 1)]])
    save(builder, "PinataColourV0.ttf")


def solid(entry, alpha=1.0):
    return {"Format": ot.PaintFormat.PaintSolid, "PaletteIndex": entry, "Alpha": alpha}


def shaped(glyph, paint):
    return {"Format": ot.PaintFormat.PaintGlyph, "Glyph": glyph, "Paint": paint}


def line(*stops):
    return {"Extend": "pad", "ColorStop": [{"StopOffset": at, "PaletteIndex": entry, "Alpha": 1.0} for at, entry in stops]}


def version1():
    builder = build("Colour V1", {"linear": [FULL], "radial": [FULL], "moved": [FULL], "multiplied": [FULL], "square": [FULL]},
                    {0x1F600: "linear", 0x1F601: "radial", 0x1F602: "moved", 0x1F603: "multiplied"})
    builder.setupCOLR({
        "linear": shaped("square", {"Format": ot.PaintFormat.PaintLinearGradient, "ColorLine": line((0, 0), (1, 2)),
                                    "x0": 100, "y0": 0, "x1": 900, "y1": 0, "x2": 100, "y2": 800}),
        "radial": shaped("square", {"Format": ot.PaintFormat.PaintRadialGradient, "ColorLine": line((0, 0), (1, 2)),
                                    "x0": 500, "y0": 400, "r0": 0, "x1": 500, "y1": 400, "r1": 400}),
        "moved": {"Format": ot.PaintFormat.PaintTransform, "Paint": shaped("square", solid(1)),
                  "Transform": (0.5, 0, 0, 0.5, 450, 0)},
        "multiplied": {"Format": ot.PaintFormat.PaintComposite, "CompositeMode": "multiply",
                       "SourcePaint": shaped("square", solid(2, 0.5)), "BackdropPaint": shaped("square", solid(0))},
    }, version=1)
    builder.setupCPAL([PALETTE])
    save(builder, "PinataColourV1.ttf")


def sbix(name, file, pictures, character=0x1F600, kind="png "):
    builder = build(name, {"smile": []}, {character: "smile"})
    table = newTable("sbix")
    for size, data in pictures.items():
        strike = Strike(ppem=size, resolution=72)
        strike.glyphs["smile"] = SbixGlyph(glyphName="smile", graphicType=kind, imageData=data, originOffsetX=size // 10, originOffsetY=0)
        table.strikes[size] = strike
    builder.font["sbix"] = table
    save(builder, file)


def cbdt():
    builder = build("Cbdt", {"smile": []}, {0x1F600: "smile"})
    font = builder.font
    glyph = font.getGlyphID("smile")
    # Image format 17: small metrics, the length of the PNG and the PNG.
    image = struct.pack(">BBbbB", 16, 16, 2, 16, 20) + struct.pack(">I", len(RED_PNG)) + RED_PNG
    line_metrics = struct.pack(">bbBbbbbbbbbb", 16, -4, 20, 1, 0, 0, 0, 0, 0, 0, 0, 0)
    # One index subtable of format 1 for one glyph: two offsets into CBDT, which starts with 4 bytes.
    subtable = struct.pack(">HHI", 1, 17, 4) + struct.pack(">II", 0, len(image))
    array = struct.pack(">HHI", glyph, glyph, 8) + subtable
    size = struct.pack(">IIII", 8 + 48, len(array), 1, 0) + line_metrics * 2 + struct.pack(">HHBBBb", glyph, glyph, 20, 20, 32, 1)
    for tag, data in (("CBLC", struct.pack(">HHI", 3, 0, 1) + size + array), ("CBDT", struct.pack(">HH", 3, 0) + image)):
        table = newTable(tag)
        table.decompile = None
        from fontTools.ttLib.tables.DefaultTable import DefaultTable
        raw = DefaultTable(tag)
        raw.data = data
        font.tables[tag] = raw
    for tag in ("glyf", "loca"):
        del font[tag]
    # As in the emoji font of Google, the only map is one of format 12.
    font["cmap"].tables = [table for table in font["cmap"].tables if table.format == 12]
    font.sfntVersion = "\0\1\0\0"
    font["maxp"].tableVersion = 0x00005000
    save(builder, "PinataCbdt.ttf")


def svg():
    svg_font("Svg", "PinataSvg.ttf", {0x1F600: '<rect id="GLYPH" x="100" y="-800" width="800" height="800" fill="#00f"/>'})


def svg_font(name, file, drawings):
    builder = build(name, {"smile" if len(drawings) == 1 else f"g{code:x}": [FULL] for code in drawings},
                    {code: "smile" if len(drawings) == 1 else f"g{code:x}" for code in drawings})
    table = newTable("SVG ")
    table.docList = []
    for code, drawing in drawings.items():
        glyph = builder.font.getGlyphID(builder.font.getBestCmap()[code])
        table.docList.append((f'<svg xmlns="http://www.w3.org/2000/svg">{drawing}</svg>'.replace("GLYPH", f"glyph{glyph}"), glyph, glyph))
    builder.font["SVG "] = table
    table.compressed = len(drawings) > 1
    save(builder, file)


def hostile_svg():
    itself = b64encode(b'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 50 50"><text y="30" font-family="Pinata Hostile Svg">&#xE000;</text></svg>').decode()
    square = 'x="100" y="-800" width="800" height="800"'
    lines = "M0 0" + "".join(f"L{x % 800} {-(x * 7 % 800)}" for x in range(10000))
    many = '<use href="#p"/>' * 1000
    masks = "".join(f'<mask id="m{n}"><rect {square} fill="#fff" mask="url(#m{n + 1})"/><rect {square} fill="#fff" mask="url(#m{n + 1})"/></mask>' for n in range(40))
    svg_font("Hostile Svg", "PinataHostileSvg.ttf", {
        0xE000: f'<image id="GLYPH" {square} href="data:image/svg+xml;base64,{itself}"/>',
        0xE001: f'<rect id="GLYPH" {square} style="width: {"calc(" * 100000}1px{")" * 100000}"/>',
        0xE002: f'<defs><path id="p" d="{lines}"/></defs><g id="GLYPH">{many}</g>',
        0xE003: f'<defs>{masks}</defs><rect id="GLYPH" {square} mask="url(#m0)"/>',
        0xE004: f'<style>@import "http://elsewhere.test/a.css";</style><g id="GLYPH"><image {square} href="http://elsewhere.test/b.png"/><rect {square} fill="#00f"/></g>',
    })


def hostile_shapes():
    builder = build("Hostile Shapes", {"deep": [FULL], "twice": [FULL], "square": [FULL], "busy": [FULL]}, {0xE000: "deep", 0xE001: "busy"})
    paint = {"Format": ot.PaintFormat.PaintComposite, "CompositeMode": "src_in", "SourcePaint": shaped("square", solid(0)),
             "BackdropPaint": {"Format": ot.PaintFormat.PaintColrGlyph, "Glyph": "twice"}}
    moved = shaped("square", solid(0))
    for _ in range(58):
        paint, moved = ({"Format": ot.PaintFormat.PaintTranslate, "Paint": p, "dx": 0, "dy": 0} for p in (paint, moved))
    colr = buildCOLR({"deep": paint, "twice": {"Format": ot.PaintFormat.PaintColrLayers, "Layers": [solid(0), solid(1)]},
                      "busy": {"Format": ot.PaintFormat.PaintColrLayers, "Layers": [moved, solid(1)]}},
                     version=1, glyphMap=builder.font.getReverseGlyphMap())
    itself = next(r for r in colr.table.BaseGlyphList.BaseGlyphPaintRecord if r.BaseGlyph == "twice").Paint
    layers = colr.table.LayerList.Paint
    layers[itself.FirstLayerIndex:itself.FirstLayerIndex + 2] = [itself, itself]
    busy = next(r for r in colr.table.BaseGlyphList.BaseGlyphPaintRecord if r.BaseGlyph == "busy").Paint
    moved = layers[busy.FirstLayerIndex]
    squares = ot.Paint()
    squares.Format, squares.FirstLayerIndex, squares.NumLayers = ot.PaintFormat.PaintColrLayers, len(layers), 250
    layers += [moved] * 250 + [squares] * 12
    busy.FirstLayerIndex, busy.NumLayers = squares.FirstLayerIndex + 250, 12
    colr.table.LayerList.LayerCount = len(layers)
    builder.font["COLR"] = colr
    builder.font["CPAL"] = buildCPAL([PALETTE])
    save(builder, "PinataHostileShapes.ttf")


def hostile():
    layered = ["many", "cut"]
    builder = build("Hostile", {"loop": [FULL], "many": [FULL], "cut": [FULL], "square": [FULL], "busy": [(x, 0, x + 5, 5) for x in range(0, 500, 10)]},
                    {0xE000: "loop", 0xE001: "many", 0xE002: "cut"})
    cut = shaped("square", solid(0))
    for _ in range(30):
        cut = {"Format": ot.PaintFormat.PaintComposite, "CompositeMode": "src_atop", "SourcePaint": cut,
               "BackdropPaint": {"Format": ot.PaintFormat.PaintColrLayers,
                                 "Layers": [shaped("square", solid(0)), shaped("square", solid(1))]}}
    colr = buildCOLR({"loop": {"Format": ot.PaintFormat.PaintColrLayers, "Layers": [solid(0), solid(1)]}, "cut": cut},
                     version=1, glyphMap=builder.font.getReverseGlyphMap())
    # The builder cannot express a list of layers that holds itself, so it is written into what it built.
    root = next(r for r in colr.table.BaseGlyphList.BaseGlyphPaintRecord if r.BaseGlyph == "loop").Paint
    itself = ot.Paint()
    itself.Format = ot.PaintFormat.PaintColrLayers
    itself.FirstLayerIndex, itself.NumLayers = root.FirstLayerIndex, 200
    layers = colr.table.LayerList.Paint
    layers[root.FirstLayerIndex:root.FirstLayerIndex + 2] = [itself] * 200
    root.NumLayers = 200
    colr.table.LayerList.LayerCount = len(layers)
    for record in colr.table.BaseGlyphList.BaseGlyphPaintRecord:
        paint = record.Paint
        if record.BaseGlyph == "cut":
            shift(paint, root.FirstLayerIndex, 198)
    layer = ot.LayerRecord()
    layer.LayerGlyph, layer.PaletteIndex = "busy", 0
    base = ot.BaseGlyphRecord()
    base.BaseGlyph, base.FirstLayerIndex, base.NumLayers = "many", 0, 5000
    colr.table.BaseGlyphRecordArray = ot.BaseGlyphRecordArray()
    colr.table.BaseGlyphRecordArray.BaseGlyphRecord = [base]
    colr.table.BaseGlyphRecordCount = 1
    colr.table.LayerRecordArray = ot.LayerRecordArray()
    colr.table.LayerRecordArray.LayerRecord = [layer] * 5000
    colr.table.LayerRecordCount = 5000
    builder.font["COLR"] = colr
    builder.font["CPAL"] = buildCPAL([PALETTE])
    save(builder, "PinataHostile.ttf")


def profiles():
    claims = bytes(128) + struct.pack(">I", 32_000_000) + bytes(8)

    def segment(marker, data):
        return struct.pack(">BBH", 0xFF, marker, len(data) + 2) + data
    inks = b"\xff\xd8" + segment(0xE2, b"ICC_PROFILE\0\1\1" + claims) + segment(0xDB, b"\0" + b"\x08" * 64) \
        + segment(0xC0, bytes([8, 0, 8, 0, 8, 4, 1, 0x11, 0, 2, 0x11, 0, 3, 0x11, 0, 4, 0x11, 0])) \
        + segment(0xC4, bytes([0, 1, 1, *bytes(14), 7, 8])) + segment(0xC4, bytes([16, 1, *bytes(15), 0])) \
        + segment(0xDA, bytes([4, 1, 0, 2, 0, 3, 0, 4, 0, 0, 63, 0])) + bytes.fromhex("7f4fe9fd3fbfffd9")
    sbix("Profile Png", "PinataProfilePng.ttf", {20: png(16, 16, (255, 0, 0, 255), claims)})
    sbix("Profile Jpeg", "PinataProfileJpeg.ttf", {20: inks}, kind="jpg ")
    svg_font("Profile Svg", "PinataProfileSvg.ttf", {0x1F600: f'<color-profile name="p" href="data:;base64,{b64encode(claims).decode()}"/>'
                                                     '<rect id="GLYPH" x="100" y="-800" width="800" height="800" fill="#00f"/>'})


def shift(paint, after, by):
    """Moves the references to layers that followed the ones that were made longer."""
    if paint.Format == ot.PaintFormat.PaintColrLayers:
        if paint.FirstLayerIndex > after:
            paint.FirstLayerIndex += by
    for name in ("Paint", "SourcePaint", "BackdropPaint"):
        if hasattr(paint, name):
            shift(getattr(paint, name), after, by)


if __name__ == "__main__":
    version0()
    version1()
    sbix("Sbix", "PinataSbix.ttf", {10: png(8, 8, (0, 0, 255, 255)), 20: RED_PNG})
    sbix("Broken", "PinataBroken.ttf", {20: b"this is no image"})
    # Only the header counts here. The data is that of the small picture.
    header = struct.pack(">IIBBBBB", 8000, 8000, 8, 6, 0, 0, 0)
    sbix("Hostile Picture", "PinataHostilePicture.ttf", {20: RED_PNG[:16] + header + struct.pack(">I", zlib.crc32(b"IHDR" + header)) + RED_PNG[33:]}, 0xE000)
    cbdt()
    svg()
    hostile()
    hostile_shapes()
    hostile_svg()
    profiles()
