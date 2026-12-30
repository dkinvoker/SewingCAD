# SewingCAD – short user guide

[Wersja polska](manual.pl.md)

## 1. Start page

![Start page](images/en-start.png)

**New project** asks for whom you sew: a woman, a man or a child and a standard size, or somebody from *My measurements*.
The pattern starts with that body; other sizes can be added at any time.

The top of the start page has **New project**, **Open project…** and **My measurements**. Below are your *Recent
projects* with small pictures of their pieces, and the **29 sample projects** shown in 3D (dots show the difficulty).
Narrow the samples down by category, difficulty or the search box (Polish letters need no accents). The samples follow the language of the program: names, descriptions, instructions
and variable names are in English or Polish, the pattern is the same (switching the language does not translate a
project that is already open). The ⚙ button opens
*Settings*: language (English/Polish), **appearance** (system, light or dark – the ◐ button flips it too), updates,
`.swcad` file association (for the portable version) and the **MCP** configuration for AI agents.
If SewingCAD was closed before a project was saved (crash, power cut), *Unsaved work found* appears at the top – a
copy is kept every minute – with *Restore* and *Discard*.

**History** (the clock on the editor's tool bar) lists the last 20 saves of the project with a small picture and the time.
*Restore* loads that version, Ctrl+Z goes back to the one before. The versions stay on this computer, not in the project file. They follow the file when you rename or move it;
a copy made with *Save as…* starts with the versions of the original.

### My measurements

**My measurements** on the start page lists the people you sew for. Add a person, choose the figure and type what you
have measured – boxes may stay empty. A drawing shows where the tape goes and one sentence says how to take each
measurement; a value unusual for a human body is marked in red. Changes are saved as you go. **Sew for: …** puts the
measurements into the open project as a profile with the person's name (undoable), and **Sew for me** on a sample card
opens the sample already drafted for you. The list stays on your computer (`people.json` next to the program's
settings) and is never part of a project until you use it. A project you hand on carries the measurements applied to it.
A size with the same name (e.g. “M”) is left alone, and the person's profile is then called “M (person)”. Measurements
with names of their own are not filled – the status line lists them. If the people file is damaged the app says so and
keeps a dated copy of it. Several copies of the app can run side by side: their lists of people and recent projects are
merged, and unsaved work of a running copy is not offered as lost.

## 2. Pattern

![Pattern editor](images/en-pattern.png)

- **Left panel** – tabs *Pieces, Measurements, Materials, Notions, Seams*.
- **Centre** – the drafting canvas. Mouse wheel zooms, middle or right button (or Alt + drag away from curve handles) pans, *Fit* shows everything.
  Tools: **Select** (drag points and pieces), **Pen** (draw an outline), **Point**, **Line**, **Curve**, **Embroidery** (draw stitches with the mouse).
- **Right panel** – properties of the selected piece: material, cut count (*Cut ×*), cut on fold / mirrored pair, seam allowance,
  **points** and **edges**, 3D placement. An edge card opens when you click it, and points made by the tools (pocket,
  waistband, fly) are folded away under *Helper points* – only formulas use them.

### Tracing an existing pattern from a photo

*View → Photo to trace…* puts a photo or scan of a paper pattern under the drawing (take the photo straight from above, with
a ruler in it). Click both ends of a distance you know – the ruler or the 5 cm test square – type it in the bar and press
Enter: the photo now has the right scale. *Straighten* makes the marked line, e.g. the grain line, upright or level. Drag the
photo to move it, a corner to turn it. When it lies right, *Lock* it and trace the outline with the pen (P). The photo is saved
in the project but never printed; the *View* menu hides it. *View → All sizes* draws the outlines of the other sizes as thin
coloured lines.

### Formulas
Every point coordinate is a formula, e.g. `waist/4 + 2`, `NS.x + shoulder`, `max(chest, hip)/4` or `back.A.y`
(a point of another piece), `front.SH.len` (the length of the edge that starts at point SH, e.g. to fit a sleeve or collar). Dragging a point **adjusts its formula** (adds an offset) instead of replacing it with a
number. An edge can be a line, a Bézier curve (control points) or a **fold**, and can have its own allowance (e.g. 3 cm
for a hem). Construction (control) points are not printed.
Fractions may be typed with a decimal comma (`2,5`). Separate the arguments of a function with a semicolon:
`max(2,5; 3)` – without one, `max(2,5)` means the two numbers 2 and 5, while `min(waist; 2,5)` and `min(waist, 2,5)` compare waist and 2.5. A box whose formula cannot be calculated has a red
border; point at it to see why.

### Quick start: blocks and the pen
- **New piece from block** inserts a ready parametric piece drafted from your measurements: bodice front/back, women's
  bodice with bust and waist darts (to the waist; sewn to the skirt panels it makes a dress), shirt
  front with placket, sleeve, trouser front/back, skirt panel, circle skirt (full, three-quarter, half or quarter circle; front and back with the side seam), rectangle, circle. Missing measurements and variables
  (ease, lengths) are added automatically.
- **Draw new piece** creates an empty piece and switches to the **pen**: click = corner, *click and drag* = smooth
  curve, click the first point to close the outline, Enter/Esc ends the line. The length and angle of the edge are shown
  beside the pointer. **Type a number** and press Enter to give the edge exactly that length in the direction of the pointer.
  An edge after a smooth point leaves it smoothly even if you only click; hold **Alt** while pulling the handle to get a corner.
  **Backspace** (or Delete) takes back the last point. To finish an open outline later, take the pen again: it goes on from its end.
- **Your own piece from nothing**: when you close the outline the program works out what it is (front, back, sleeve…), puts a half
  on the fold (a centre that leans by up to 1.5° is made upright) and draws the grain line. If it guessed wrong, change it above the drawing in *This is*, shown when the piece is clicked. Then:
  - *Tie to measurements…* turns the drawn numbers into formulas (such as `chest/4 + 2`). The shape stays the same in this size
    and grows with the body in the others. *Measurement…* does the same for one straight edge.
  - *Make the back* makes a back with a higher neckline from the front, sewn at the shoulders and sides. It follows the front.
  - Click the **grain line** and drag it (an end turns it); the menu of an edge lays it along that edge.
- **Snapping**: a point you draw or drag lines up with other points (a pink line shows it) or moves in steps of 0.5 cm. With
  **Shift** the line stays level, upright or at 45°, **Ctrl** turns snapping off, and **Esc** cancels a drag.
- **Shape** (R): drag a rectangle and type its size – the quickest way to a pocket, flap, tab or bag panel. The bottom can be
  straight, pointed or rounded. *Half on the fold* draws half of the piece, and *Name the sizes* stores the width and height as
  variables in the Measurements tab.
- **Dragging a point** shows the new outline at once, with the old one as a thin line. Curve handles go with their point, and a
  smooth joint stays smooth; hold **Alt** to move one handle on its own. The list shows the position of the selected point in cm
  and marks the points its formulas use, also on the drawing. When a drag changes a formula, the bar at the bottom of the window
  shows the old and the new one.
- **Points in one place**: the nearest one is picked; click again to pick the next one there, such as a curve handle under a point.
- **Ends of the fold** slide only along the fold, so that the middle of the opened piece stays straight. Hold **Alt** to move
  one off its line. The pattern check reports a fold that is not parallel to the grain line.
- **Notions, inner lines and notches** can be dragged too. A click on a button or zip opens its card in the *Notions* tab, a click on
  an inner line marks it in the list. Of a selected zip or ribbon you can drag one end; a row of buttons moves as a whole.
- Selecting an edge shows the **Selected edge** bar: its length (type another for a straight edge, such as `18.5` or `waist/4 + 2`), *Add point*, *Make curve* / *Make straight* and *Fold*. Dragging an edge moves both its ends; Delete removes it and joins its neighbours. Shift+click selects several edges: the bar shows their total length, and they are dragged, put on the fold or deleted together. While you drag an edge or its end, the label shows what it is sewn to: `25.9 cm · back 24.1 → +1.8`. Orange squares
  are **curve handles** – drag them. New points and handles are formulas of existing points, so shapes follow size changes.
- The **Add…** button above the drawing is always there. When the piece has an edge the part can start from, the app selects
  it and opens the form; otherwise it says what to select. New pieces are put on a free place of the
  drawing, and an illustrated step is added to the instructions.
  - *Waistband…* (waist edge) drafts a waistband as long as the whole waist with its darts closed, with an overlap for the button and
    notches at the centres and sides, and sews it on. Sew the side seams first, so that it goes round the front and the back.
    It opens where the zip is; a warning says when the garment does not open there.
    A waistband that opens also gets a piece of interfacing for its outer half, so interfacing is on the shopping list.
  - *Pocket…* (waist or side of the front) cuts a slanted pocket opening and makes the facing, both bags and a strip of interfacing for the opening. Its sizes are then
    among the variables.
  - *Fly…* (centre front of a pair) makes the facing and the shield with their interfacing, draws the topstitching and adds the zip. The centre seam
    starts where the fly ends.
  - *Zip…* (side, or centre of a front or back) puts a concealed zip in and marks its end with a notch. A piece cut on the fold
    becomes a pair with a centre seam. At the side the zip goes into the left seam only.
  - *Facing…* (select the edge first: neckline, armhole or waist) makes a facing of the given width as a new piece that follows
    every size.
- **Several points at once**: Shift+click, a frame drawn with Shift, or Ctrl+A. Drag the selected points together; *Same x*
  and *Same y* line them up with the one selected last.
- **Dart** (D): click an edge to draw a dart of the given width and length. To **move** an existing one (a bust dart from
  the side to the shoulder) click it, then a place on another edge. The sewn shape does not change.
- **Slash** (X): click the edge that should get wider (the hem), then where the cut ends (the waist). The parts open like a
  fan or, with *at both ends*, evenly (pleats, gathers). The amount becomes a variable (`spread1`) you can change later.
  With both tools the pattern still follows the sizes; the original points stay at the end of the list as hidden points.
- **Tape measure** (M): point at an edge to see its length, or click two places for the straight distance and the way
  along the outline. With Shift the tape stays level or upright.
- **Whole pieces**: Ctrl+C and Ctrl+V copy a piece with its notions and embroidery, also into another project; Ctrl+D duplicates it.
  Click a piece to nudge it with the arrows or remove it with Delete. A **right-click** on a point, edge, notion or piece opens a menu
  with what can be done with it. For a piece it includes *Flip* and *Rotate 90°*, which keep its formulas. The 3D preview
  expects the hem at the bottom, so a garment piece that is rotated or flipped top to bottom looks wrong there.
- Space + drag pans, V selects, P picks the pen; a hint at the bottom of the canvas explains the active tool.

## 3. Measurements, sizes and variables

![Measurements](images/en-measurements.png)

At the top of the **Measurements** tab you choose a person from *My measurements* (*Sew for*). Under it is **Style**: the lengths, flare and ease of this garment in cm, with − and + buttons. A change
shows at once and applies in every size, because it is added to the formula (`height*0.4` → `height*0.4 + 3`), so the pattern
still follows the measurements. *More details* also shows the small ones (cuffs, plackets). Below, the tab holds body
measurements (with how-to-measure descriptions; those the pattern does not use are folded away under *Show unused
measurements*), **variables** (formulas shared by the
pattern, e.g. `ease`) and **profiles** – measurement sets for people or sizes. Pick a profile in the top bar
(*Measurements:*) and the pattern, 3D preview and print update instantly. *Save as person* creates a profile from the
current values. Enter, or moving to another box, takes over what you typed. Zero, negative numbers and text are refused,
and a value unusual for a human body (860 instead of 86) is marked in red.

**Standard sizes** at the bottom of the tab add ready measurements: women 34–52, men XS–3XL and children 80–164. Tick the ones
you need and click *Add sizes*; with none ticked you get the whole table. Sizes already in the project do not change.

## 4. Materials, notions, seams

![Materials](images/en-materials.png)

- **Materials**: fabric type (cotton, denim, linen, wool, tweed, silk, jersey…), colour, print (stripes, checks, dots,
  herringbone) and weight in g/m². The panel footer estimates fabric usage.
- **Notions**: buttons, zippers, ribbons, patches, snaps, rivets, buckles, drawstrings, lace, fringe, labels, elastic – with colour
  and finish (plastic, metal, wood, horn, pearl…). Positions can be formulas; give a second point and a count to space
  buttons evenly. A ribbon drawn past the edge of its piece becomes a strap in the 3D preview: a pair pointing up joins
  behind the neck, a pair pointing sideways is tied at the back.
  **Elastic, cords, ribbons and lace** run from one point to another, and that distance goes to the shopping list with the width.
  When more is needed than is drawn (a cord that goes on through its tunnel, elastic round the whole waist), fill in *length to cut*: `140` or
  `waist - 5`. `0` means nothing to buy, for example a bow made of the fabric.
- **Seams**: choose the *Seam* tool (S) and click the two edges to sew together on the pattern. Before the second click
  the lengths are compared at the pointer. When a seam runs over several edges (a waistband sewn to the front and the
  back) add them with Shift+click; clicking one edge twice sews it to its mirror image. The list sets thread colour and
  topstitching rows, and *Choose on pattern* picks the edges again. *Intended difference* is ease or stretch: `3`
  (cm), a formula, or `-15%` for ribbing.
- **Walk the edges…** (on the card of a seam and in the menu of a sewn edge) lays the second piece against the first, like a paper
  pattern. Drag along the edge to see the difference at the end and whether the notches meet. Enter puts matching notches on
  both pieces; they meet in every size. When one side runs over several pieces (a waistband round the front and the back, a sleeve in the
  armhole), they follow each other along the single piece; the places where they meet are marks too. A band is walked round the whole
  garment, and its notch is also made for the other half. *Turn round* then starts on the opposite side.

### Pattern check
The bottom of the window tells whether the pattern fits **in every size**. SewingCAD compares the lengths of sewn edges
(with darts closed and both sides of a fold counted), and checks outlines, fabric width, grain lines, allowances that overlap at a narrow slit and whether sizes
have all measurements they need and the measurements are plausible. One mistake in a formula is one entry, however many
points use it. Edges sewn together with different seam allowances are listed too, and so are a crotch, side, shoulder,
armhole or centre back that no seam joins. Write *vent*, *slit* or *zip* in the label of an edge that stays open on purpose. Click *Pattern check*, then an entry, to go to the problem.

### Fit
*Fit* next to the pattern check compares the sewn garment with the body in the chosen size: girth at the chest, waist and
hips, the ease and a plain verdict (*too tight*, *fitted*, *easy*, *loose*; knits may be smaller than the body). It also
tells whether the neck opening goes over the head and the waist over the hips, counting the stretch of the fabric, zips,
slits and button plackets. Problems of other sizes are listed below the table. When something cannot be measured, for
example because no side seam joins the front and the back, the report says so and tells why. The sewing booklet has the
same table for its size.

For the report to recognise an opening, add the zip or the buttons as notions, or draw the slit as an internal line from
the edge and call it *slit* or *opening*.

Each material can have a **shrinkage %** (0 by default) that lengthens what to buy, and *Copy shopping list* under the
fabric estimate copies fabrics, notions, threads and the embroidery stabiliser that the instructions ask for as text.

## 5. 3D preview

![3D preview](images/en-3d.png)

The garment on a male or female mannequin built from the current measurements. The pieces are sewn along their seams
and draped on the mannequin by a physical cloth simulation – after a change you see the fabric settle for a few seconds
(*Sewing and draping the fabric…*). Drag to rotate, wheel to zoom, *Front / Side / Back* buttons. Photographed fabric
textures, seam threads, topstitching, notions and embroidery are shown; they are sewn onto their piece, so they stay in
place when the view turns. Seams the project does not list (e.g. the back of a sleeve cap) are matched automatically. For a garment with a hood, *Hood down* shows it folded on the back instead of over the head.
*Save image…* writes a high-resolution PNG.

![Embroidery in 3D](images/en-embroidery-3d.png)

Draw **embroidery** with the *Embroidery* tool on the canvas (colour, stitch and width in the toolbar) or let an AI agent
add lettering. Where a piece sits on the body is set in *3D placement* in the piece panel (body region, distance below
the neck base, offset, mirror, "folded" for rib bands and cuffs). The *Around the neck* region drapes a scarf over
the back of the neck with both ends in front.

![Jeans from the back](images/en-jeans-3d.png)

### Objects: bags, pillows, pouches

For something that is not worn, set **What you are sewing → Object** on the *Description* tab. The 3D preview then
shows it on its own, without the mannequin: a piece cut twice becomes the front and the back, **exactly the seams in
the list** are sewn (the top of a bag stays open), the shape is filled out like a bag with paper inside or a pillow
with its insert, and it is set down on the floor. A seam between the same edge joins front to back; a seam between two
edges of one piece closes it (e.g. the boxed corners of a bag). Give handles the 3D region **Handle** and an *Offset*
(distance of the ends from the middle, cm) – they rise in an arch over the top edge. A piece sewn to nothing (a
blanket, a placemat) lies flat.

## 6. Sewing instructions

![Instructions](images/en-instructions.png)

The tab opens **for reading**: all steps at full width. **Sew it** (also on every sample card and at the top of the
editor) shows one step per screen in large print, with its figures and 3D view. ← → turn the page, Enter ticks the step
and goes on, Space ticks, ↑ ↓ scroll, Esc closes; *All steps* lists them with their ticks. Progress and time sewn are
shown at the top. Ticks and time are yours: they are kept in the app's settings, not in the project file. **Edit** opens
the step editor. Just want to sew a sample? Pick it and a size or a person, print at 100% scale, then *Sew it*.

A project of your own has no instructions yet. **Draft the instructions from the seams** writes them from what the pattern
holds: cutting with its plan, interfacing, darts, one illustrated step for every seam (in the order of the *Seams* tab), notions
and hems. It is a draft: fix the order and the wording. An agent does the same with `draft_instructions`.

Instructions that are there already are completed with **Complete the instructions** (in the step editor): your steps stay, and
missing ones are put in the order of work – darts, pockets, fly or zip, seams, waistband, hems. New pieces also get into the list
for cutting. The steps that the pocket, fly, zip and waistband assistants write are not repeated. Steps the program wrote and you
have not edited follow the pattern: the lists of loose pieces, notions and hems, and the height and overlap in the waistband step.
An agent uses `draft_instructions` with `complete`; the answer lists the steps added, updated and removed.

Removing a waistband also removes its interfacing, its step and its line in the list for cutting.

Write steps in **Markdown** (headings, lists, bold, tables). Tick the pieces used in each step – the step's 3D view shows
only those. In *Position in this step* every piece can be turned, tilted, pulled away from the body or shown wrong side
out to illustrate how it is sewn. The **Description** tab holds a longer formatted project description.

Steps can be illustrated like a sewing book: drawings of pieces right sides together with stitching lines and pins,
21 seam and hem cross-sections, machine settings cards, the cutting plan and your own photos (JPEG/PNG). The right
column previews the page as it prints in the sewing booklet.

## 7. Printing

**Print** (Ctrl+P) opens the print dialog: paper, orientation (with the number of sheets in brackets – the one that needs
fewer is chosen for you), sizes (several are printed nested on one pattern, each with its own line), the pieces to print and
the cover page. Beside it you see how many sheets there will be and how to join them. *Print* creates a 1:1 PDF and opens it
in your PDF viewer (print at **100 %** scale), *Save PDF…* writes it to a file, Esc closes the dialog. *Export* saves SVG,
DXF or a projector file.
Afterwards *Open folder* appears at the bottom of the window. If a file of that name is open in another program, close it
there and export again.
The PDF has a cover page with the measurements, a piece list, a sheet assembly map and a **5 cm test square** – measure
it after printing. Pieces are arranged to use as few sheets as possible (some may be turned a quarter), blank sheets are
left out (grey on the map), and diamonds with the neighbour's number show how to join them. The name of a piece is kept on one sheet when the piece leaves room for it. A4, A3, Letter and a single
plotter sheet are available.
In the settings (⚙), *All sizes nested on one pattern* applies to the export (e.g. DXF) and ticks every size in the print
dialog – like a magazine pattern sheet.

**Help at the machine.** The print cover and the booklet page *Before you start* explain the pattern lines, and a
glossary explains the words used. *Export → Practice sheet A4* gives straight lines, curves and corners with a 1 cm
allowance to try the machine on. For fabric that is cut folded, tick *Cut with the fabric folded* on the material and
the cutting plan shows one fold or two (both selvedges to the middle), whichever needs less fabric, and says how much is enough
with the fabric opened flat. On a button or rivet, *parts that get these* multiplies the shopping list (2 cuffs).

**Cutting with a projector.** *Export → Projector file* saves a PDF without tiling. Hang the projector straight above the
table, open page 1 and change the zoom until every square measures 10 × 10 cm and both diagonals are equal. Then, at the
same zoom, go to the page of your fabric: every piece copy is laid out on the fabric opened in a single layer, and pieces
cut on the fold are whole. On dark fabric use *light lines on black* (⚙).

**Plotter or cutting machine.** *Export → DXF* saves the pieces at 1:1 in millimetres (choose mm if the program asks).
Layers: 1 cutting line, 4 notches, 7 grain, 8 internal lines, 14 stitching line, 15 texts – turn off those that should
not be cut. With *All sizes nested* on, the file has every size, one block per piece and size.

## 8. AI agents (MCP)

Copy the configuration from the start page (⚙ *Settings*) into your agent's MCP settings (e.g. Claude Desktop), or use
**Copy the agent skill and MCP configuration** and paste the whole text to the agent. The agent can create and
edit projects, render previews and export PDFs. If the same file is open in SewingCAD, the editor picks up the agent's
changes automatically, and the agent reads what you save in the editor before its next step. It can undo its own edits
and does not replace an existing file unless told to. If the file changes on disk while you have unsaved edits, nothing
is overwritten silently: a bar at the top offers *Load from disk*, *Keep mine* and *Save as…*. The file as it was before the agent changed it is in *History*.

## Shortcuts

**F1** shows this list in the app. Tool keys work anywhere on the Pattern tab except where you are typing. Tools and
buttons are icons (name and key on hover); names, allowances, construction lines and notions are in the **View** menu;
the button beside it hides the piece properties. The **?** under the drawing hides or shows the one-line tool hint.

| Shortcut | Action |
|---|---|
| Ctrl+S / Ctrl+Shift+S | save / save as |
| Ctrl+Z / Ctrl+Y (Ctrl+Shift+Z) | undo / redo |
| Ctrl+P | print |
| Ctrl+N / Ctrl+O | new / open project |
| Ctrl+1 … Ctrl+4 | Pattern, 3D preview, Instructions, Description tab |
| F | fit the canvas |
| F1 | this list |
| V / P / R / S / D / X / M | Select / Pen / Shape / Seam / Dart / Slash / Measure tool |
| Shift (drawing, dragging) | level, upright or at 45° |
| Ctrl (drawing, dragging) | no snapping |
| 0…9, Enter (pen) | exact length of the edge being drawn |
| Shift+click, Shift+frame, Ctrl+A | select several points (Shift+click: also edges) |
| Ctrl+C / Ctrl+V / Ctrl+D | copy / paste / duplicate the piece |
| Alt while dragging | one curve handle alone; an end off the fold |
| Backspace (pen) | take back the last point |
| arrows / Enter / Esc (walking a seam) | move by 1 mm (with Shift 1 cm) / place notches / done |
| Right-click | menu of a point, edge, notion or piece |
| Delete / arrows (canvas) | delete / nudge what is selected (arrows with Shift: ten times further) |
| Esc | cancel drawing, back to Select |
| arrows, +/− (3D preview) | rotate, tilt, zoom |
