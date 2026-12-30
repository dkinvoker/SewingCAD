<p align="center">
  <img src="src/SewingCAD.App/Assets/logo256.png" width="96" alt="SewingCAD logo" />
</p>

<h1 align="center">SewingCAD</h1>

<p align="center">
  <b>Parametric sewing-pattern CAD with a 3D preview, printable patterns and an MCP server for AI agents.</b><br/>
  Windows · .NET 10 · Avalonia · MIT
</p>

<p align="center">
  <a href="../../releases/latest">Download</a> ·
  <a href="docs/manual.en.md">User guide</a> ·
  <a href="docs/manual.pl.md">Instrukcja (PL)</a> ·
  <a href="Development.md">Development</a> ·
  <a href="CHANGELOG.md">Changelog</a>
</p>

![Sample garments rendered by SewingCAD](docs/images/gallery.png)

## What it does

- **Parametric drafting** – every point of a pattern piece is a formula: `waist/4 + 2`, `NS.x + shoulder`,
  `back.A.y`. Change a measurement and the whole pattern redraws. Lines, quadratic and cubic Bézier curves, darts,
  notches, grain lines, fold edges and per-edge seam allowances. Seams are made by clicking edges; a tape measure and a
  check of **every size** show whether the pieces fit together. Darts can be **moved to another edge** and pieces
  **slashed and spread** without losing the formulas.
- **Measurements and sizes** – a standard set of body measurements (PL/EN descriptions), your own variables and any
  number of *profiles* (people or sizes S–XL / 36–42) to switch between.
- **Print for a person's measurements** – 1:1 tiled PDF (A4, A3, Letter) with a cover page, assembly map and a 5 cm test
  square, or a single plotter page; a **projector file** (whole layout on the fabric, calibration grid), **DXF** for plotters and
  cutting machines, SVG. All sizes can be printed **nested** on one sheet, each in its own
  colour and line style.
- **3D preview on a mannequin** built from the measurements: the pieces are sewn together and draped by a **cloth
  simulation**, shown in an OpenGL view with soft shadows; photographed fabric textures (cotton, denim, linen, wool,
  tweed, silk, jersey, fleece, leather, corduroy, canvas, oxford, flannel, satin, knit, with stripes, checks, dots or
  herringbone),
  thread colour on visible seams and topstitching, notions (buttons, zippers, ribbons, patches, snaps, rivets, buckles,
  drawstrings, lace, fringe, labels) and **free-hand embroidery** (satin, chain, stem, cross stitch, French knots,
  fill, lettering).
- **Illustrated sewing instructions** – Markdown steps; each step shows only its pieces in 3D, and every piece can be
  turned, tilted, pulled away or shown wrong side out to illustrate how it is sewn.
- **Materials** per piece with colour, print and weight (g/m²), and the fabric length to buy from a **cutting layout
  nested by the real piece outlines**.
- **Polish and English** user interface, **light and dark theme** (or follow the system), undo/redo everywhere and
  **crash recovery** of unsaved work.
- **MCP server** – every feature is available to AI agents (Claude, etc.) through 102 tools; the open editor reloads
  the file live while an agent edits it.
- **29 sample projects** of varying difficulty (16 menswear): a wizard robe, shirts, jeans, chinos, hoodie, bomber, waistcoat, …

| Pattern editor | 3D preview | Instructions |
|---|---|---|
| ![](docs/images/en-pattern.png) | ![](docs/images/en-3d.png) | ![](docs/images/en-instructions.png) |

## Install

Download from the [latest release](../../releases/latest):

| File | What it is |
|---|---|
| `SewingCAD-win-Setup.exe` | Installer (per user, no admin rights). Registers `.swcad` files, adds a Start menu entry and **updates itself** from GitHub releases. Uninstall from *Settings → Apps*. |
| `SewingCAD-x.y.z-portable.exe` | A single portable file – just run it. Updates are not automatic; use *Open .swcad files with SewingCAD* on the start page if you want double-click to work. |

Releases are not code-signed, so Windows SmartScreen may ask you to confirm (*More info → Run anyway*).

## Use with AI agents (MCP)

SewingCAD contains a [Model Context Protocol](https://modelcontextprotocol.io) server. Add it to your agent's MCP
configuration (the exact snippet with your install path is shown on the start page):

```json
{
  "mcpServers": {
    "sewingcad": {
      "command": "C:\\Users\\<you>\\AppData\\Local\\SewingCAD\\current\\SewingCAD.exe",
      "args": ["--mcp"]
    }
  }
}
```

Then ask, e.g., *"Create a men's linen shirt with a mandarin collar for chest 104 cm, add mother-of-pearl buttons and
write the sewing instructions."* The agent can draft pieces, set formulas, add seams, notions and embroidery, write
instructions, render 2D/3D previews to check its work and export a print-ready PDF. Call `get_guide` first – it explains
the drafting conventions. A ready-made agent skill is in [`docs/agent-skill.md`](docs/agent-skill.md) (the start page copies it together with
the configuration). The samples are written in Polish and have English texts too: `open_sample` opens them in English
unless asked for `language: "pl"`.

## Files

Projects are saved as `.swcad` – readable, versioned JSON (`formatVersion`), safe to keep in git. See
[Development.md](Development.md#file-format).

## Build from source

```bash
dotnet build                                   # .NET 10 SDK
dotnet run --project src/SewingCAD.App         # run the app
dotnet test --project tests/SewingCAD.Core.Tests
./tests/SewingCAD.UI.Tests/bin/Debug/net10.0/SewingCAD.UI.Tests   # headless UI tests
```

Every push to `main` builds, tests and publishes a new GitHub release automatically. Details, architecture and the
road map are in [Development.md](Development.md).

---

### Po polsku

**SewingCAD** to program do projektowania parametrycznych wykrojów odzieży: wykroje z formuł zależnych od wymiarów,
rozmiary i profile osób, wydruk 1:1 na A4/A3 (także wszystkie rozmiary zagnieżdżone na jednym arkuszu), plan krojenia
liczący zużycie tkaniny, jasny i ciemny motyw, odzyskiwanie niezapisanej pracy, podgląd 3D z symulacją tkaniny na manekinie, zdjęciowymi teksturami tkanin, nićmi, dodatkami i haftem,
instrukcje szycia krok po kroku z ilustracją 3D, interfejs po polsku i angielsku oraz serwer MCP dla agentów AI.
Pobierz instalator z zakładki [Releases](../../releases/latest) i przeczytaj [instrukcję](docs/manual.pl.md).

Licencja: [MIT](LICENSE).
