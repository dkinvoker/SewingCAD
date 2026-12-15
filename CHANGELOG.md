# Changelog

All notable changes to SewingCAD. Versions are `major.minor.build`; the build number is assigned by CI on every push to `main`.
The newest section is used as the GitHub release notes.

## [0.5] – 2026-12-15

### Added
- **Pen tool** (P): click to place corners, click and drag to draw smooth curves, click the first point to close the
  outline. **Draw new piece** creates an empty piece and starts the pen.
- **Block library** (*New piece from block*): parametric bodice front/back, shirt front with placket, sleeve, trouser
  front/back, skirt panel, rectangle and circle drafted from the project's measurements.
- **Edge tools**: add a point on an edge (also by double-click or a pen click), turn a line into a curve and back,
  toggle fold. Curve handles are always shown and draggable on the selected piece. New points stay parametric.
- Canvas: Space + drag to pan, V/P shortcuts, a hint for the active tool, and a "first steps" card in empty projects.
- **Sewing-book illustrations** in instructions: step drawings (right/wrong sides, right sides together, stitching
  lines with direction, pins, interfacing, fold arrows), 12 seam/hem cross-sections, machine settings cards, cutting
  plans and imported photos (JPEG/PNG). New instructions editor with a live "book page" preview; the sewing booklet
  prints the figures with numbered captions.
- All 20 samples have rewritten, detailed instructions (preparation, machine settings, numbered steps, pressing,
  tips) with about 230 figures.
- MCP tools `list_blocks`, `insert_block`, `split_edge`, `curve_edge`, `straighten_edge`, `add_step_figure`,
  `add_step_image`, `remove_step_figure` (59 tools).
- Polish identifiers in formulas (`talia`, `szerokośćPleców`); renaming a measurement or variable updates every formula.

### Changed
- In Polish, measurements and variables get Polish names (`talia`, `biodra`, `luz`…) in new projects, samples and
  blocks; *Translate names* converts an existing project.
- Every message is translated: errors, evaluation problems, drop-downs (fabrics, patterns, finishes, stitches,
  audiences, notion types).

### Fixed
- Side panels: tabs no longer wrap or get cut off, labels and inputs fit at 1280 px, panels can be resized.

## [0.4] – 2026-12-14

### Added
- **Sewing booklet PDF** (*Export → Sewing booklet*): A4 booklet with front/back 3D renders, a shopping list
  (fabric lengths, notions, thread colours), the measurements used, a **cutting plan**, the project description and
  every instruction step illustrated with its 3D step view.
- **Cutting layout**: all piece copies are laid out on the fabric width (fold pieces opened, mirrored pairs flipped);
  the fabric usage in the editor now shows the length to buy from this layout instead of a rough area estimate.
- PDF writer: embedded images; typographic quotes are printed correctly.
- MCP tools `export_booklet_pdf` and `get_shopping_list` (51 tools).
- Documentation: full README, illustrated user guide in Polish and English (`docs/`), `Development.md` with the
  architecture, file format and road map, and an agent skill for designing garments (`docs/agent-skill.md`).
- 3D preview: labelled rotation and zoom sliders; samples are listed menswear first, by difficulty.

### Fixed
- Instruction step counter did not update when a step was selected from the list.

## [0.3] – 2026-12-14

### Added
- **20 sample projects** (open them from the start page), 14 of them menswear: T-shirt, classic shirt with yoke, collar
  stand and cuffs, polo, hoodie, bomber jacket, flannel overshirt, waistcoat, tank top, chinos, five-pocket jeans,
  linen shorts, joggers, pajama pants and a workshop apron; plus an A-line skirt, silk blouse, shift dress, kids'
  T-shirt with rocket embroidery, tote bag and fringed scarf. Every sample is fully parametric (size profiles S–XL
  or 36–42), with materials, seams, notions, embroidery and illustrated step-by-step instructions in Polish.
- `tools/SampleGenerator` – the samples are generated from code (`dotnet run --project tools/SampleGenerator -- --report`
  prints seam length differences, `--render dir` writes previews).
- "Folded" piece option (rib bands, cuffs and waistbands folded lengthwise are shown at half height in 3D);
  also available as `folded` in the MCP `set_piece_properties` tool, which now validates region names.

### Changed
- 3D: tall collars fall over a stand like a real shirt or polo collar; trousers split into legs at the garment's own
  crotch point, follow slanted centre-back seams and no longer show the mannequin through the crotch; mirrored pocket
  pairs (back pockets, chest pockets) are shown on both sides.

## [0.2] – 2026-12-14

### Added
- **Interactive 3D preview tab**: the garment on a male or female mannequin built from the active measurements; drag to
  rotate, mouse wheel to zoom, arrow keys, front/side/back buttons, toggles for mannequin, seams and topstitching,
  notions and embroidery, switching measurement profile, saving a high-resolution PNG.
- **3D view of instruction steps**: each step shows only its pieces; every piece can be turned, tilted, rolled, pulled
  away from the body or shown wrong side out, so the step illustrates how pieces are put together.
- **Live reload**: when the open file is changed by another program (e.g. an AI agent using the MCP server), the editor
  reloads it automatically; with unsaved local changes it warns instead.
- Body regions in the piece panel are now localised and match the 3D renderer (left/right cuffs, leg front/back).

### Changed
- Fabric textures use a blurred level of detail when seen from far away, which removes moiré in the 3D view.

## [0.1] – 2026-12-14

First public build.

### Added
- **Parametric pattern core**: projects (`.swcad`, JSON), body measurements, variables (formulas such as `waist/4 + 2`),
  measurement profiles (people / sizes), pieces built from named points whose X/Y are formulas, straight lines,
  quadratic and cubic Bézier curves, closed outlines, internal lines, notches, grain lines, per-edge seam allowance and
  fold edges. Circular references and invalid formulas are reported.
- **Desktop editor** (Avalonia): start page with recent projects and samples, drafting canvas with zoom/pan, point/line/
  curve tools, dragging points (formulas are adjusted, not replaced), dragging pieces, undo/redo, piece/point/edge
  property panels, measurements, variables, profiles, materials (fabric type, colour, weight, prints), notions, seams with
  length check, instructions and Markdown description with live preview.
- **Printing**: 1:1 tiled PDF (A4/A3/Letter, portrait/landscape or one plotter page) with cover page, assembly map, 5 cm
  test square and labels; SVG export.
- **Polish and English** UI, switchable at runtime.
- **MCP server** (`SewingCAD.exe --mcp`) exposing every feature to AI agents (49 tools).
- **3D preview renderer** (software, no GPU required) with procedural fabric textures, stitches, notions and embroidery.
- Installer with automatic updates from GitHub Releases (Velopack), portable single-file exe, `.swcad` file association,
  clean uninstall via Windows "Apps".
- Automated tests: core unit tests and headless UI tests; CI builds, tests and publishes a release on every push to `main`.
