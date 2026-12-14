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
    Rendering/     software 3D: BodyModel (mannequin from measurements), GarmentRenderer (wraps pieces on the body),
                   FabricTextures (procedural, with LOD), StrokeFont (embroidery lettering), RasterImage (+PNG)
    IO/            ProjectSerializer (System.Text.Json source generation), AppSettings, SampleLibrary (embedded samples)
  SewingCAD.Mcp    – MCP server (stdio) exposing the editor operations as tools; `SewingCAD.exe --mcp [file]`
  SewingCAD.App    – Avalonia desktop app (MVVM, CommunityToolkit.Mvvm), Velopack updates, file association
tests/
  SewingCAD.Core.Tests  – xUnit v3 (formulas, evaluation, editing, IO, export, samples, 3D smoke tests)
  SewingCAD.UI.Tests    – Avalonia headless tests (also produce the screenshots in docs/images)
tools/
  SampleGenerator       – builds samples/*.swcad from C# (`-- --report` prints seam lengths, `--render dir` previews)
```

The UI never edits the model directly: all changes go through `EditorViewModel.Apply`, which snapshots the project for
undo/redo, re-evaluates and refreshes the views. The MCP server uses the same `ProjectEditor` operations and saves the
file after each change; the editor watches the open file and reloads it, so an agent and a person can work together.

### 3D preview
There is no GPU dependency: `GarmentRenderer` builds a mannequin from the active measurements and maps each piece's
2D coordinates onto the body by region (torso wrap by arc length from the centre line, sleeves as cones around the
arm, trouser legs blending from the torso into leg tubes, collars, cuffs, waistbands, hoods, pockets). Pieces are
rasterised with a z-buffer, procedural fabric textures (thread-level weaves, twill, knit, prints) and lighting, then
seams, topstitching, notions and embroidery are drawn on top. Instruction steps show only their pieces, each with an
optional pose (rotation, pull-away, wrong side).

## File format

`.swcad` is UTF-8 JSON (camelCase). `formatVersion` is bumped on breaking changes (older files must then be migrated on load);
files written by a newer version are refused. Main parts: `measurements` (name, value, description), `variables` (name, formula),
`profiles` (named measurement overrides) and `activeProfile`, `pieces` (points with `x`/`y` formulas, `outline`
segments `{kind, from, to, control1, control2, seamAllowance, isFold, label}`, `internalLines`, `notches`, `grainline`,
`placement`), `materials`, `seams`, `accessories`, `embroideries` (strokes as flat `[x, y, …]` lists in piece cm),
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
| ✅ | **Sewing booklet PDF** | cover with 3D renders, shopping list, cutting plan, description, every step with its 3D view (v0.4) |
| ✅ | **Cutting layout & bill of materials** | shelf layout of every piece copy on the fabric width → realistic length to buy; notions and thread list (v0.4) |
| ✅ | **Live reload for agents** | the editor follows changes an MCP agent writes to the open file (v0.2) |
| ✅ | **Folded bands** | rib bands, cuffs and waistbands folded lengthwise are shown at half height (v0.3) |
| 🔜 | **Nested size print** | print all profiles (S–XL) on top of each other in different colours/dashes, the classic multi-size sheet |
| 🔜 | **Dart and slash-and-spread tools** | rotate a dart, add fullness by cutting and spreading a piece; tools that write formulas, not numbers |
| 🔜 | **Seam walking** | walk two edges against each other to check notches and lengths visually |
| 🔜 | **Measurement import** | CSV / JSON import of measurement sets, a "how to measure" picture guide |
| 💭 | **Photo textures** | optional download of CC0 fabric photos (e.g. ambientCG) next to the procedural textures |
| 💭 | **Industry export** | DXF-AAMA / ASTM export for cutting tables and plotters |
| 💭 | **Cloth simulation** | a real mass-spring drape instead of wrapping pieces on the body |
| 💭 | **macOS / Linux builds** | Core and UI are cross-platform already; needs packaging, file association and signing per OS |
| 💭 | **Plugin API** | scripted pattern blocks (C# scripts) and custom notions |
