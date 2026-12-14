# Changelog

All notable changes to SewingCAD. Versions are `major.minor.build`; the build number is assigned by CI on every push to `main`.
The newest section is used as the GitHub release notes.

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
