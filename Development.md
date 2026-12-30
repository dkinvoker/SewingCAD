# Development

## Architecture

```
src/
  SewingCAD.Core   – everything that is not UI (AOT-friendly, no dependencies)
    Expressions/   formula parser & evaluator (+ - * / % ^, functions in degrees, comma decimals)
    Model/         Project, Piece, PatternPoint, Segment, Material, Seam, Accessory, Embroidery, InstructionStep
    Evaluation/    ProjectEvaluator: lazy scope with cycle detection → EvaluatedProject (points, edges, seam & cut lines)
    Editing/       ProjectEditor (validated edit operations shared by UI and MCP), templates, FormulaMath
    Export/        PatternRenderer → Drawing → SvgExporter / PdfWriter / PrintExporter (tiled 1:1),
                   CuttingLayout + BillOfMaterials, BookletExporter (illustrated A4 booklet)
    Drape/         cloth simulation: Mannequin (SDF body + mesh), PieceMesher (Delaunay), GarmentLayout (initial
                   placement by region), GarmentDrape (seam inference, XPBD solver, collisions, cache)
    Rendering/     BodyModel (proportions from measurements), Scene + GarmentScene (materials, decals, accessories),
                   SoftwareRenderer (PBR rasteriser), GarmentRenderer (public API), FabricLibrary (CC0 fabric maps in
                   Assets/Fabrics), OverlayCanvas (decals), StrokeFont, RasterImage (+PNG)
    IO/            ProjectSerializer (System.Text.Json source generation), AppSettings, SampleLibrary (embedded samples),
                   ProjectSnapshot (undo steps that share the pictures), VersionHistory (last 20 saves, app data folder)
  SewingCAD.Mcp    – MCP server (stdio) exposing the editor operations as tools; `SewingCAD.exe --mcp [file]`
  SewingCAD.App    – Avalonia desktop app (MVVM, CommunityToolkit.Mvvm), Velopack updates, file association
tests/
  SewingCAD.Core.Tests  – xUnit v3 (formulas, evaluation, editing, IO, export, samples, 3D smoke tests)
  SewingCAD.UI.Tests    – Avalonia headless tests (also produce the screenshots in docs/images)
tools/
  Thumbnails            – draws the 3D pictures of the samples for the start page; run after every change of the samples:
                          `dotnet run -c Release --project tools/Thumbnails`
  SampleGenerator       – builds samples/*.swcad from C# (`-- --report` prints seam lengths, `--render dir` previews)
                          and samples/en/*.json: the English texts from tools/SampleGenerator/English/*.txt (=== Polish,
                          --- English; names.txt for variables). A sample with a text missing there gets no companion.
```

The UI never edits the model directly: all changes go through `EditorViewModel.Apply`, which snapshots the project for
undo/redo, re-evaluates and refreshes the views. The MCP server uses the same `ProjectEditor` operations and saves the
file after each change; the editor watches the open file and reloads it, so an agent and a person can work together.

### 3D preview
1. **Mannequin** – `Mannequin` builds a signed distance field from `BodyModel` (lofted torso, glutes, chest, round-cone
   limbs blended with smooth unions), samples it on a 0.8 cm grid (trilinear value + gradient for collisions) and
   meshes it with surface nets. It is cached per set of measurements.
2. **Pieces** – `PieceMesher` triangulates each piece (boundary samples per edge, triangular lattice inside,
   Bowyer–Watson, smoothing) at ~1.5 cm. `GarmentLayout` wraps the piece coordinates on the body by region as the
   starting shape (torso by arc length, sleeves around the arm, trouser legs, collars, cuffs, hood, scarf).
3. **Sewing** – `GarmentDrape.BuildSeams` sews fold edges, the project's seams (one-to-one or spread over mirrored
   copies, grown along continuing edges), then infers missing seams: `Zip` (free edges whose corners already meet),
   orphan bands/collars/cuffs (best matching free opening) and `Touch` (edges lying on each other). Bands, cuffs and
   collars are then re-placed as a continuation of the edge they are sewn to. `ClosesOpening` keeps inferred seams off
   openings (sleeveless armholes, slits); `CloseBands` joins the short ends of bands round a closed opening. Flared skirts
   start as a cone (`ConeOf`), waist edges start level (`WaistCurve`), and the mannequin lifts its arms clear of them.
4. **Simulation** – XPBD with 10 substeps per frame, 150 frames: edge stretch (woven: inextensible, knits/ribbing
   compliant and anisotropic), compression-only bending, seams closing during the first third while gravity fades in,
   cloth–cloth contacts by layer (spatial hash), SDF body collisions with Coulomb friction, floor, waist hold for lower
   garments. Pockets are bound to their host surface. Results are cached by a hash of the geometry-relevant project
   data (`GarmentDrape.GetOrSimulate`); `DrapeOptions.Progress` streams intermediate shapes.
   **Objects** (`Project.Kind = "object"`: bags, pillows, toys) skip the mannequin: `ObjectLayout` stacks the front
   and back copy of each piece (loose pieces lie flat), only the project's seams are sewn (no zip/touch inference, so
   openings stay open), gravity is off, every substep pushes the cloth along its normals (inflation, mean push
   removed) and the rigid linear/angular momentum is taken out, so the shape fills out in place; it is then set down
   on the floor. `ObjectStraps` builds handle loops (region `strap`) from the final top edge.
   **Finish** (`GarmentDrape.Finish.cs`): collars and stands are not simulated but shaped on the finished neckline (rise,
   roll line, fall onto the shoulders), overlapping fronts are laid on each other across the button stand, pockets follow
   their host piece rigidly in its flat coordinates, seam lines are evened out and normals welded across folds.
