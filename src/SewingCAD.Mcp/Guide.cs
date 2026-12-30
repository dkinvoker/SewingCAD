using SewingCAD.Core.Editing;

namespace SewingCAD.Mcp;

public static class Guide
{
    public const string Short =
        "SewingCAD: parametric sewing pattern CAD. Call get_guide first. Typical flow: new_project -> set_variable (ease etc.) -> " +
        "add_material -> insert_block, or add_piece + set_points + set_outline/set_edge -> set_markings -> add_seam -> add_accessory -> " +
        "add_instruction_step -> check_pattern -> get_fit_report -> render_preview -> export_pdf. Group edits with batch. Units: cm, y grows downward.";

    public static string Text => Body.Replace("{names}", Names);

    /// <summary>English and Polish names of what blocks and standard measurements bring into a project.</summary>
    private static string Names { get; } = string.Join(", ", NameLocalizer.Pairs
        .Where(p => ProjectTemplates.Standard.Any(m => m.Name == p.En) || p.En is "ease" or "length" or "neckW" or "armDepth" or "sleeveLen" or "pantLen" or "skirtLen" or "flare" or "dart")
        .Select(p => $"{p.En}={p.Pl}"));

    private const string Body = """
# SewingCAD for agents

## Model
- A **project** (.swcad, JSON) holds measurements, variables, profiles, materials, pieces, seams, notions (accessories),
  embroidery and step-by-step instructions. Mutating tools auto-save to the current file; the desktop app reloads it live.
- **Units are centimetres.** The drafting coordinate system is **y-down** (x to the right, y towards the hem).
- **Measurements** are body inputs. **Variables** are formulas (ease, derived widths).
- **Names follow the project's language** (`language` in get_project). Formula examples below are English; in a Polish
  project – `new_project(language: "pl")` or `open_sample(language: "pl")` – use the Polish names: {names}. Samples open in
  English unless you ask for `pl`.
- **Profiles** store measurement values for a person/size. The active profile drives evaluation and printing and wins
  over `set_measurement`, which sets the default.
- **People** the user saved in the app: `list_people`, then `apply_person(name)` drafts the open project for one of them. A size with the
  person's name is not overwritten (the profile is then "name (person)"); `unmatched` in the answer lists measurements
  with non-standard names that kept the project's values: tell the user.
- The user may edit the same file in the app: a note on a tool result says when it was reloaded.
- `undo` takes back edits; `batch` runs many edits in one call, all or nothing. A failed call changes nothing.
- `list_versions` and `restore_version` bring back an earlier saved state of the file, also from before this session.
- `set_underlay` puts a photo or scan of an existing pattern under the drawing for the user to trace (never printed).
- `notSaved` in an answer says why the file does not hold your changes; `warnings` list formulas that may have been misread.

## Fast start
`list_blocks`, then `insert_block` front and back before `sleeve`: complete pieces with numbered, labelled edges. `add_facing` makes a facing from edges of a piece, `add_shape_piece` a pocket, flap or tab from width and height (straight, pointed or rounded bottom, half on the fold).
`add_sizes` adds standard sizes (women 34-52, men XS-3XL, children or kids 80-164); choose one with `set_active_profile`. `add_waistband`, `add_slant_pocket` and `add_fly` draft and sew those parts for skirts and trousers; make the panel seams first and the waistband last.
Join them with `add_seam`, change ease and lengths with `set_variable`, reshape with set_point / set_edge.

## Formulas
Numbers, + - * / ^ %, parentheses, measurement/variable names, point coordinates `A.x`, `A.y` (same piece) or
`pieceId.A.x` (other piece). Functions: sqrt abs min max sin cos tan asin acos atan atan2 (degrees) hypot round floor
ceil pow clamp; constant `pi`. Write decimals with a point. A plain number may be given as a number. Example: x = `chest/4 + ease/4`, y = `backLength + 2`.

## Pieces
1. `add_piece(name, id)` – use short ids like `front`, `back`, `sleeve`, `collar`, `cuff`, `yoke`, `pocket`.
2. `set_points` – define named points (A, B, C... or meaningful names like `neckSide`, `shoulderTip`). Points used only
   as Bézier controls or helpers should be `construction: true` (not printed).
3. `set_outline(points)` – closed loop of straight edges in order (clockwise looks best). Then `set_edge(index, kind=
   Quadratic|Cubic, control1, control2)` for curves (armholes, necklines, crotch, hems), `seamAllowance` per edge
   (e.g. hem "3", fold edges get none automatically with `fold: true`).
4. `set_markings` – notches (points on the outline to match) and grainline (two points, usually construction points).
   Later changes: `cut_corner` takes a corner off, `add_segment(index)` inserts an edge; both keep the seams and curves of the other edges.
5. `add_segment(internal: true)` – darts, pocket placement, fold lines.
6. `set_piece_properties` – cutCount, cutOnFold, mirroredPair, material, seam allowance (default 1 cm), and 3D placement:
   region (front, back, sleeve-left, sleeve-right, collar, cuff-left, cuff-right, waistband, hood, leg-front, leg-back,
   pocket, flat), `top` = cm below the neck base where the piece top sits (waist ≈ `backLength`, so trousers and
   waistbands use top ≈ 45 for men / 41 for women; blocks set it themselves), `offset` (pockets: arc length in cm from centre front to the pocket's
   left edge; ≈ hip/2 − 16 puts a pocket on the back), `mirror`, `folded` (rib bands and cuffs folded lengthwise).

Drafting conventions the 3D preview relies on: bodices and trouser halves have the **centre line at x = 0** and the side
seam at positive x; y grows downward from the neck base (bodices) or the waist (trousers). Sleeves have the cap at the
top and the hem at the bottom. Collars are drafted as long rectangles (length = neckline).

Draft half-pieces for symmetric fronts/backs and set `cutOnFold` (centre edge with `fold: true`) or `mirroredPair`.
The 3D preview mirrors fold/pair pieces automatically.

## Seams, notions, embroidery
- A piece drawn with plain numbers: `place_piece` (region, fold, grain line), `suggest_links` + `link_piece_to_measurements`
  (keeps the drawn shape, makes it follow the sizes), `make_back_from_front`; `link_edge_to_measurement` for one edge, `set_grain`.
- `walk_seam` compares two sewn edges with their notches; `add_seam_notches` marks matching places on both.
- `add_dart`, `transfer_dart`, `slash_and_spread` – darts, moving fullness, flare, pleats; the pattern stays parametric.
- `add_seam(pieceA, edgeA, pieceB, edgeB, threadColor, topstitchRows)` – joins two edges; `moreA` / `moreB`
  (["back:0"]) continue a side on further edges (waistband to front + back). `ease` is the intended difference
  (cm or "-15%"). Give one seam per real seam, each edge in one seam only; a mirrored pair is sewn left and right
  automatically. The answer compares both lengths. Wrong edge? `update_seam` or `remove_seam`.
- Formulas can use edge lengths: `front.SH.len` is the length of the edge of piece `front` that starts at point SH.
  Draft bands and sleeve caps from them (`(front.CN.len + back.CN.len)*2*0.87`) so that every size fits.
- Trousers: the crotch is sewn front to front and back to back (the same edge on both sides), never front to back.
- `add_accessory` – buttons (count + x2,y2 to space them), zipper, ribbon, patch (with text), snap, clip, fringe, rivet,
  buckle, drawstring, lace, label, elastic (x,y → x2,y2 is the length to cut, size the width; `length` when a cord runs on through a tunnel: "140", "waist - 5"). A material
  the instructions name (elastic, interfacing) belongs on the shopping list: add the notion, or cut interfacing pieces from a
  material of fabric `interfacing`.
- `add_embroidery_stroke` (free-hand polyline) or `add_text_embroidery` (lettering/monograms).

## Instructions
`add_instruction_step(title, markdown body, pieces)` – write clear, ordered steps: cutting, interfacing, darts, shoulder
seams, collar, sleeves, side seams, hems, buttonholes, pressing. `set_step_pose` positions pieces in 3D for a step.

## Checking
`check_pattern` (all sizes: seam lengths, parts without seams, outlines, missing measurements, different allowances on sewn edges), `get_fit_report` (body against garment at chest, waist, hips, over the head and hips, in every size), `evaluate` (sizes, edge lengths), `get_piece` (one piece), `render_preview(view="pattern"|"3d")` then read the PNG,
`export_pdf` for printing (turns the paper the way that needs fewer sheets), `export_projector_pdf` for cutting with a projector, `export_dxf` for plotters and cutting machines, `export_booklet_pdf` for an illustrated sewing booklet, `export_practice_sheet` for a beginner's A4 exercise page, `get_shopping_list` for fabric lengths and notions.
Set `cutFolded` on materials that are cut folded, and `sets=2` for buttons that go on each of two cuffs. Study `list_samples` / `open_sample` (e.g. men's shirt) to copy proven drafting.
""";
}
