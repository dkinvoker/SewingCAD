---
name: sewingcad-garment-design
description: Design sewing patterns with the SewingCAD MCP server – clothes, bags, toys, costumes and home textiles. Use it when the user wants to sew, draft, grade or alter a pattern or write sewing instructions, also in Polish (wykrój, szycie, uszyć, rozmiar, spódnica, spodnie, koszula, sukienka, bluza, torba, maskotka, przebranie).
---

# Designing garments with SewingCAD

Use this skill when the user asks to design, draft, grade, modify or document a garment or sewn accessory and the
`sewingcad` MCP server is available (tools such as `new_project`, `set_points`, `render_preview`, `insert_block`,
`add_step_figure`).
If these tools are missing, the server is not connected: in SewingCAD open the start page, ⚙ Settings, copy the MCP
configuration into the agent's settings (`SewingCAD.exe --mcp`) and restart the agent.

## Workflow

1. **Start**: call `get_guide` once – it has the coordinates, formulas, drafting conventions and tool details; this
   file does not repeat them. For a garment or object that exists among the samples, call `list_samples` and
   `open_sample(id, savePath, language)` (e.g. `mens-shirt`, `mens-jeans`, `mens-hoodie`, `womens-a-line-skirt`,
   `tote-bag`) and either adapt it or study its pieces with `get_piece` – proven drafting is better than inventing from
   scratch. Otherwise `new_project(path, name, audience, language)`. Always give a file path so the work is saved (and
   the open editor reloads it live). Existing files are only replaced with `overwrite: true`; a mistake is taken back
   with `undo`. Use `language: "pl"` for a Polish user, both for samples and new projects: texts, measurements and
   variables are then Polish (`klatka`, `talia`, `biodra`, `luz`; `get_guide` lists the pairs).
2. **Measurements**: keep the standard measurements; set the user's values with `set_measurement` or add a profile per
   person/size with `set_profile` + `set_active_profile`. For grading, `add_sizes("women"|"men"|"children", ["36","38"])` adds
   standard sizes with all body measurements; then `set_active_profile` to draft and print one of them. Put ease, lengths and derived sizes into **variables**
   (`set_variable`, e.g. `q = chest/4 + ease`) so the pattern stays parametric.
   To sew for somebody the user saved in the app ("My measurements"), use `list_people` and `apply_person(name)` instead
   of typing their values.
3. **Pieces**: when a basic shape fits, start from blocks: `list_blocks`, then `insert_block` (`bodice-front`,
   `bodice-back`, `shirt-front`, `sleeve` (after the bodice), `trouser-front`, `trouser-back`, `skirt`, `skirt-back`,
   `circle-skirt-full` / `-three-quarter` / `-half` / `-quarter`, `rectangle`, `circle`). The answer
   lists the numbered edges for `add_seam`. Adjust their variables and points instead of drafting from zero. Pockets,
   flaps, tabs and bag panels: `add_shape_piece` (width × height, bottom straight, pointed or rounded, half on the
   fold). `set_edge_length` gives a straight edge an exact length or a formula.
   Otherwise draft half pieces with the **centre line at x = 0** (side seam at positive x, y down from the neck
   base or waist). Use `set_points` with formulas only (never hard-code sizes that depend on the body), `set_outline`,
   then `set_edge` for curves (necklines, armholes, crotch, hems) and fold edges, per-edge seam allowances (hems 2–4 cm),
   `set_markings` for notches and the grainline, `add_segment(internal: true)` for darts, pockets, fold lines.
   Set `cutCount`, `cutOnFold` / `mirroredPair` and 3D placement with `set_piece_properties` (region, top, offset,
   folded for rib bands/cuffs/waistbands; blocks hang at the right height by themselves, elsewhere waist ≈ 45 cm below the neck base for men, 41 for women).
   Not a garment (bag, pouch, pillow, toy, blanket)? `set_project_info(kind: "object")`: no mannequin, a piece cut 2×
   is front + back, only listed seams are sewn (same edge = front↔back, two edges of one piece = boxed corner),
   handles get region `strap` with `offset` = distance of the ends from the middle.
   A piece drafted with plain numbers (traced, copied) becomes a pattern with `place_piece` (region, fold, grain line),
   `link_piece_to_measurements` (its shape stays, other sizes follow; see `suggest_links`, one edge: `link_edge_to_measurement`)
   and `make_back_from_front`. `walk_seam` shows how two sewn edges and their notches meet, `add_seam_notches` marks both.
   To change one corner or edge of a finished outline use `cut_corner` or `add_segment(index)`: seams, curves and allowances of the
   other edges stay.
   **Assistants** (they follow every size and sew what they make): `add_waistband` for the waist edges (darts closed, overlap,
   notches, button), `add_slant_pocket` for the corner of waist and side (opening, facing, two bags), `add_fly` for the centre front
   of a pair (facing, shield, topstitching, zip), `add_zip` for a concealed zip in the side or centre seam (a piece on the fold
   becomes a pair). Order: seams of the panels, pocket, fly or zip, then waistband with the edges `front:…`, `pocketfacing:…`,
   `back:…`; it opens where the zip is (read `warning`). Each adds an illustrated step at its place in the sewing order: write your
   other steps with their `seams` set, and adjust these instead of writing them again.
   A pocket drafted by hand: cut the corner off the front, let the facing reach 3 cm under it, put the facing in the same region as
   the front and let the side and waist seams run over front *and* facing; bags get region `flat`.
   Trousers: sew the crotch as two seams, front centre ↔ front centre and back centre ↔ back centre (same edge of the
   pair), not front ↔ back. A hood can be shown down with `set_project_info(hoodDown: true)`.