5. **Scene** – `GarmentScene` turns the drape into a `Scene`: fabric materials (`FabricLibrary`: CC0 scans → detail
   (albedo ratio, roughness, AO) + normal map, procedural prints), a decal texture per piece painted in piece
   coordinates by `OverlayCanvas` (seams, topstitching, embroidery, labels, zippers…) and accessory meshes.
   `GarmentCords` builds what hangs free as geometry: drawstrings, fringe, bows, neck straps and ties.
6. **Rendering** – `SoftwareRenderer` (visibility buffer, shadow map, SSAO, 2×2 supersampling) for PDF/MCP/tests and as
   a fallback; `GlSceneRenderer` in the app (OpenGL 3.3 / ES 3.0, same shading in GLSL, PCF shadows, baked AO, MSAA).
   Instruction steps show only their pieces from the finished drape, with their poses applied.

Working on it: `dotnet run -c Release --project tools/DrapeLab -- final out.png mens-shirt,mens-jeans 20` renders
samples with timings (`drape` mode prints the seam log, `batch` a row of samples; instead of an id you can give a `.swcad` path, and several
angles separated by commas). The OpenGL view can be tested
without a GPU under Xvfb: `SEWINGCAD_ALLOW_LLVMPIPE=1 xvfb-run SewingCAD --preview-window mens-shirt`
(`SEWINGCAD_GL_STATS=1` spins the view and prints frame times).

## File format

`.swcad` is UTF-8 JSON (camelCase). `formatVersion` is bumped on breaking changes (older files must then be migrated on load);
files written by a newer version are refused. Main parts: `measurements` (name, value, description), `variables` (name, formula),
`profiles` (named measurement overrides) and `activeProfile`, `pieces` (points with `x`/`y` formulas, `outline`
segments `{kind, from, to, control1, control2, seamAllowance, isFold, label}`, `internalLines`, `notches`, `grainline`,
`placement`), `materials`, `seams` (first edge of each side, `moreA`/`moreB`, `ease`), `accessories`, `embroideries` (strokes as flat `[x, y, …]` lists in piece cm),
`instructions` (Markdown `body`, `pieces`, `seams`, `poses`).

## Build, test, release

```bash
dotnet build
dotnet test --project tests/SewingCAD.Core.Tests
./tests/SewingCAD.UI.Tests/bin/Debug/net10.0/SewingCAD.UI.Tests
SEWINGCAD_SCREENSHOTS=docs/images ./tests/SewingCAD.UI.Tests/bin/Debug/net10.0/SewingCAD.UI.Tests   # refresh manual screenshots
dotnet run --project tools/SampleGenerator -- --report                                               # regenerate samples
```

`.github/workflows/release.yml` runs on every push to `main` (Windows runner): build, both test suites, publish a
self-contained `win-x64` folder and a single-file portable exe, package with **Velopack** (`vpk pack`) and upload a
GitHub release `v<major>.<minor>.<run number>` (major.minor from `Directory.Build.props`) with the newest
`CHANGELOG.md` section as notes. Installed copies update from those releases.

Conventions: bump the minor version in `Directory.Build.props` and add a `CHANGELOG.md` section for every feature
release; keep UI strings in `Localization/Strings.cs` (English + Polish); keep Core free of UI dependencies.

## Ideas

Status: ✅ done · 🔜 planned · 💭 maybe later

| | Idea | Notes |
|---|---|---|
| ✅ | **Cloth simulation & GPU preview** | XPBD drape with automatic seams, OpenGL view, CC0 photo textures (v0.6) |
| ✅ | **Sewing booklet PDF** | cover with 3D renders, shopping list, cutting plan, description, every step with its 3D view (v0.4) |
| ✅ | **Cutting layout & bill of materials** | nested layout of every piece copy by its real outline (0.5 cm raster, 180° turns except napped fabrics, best of several orders) → realistic length to buy; notions and thread list (v0.4, nesting v0.8) |
| ✅ | **Live reload for agents** | the editor follows changes an MCP agent writes to the open file (v0.2) |
| ✅ | **Folded bands** | rib bands, cuffs and waistbands folded lengthwise are shown at half height (v0.3) |
| ✅ | **Nested size print** | all profiles (S–XL) on top of each other in different colours/dashes, the classic multi-size sheet: ⚙ → *All sizes nested on one pattern*, MCP `export_pdf nested=true` (`Core/Export/NestedSizes.cs`, v0.9) |
| ✅ | **Dart and slash-and-spread tools** | `ProjectEditor.Slash.cs`; the tools write formulas, not numbers (v0.17) |
| 🔜 | **Faster drape** | parallel constraint solving (graph colouring), mesh caching, GPU simulation |
| ✅ | **Pattern check** | seam lengths, outlines, measurements in every size (`Core/Evaluation/PatternCheck.cs`, `SeamCheck.cs`, v0.15); outline edits go through `ProjectEditor.EditOutline` so that seams follow their edges |
| 🔜 | **Seam walking** | walk two edges against each other to check notches and lengths visually |
| 🔜 | **Measurement import** | CSV / JSON import of measurement sets, a "how to measure" picture guide |
| ✅ | **Projector and DXF export** | `ProjectorExporter` (calibration grid + 1:1 cutting layout per fabric), `DxfExporter` (R12, AAMA/ASTM layer numbers); both use `WholePiece`, which opens pieces drawn on the fold (v0.19) |
| 💭 | **macOS / Linux builds** | Core and UI are cross-platform already; needs packaging, file association and signing per OS |
| 💭 | **Plugin API** | scripted pattern blocks (C# scripts) and custom notions |
