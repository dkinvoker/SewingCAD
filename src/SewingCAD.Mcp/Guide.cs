namespace SewingCAD.Mcp;

public static class Guide
{
    public const string Short =
        "SewingCAD: parametric sewing pattern CAD. Call get_guide first. Typical flow: new_project -> set_variable (ease etc.) -> " +
        "add_material -> add_piece + set_points + set_outline/add_segment/set_edge -> set_markings -> add_seam -> add_accessory / " +
        "add_embroidery_stroke -> add_instruction_step -> evaluate -> render_preview -> export_pdf. Units: cm, y grows downward.";

    public const string Text = """
# SewingCAD for agents

## Model
- A **project** (.swcad, JSON) holds measurements, variables, profiles, materials, pieces, seams, notions (accessories),
  embroidery and step-by-step instructions. Mutating tools auto-save to the current file; the desktop app reloads it live.
- **Units are centimetres.** The drafting coordinate system is **y-down** (x to the right, y towards the hem).
- **Measurements** are body inputs (chest, waist, hip, neck, shoulder, backWidth, backLength, armLength, upperArm, wrist,
  inseam, thigh, rise, head, height). **Variables** are formulas (ease, derived widths).
- **Profiles** store measurement values for a person/size. The active profile drives evaluation and printing.

## Formulas
Numbers, + - * / ^ %, parentheses, measurement/variable names, point coordinates `A.x`, `A.y` (same piece) or
`pieceId.A.x` (other piece). Functions: sqrt abs min max sin cos tan asin acos atan atan2 (degrees) hypot round floor
ceil pow clamp; constant `pi`. Example: x = `chest/4 + ease/4`, y = `backLength + 2`.

## Pieces
1. `add_piece(name, id)` – use short ids like `front`, `back`, `sleeve`, `collar`, `cuff`, `yoke`, `pocket`.
2. `set_points` – define named points (A, B, C... or meaningful names like `neckSide`, `shoulderTip`). Points used only
   as Bézier controls or helpers should be `construction: true` (not printed).
3. `set_outline(points)` – closed loop of straight edges in order (clockwise looks best). Then `set_edge(index, kind=
   Quadratic|Cubic, control1, control2)` for curves (armholes, necklines, crotch, hems), `seamAllowance` per edge
   (e.g. hem "3", fold edges get none automatically with `fold: true`).
4. `set_markings` – notches (points on the outline to match) and grainline (two points, usually construction points).
5. `add_segment(internal: true)` – darts, pocket placement, fold lines.
6. `set_piece_properties` – cutCount, cutOnFold, mirroredPair, material, seam allowance (default 1 cm), and 3D placement:
   region (front, back, sleeve-left, sleeve-right, collar, cuff-left, cuff-right, waistband, hood, leg-front, leg-back,
   pocket, flat), `top` = cm below the neck base where the piece top sits (waist ≈ `backLength`, so trousers and
   waistbands use top ≈ 45 for men / 41 for women), `offset` (pockets: arc length in cm from centre front to the pocket's
   left edge; ≈ hip/2 − 16 puts a pocket on the back), `mirror`, `folded` (rib bands and cuffs folded lengthwise).

Drafting conventions the 3D preview relies on: bodices and trouser halves have the **centre line at x = 0** and the side
seam at positive x; y grows downward from the neck base (bodices) or the waist (trousers). Sleeves have the cap at the
top and the hem at the bottom. Collars are drafted as long rectangles (length = neckline).

Draft half-pieces for symmetric fronts/backs and set `cutOnFold` (centre edge with `fold: true`) or `mirroredPair`.
The 3D preview mirrors fold/pair pieces automatically.

## Seams, notions, embroidery
- `add_dart`, `transfer_dart`, `slash_and_spread` – darts, moving fullness, flare, pleats; the pattern stays parametric.
- `add_seam(pieceA, edgeA, pieceB, edgeB, threadColor, topstitchRows)` – joins two edges; `moreA` / `moreB`
  (["back:0"]) continue a side on further edges (waistband to front + back). `ease` is the intended difference
  (cm or "-15%"). Give one seam per real seam; a mirrored pair is sewn left and right automatically.
- Formulas can use edge lengths: `front.SH.len` is the length of the edge of piece `front` that starts at point SH.
  Draft bands and sleeve caps from them (`(front.CN.len + back.CN.len)*2*0.87`) so that every size fits.
- `add_accessory` – buttons (count + x2,y2 to space them), zipper, ribbon, patch (with text), snap, clip, fringe, rivet,
  buckle, drawstring, lace, label.
- `add_embroidery_stroke` (free-hand polyline) or `add_text_embroidery` (lettering/monograms).

## Instructions
`add_instruction_step(title, markdown body, pieces)` – write clear, ordered steps: cutting, interfacing, darts, shoulder
seams, collar, sleeves, side seams, hems, buttonholes, pressing. `set_step_pose` positions pieces in 3D for a step.

## Checking
`check_pattern` (all sizes: seam lengths, outlines, missing measurements), `evaluate` (sizes, edge lengths), `render_preview(view="pattern"|"3d")` then read the PNG,
`export_pdf` for printing, `export_projector_pdf` for cutting with a projector, `export_dxf` for plotters and cutting machines, `export_booklet_pdf` for an illustrated sewing booklet, `get_shopping_list` for fabric lengths and notions. Study `list_samples` / `open_sample` (e.g. men's shirt) to copy proven drafting.
""";
}