4. **Materials & notions**: `add_material` (fabric type, colour, print, g/m², width, `cutFolded` when the instructions fold the fabric; `foldLayout`
   `half` or `middle` = both selvedges to the middle – the text of the cutting step must say the same; `get_shopping_list` tells how
   the fabric is laid and when it is shorter opened flat), `set_piece_properties(materialId)`;
   `add_accessory` for buttons (use `count` with x2/y2 to space them), zippers, rivets, patches, drawstrings, elastic, labels…
5. **Seams**: `add_seam` for every seam with thread colour and topstitching rows; `moreA` / `moreB` continue a side on
   further edges (waistband to front + back), `ease` is an intended difference (cm or `-15%`). Draft bands and sleeve
   caps from edge lengths (`front.SH.len`). The answer compares the two lengths; correct a wrong seam with `update_seam`
   (edges, ease, thread) or `remove_seam` instead of adding another – an edge is sewn once. Then run `check_pattern`: it must report no issues in any size.
   Run `get_fit_report` too: nothing may be `TooTight` or `TooSmall` in any size, and the ease must suit the garment.
   `fits: "unknown"` means that something could not be measured (the notes say what is missing, usually a side seam or a zip).
6. **Embroidery**: `add_text_embroidery` for lettering/monograms, `add_embroidery_stroke` for shapes (satin, chain,
   stem, running, cross, french-knot, fill). Coordinates are piece cm.
7. **Instructions**: `draft_instructions` writes a first version from the seams (reorder and rewrite it; `complete: true` keeps
   existing steps and adds only what is missing), or `add_instruction_step` in sewing order (cutting & interfacing → darts/pockets → shoulders →
   collar/neckline → sleeves → side seams → closures → hems → finishing). Write Markdown with concrete measurements,
   list the pieces of each step and use `set_step_pose` to turn or pull pieces away when it clarifies the step.
   Fill the project description (`set_project_info`) with materials, quantities and fitting notes.
8. **Check visually**: `render_preview(path, view="pattern")` and `render_preview(path, view="3d", angle=20 / 200)` and look at
   the PNG images; fix gaps, overlaps or wrong placements before finishing. `check_pattern` must report no issues.
9. **Deliver**: `save_project`; `export_pdf` (1:1 tiled pattern for the chosen profile, or `nested=true` for all sizes on one sheet), `export_projector_pdf` (cutting with a projector), `export_dxf` (plotters, cutting machines), `export_practice_sheet` (first stitches for a beginner), `export_booklet_pdf`
   (illustrated booklet with cutting plan and shopping list) and `get_shopping_list` when the user wants to buy
   materials. Tell the user where the files are and which measurements/profile were used.

## Working with the tools

- Group edits with `batch`: `[{"tool": "set_point", "args": {…}}, …]` is applied completely or not at all.
- `get_project` is a short overview, `get_piece` one piece in full; `detail: "full"` returns everything and is long.
- `duplicate_piece` copies a piece with its notions and embroidery; `turn_piece` flips it or rotates it by 90° and keeps
  its formulas. Turn a piece only when the user asks: the 3D view expects the hem of a garment piece at the bottom, so only
  `flip-horizontal` keeps it right.
- A failed call returns `ok: false` with the reason and changes nothing; `problems` lists formulas that do not work yet.
- A note that the file "was changed outside this session" means the user edited it in the app: read the pieces again
  before you go on. Never overwrite the user's version without asking.

## Rules of thumb

- Ease (per quarter of the chest): T-shirt 2–3 cm, shirt 4 cm, hoodie 6 cm, jacket 6–7 cm, close-fitting 0–1 cm.
- Armhole depth ≈ chest/8 + 12…15 cm; neck width ≈ neck/6 + 1…2 cm; front neck depth ≈ neck width + 1…3 cm.
- Trouser length = inseam + rise; front crotch extension ≈ hip/16, back ≈ hip/8.
- Prefer formulas that reference points (`NS.x + shoulder`, `back.SH.y`) so edits propagate.
- Write user-facing text (names, instructions) in the user's language; SewingCAD supports Polish and English.
