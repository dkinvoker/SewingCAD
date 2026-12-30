# Changelog

All notable changes to SewingCAD. Versions are `major.minor.build`; the build number is assigned by CI on every push to `main`.
The newest section is used as the GitHub release notes.

## [0.30] – 2026-12-30

### Added
- **A women's bodice with bust and waist darts**, front and back, in sizes 34–52. Sew it to the skirt blocks for a dress.
- **The pattern check names forgotten seams**: crotch, inseam, side, shoulder, armhole and centre back.
- *Walk the edges* works for seams over several pieces: waistbands, collars, hoods, ribbing. New notches meet in every size.
- Shopping lists give cords, ribbons, lace and elastic with the width and length to buy, and embroidery stabiliser with its size.
- The pocket and fly assistants add the interfacing their steps ask for.

### Improved
- *Complete the instructions* also updates the steps the program wrote and you have not edited, and drops those no longer needed.
  The side seam and the inseam get steps of their own.
- History stays with a project when you rename or move its file; a copy made with *Save as…* starts with the original's versions.
- Damaged, missing, locked or read-only files are explained in plain words.
- Cutting layouts pack tighter: in the samples a bigger size never needs less fabric than a smaller one.
- 3D preview: leggings are smooth over the knee and even at the ankle; armholes and necklines lie on the shoulder.
- A centre line drawn slightly askew is straightened and put on the fold.
- Samples: the overshirt cuffs have buttons, and steps say when to sew on labels and emblems. Blind hems and invisible zips
  show their cross-section.
- AI agents: `draft_instructions` reports the steps it added, updated and removed, `remove_piece` everything it removed; labels in
  pattern pictures stay clear of the grain line.

### Fixed
- The shift dress sample had an order of sewing that could not be done: the back is now closed after the dress is turned through.
- Drafted instructions skipped hems or notions because of look-alike words such as “them” or “place”.
- Elastic added in the application was drawn as a dot, and its width was printed as its length.
- A trouser front or skirt you draw yourself is no longer taken for a bodice when you make its back.
- Removing a waistband also removes its interfacing, step and cutting line.
- A file that is not a picture no longer causes an unexpected error when used as a photo.
- A short woman no longer gets a child's project, and a boy of 155 cm does.
- The drawing no longer jumps when the pattern check finishes.
- Two saves in the same instant no longer overwrite each other in History.

## [0.29] – 2026-12-30

### Added
- **Complete the instructions.** Adds the missing steps in sewing order and keeps yours; pockets, flies, zips and waistbands made
  with *Add…* fit into it.
- *New project* asks for whom you sew (woman, man, child or a saved person) and in which size.
- *Elastic* as a notion and *Interfacing* as a fabric type. **Shopping lists now include both**, with the length of elastic to cut in
  your size.
- New cross-sections: blind hem, invisible zip, topstitched zip. Zips show in the step drawings.

### Improved
- **Sewing booklets are up to 45% shorter** (the shirt: 10 pages instead of 18). Steps stay with their pictures and the cutting
  plan appears once.
- The A-line skirt, half-circle skirt, shift dress and silk blouse come in sizes 34–52.
- Steps that sew on buttons and other notions show the piece laid flat with their places marked.
- *Style* shows the skirt length and full hem widths; the waistband assistant adds the interfacing it asks for.
- Clearer Polish wording in the application, the manual and the samples; real „Polish” and “English” quotation marks in print.
- 3D preview: shirt collars have clean points, and jeans and leggings waistbands follow the back.

### Fixed
- Drafted instructions no longer tell you to ease in the button overlap of a waistband.
- Joggers and shorts named two different widths of elastic.
- AI agents: `add_waistband` needs only one waist edge and warns when the band would be too short; pattern pictures have
  readable labels.

## [0.28] – 2026-12-30

### Added
- **Your own garment from the first line to every size.** Draw a piece: the program recognises a front, back or sleeve, puts
  a half on the fold and adds the grain line. **Tie it to body measurements**: its shape stays, other sizes follow.
  **Make the back** from the front in one click, with its own neckline and seams.
- **Seam walking.** Slide one edge along the other, see the difference and place matching notches on both pieces.
- **Trace an existing pattern.** Put a photo or scan under the drawing, click two points a known distance apart to set the
  scale, and draw over it. It is never printed.
- **History.** The last 20 saves of every project, with a small picture and the time. Restore any of them, and undo it if you
  change your mind.
- *View → All sizes* shows the other sizes as thin coloured outlines around the one you are drawing.
- **The 29 samples in English**, instructions included, when the program is in English.
- One button in the settings copies the agent skill and the MCP configuration.
- MCP: 12 new tools for the grain line, ties, backs, seam walking, history and photos.

### Improved
- The grain line can be moved and turned on the pattern, or laid along an edge.
- New children's projects start with a child's measurements; the leggings list the waistband elastic they need; the children's
  hoodie has a roomier neckline; the knit dress keeps an even hip ease across sizes.
- Projects with photos use far less memory for undo, and undoing back to the saved state no longer asks you to save.

## [0.27] – 2026-12-30

### Added
- **Print dialog.** Choose the paper, its direction, the sizes and the pieces, and see the number of sheets and their map before
  printing. MCP: `export_pdf` takes `pieces`.
- **Style.** Lengths, flare and ease of a project are at the top of the *Measurements* tab with readable names; change them and the
  pattern follows.
- **Add…** above the drawing makes a pocket, waistband, fly, facing or **zip** from the selected piece, puts it on a free place and
  adds an **illustrated step** to the instructions. MCP: `add_zip`.
- A project without instructions can draft them from its seams: cutting, darts, one illustrated step per seam, notions and
  hems. MCP: `draft_instructions`.

### Improved
- **Cutting plans need less fabric.** They can fold both selvedges to the middle, use the fold that takes less and say how much
  is enough opened flat; four samples are now cut in a single layer (the A-line skirt: 80 cm instead of 140).
- **3D preview:** round necklines stay round, hoods sit smoothly with an even edge, darts are sewn shut, welt and slanted
  pockets are drawn, scarves fall in soft folds, and the preview is computed about 13% faster. The
  mannequin has a real head shape and hands.
- Skirt and trouser blocks fit every size, children's included.
- The booklet highlights your size in the fabric table and lists zips by the length to buy.
- Selecting pieces and undo are quicker, helper points of curves are hidden, and only the measurements a pattern uses are asked for.

### Fixed
- The *Measurements* box showed *Default* while another size or person was active.
- *Reset progress* of the sewing steps came back after reopening; new unsaved projects shared their ticks.
- A waistband no longer opens where the garment does not, and a fly cannot be put into a side seam.

## [0.26] – 2026-12-30

### Added
- **Four new samples** (29 in total): women's wide trousers, leggings and a long-sleeved knit dress in sizes 34–52, and a
  children's hoodie in sizes 98–152.
- **Work with whole pieces.** Copy, paste (also into another project), duplicate, flip, rotate, nudge and delete pieces, select
  several edges with Shift+click, and open a menu with the right mouse button. MCP: `turn_piece`.
- While you drag a sewn edge you see the length of the edge it is sewn to, and the difference.

### Improved
- **The pen** draws an open line until you close it. Curves continue smoothly from point to point, Alt makes a corner and
  Backspace takes back the last point.
- **Buttons, zips, slits, inner lines and notches can be dragged** on the pattern; before, the whole piece moved.
- The ends of a fold slide along it, so the middle stays straight (Alt frees them); the pattern check reports a fold that is not
  parallel to the grain.
- **One quiet style** for buttons, fields and tabs in the light and dark theme, with a visible keyboard focus and more readable
  text colours. Measurements show their readable name first.
- The classic shirt has a curved collar stand and a pointed collar; bands, collars, cuffs and waistbands in the samples have
  notches to match them by.
- The booklet no longer shows formula names, and the cutting plan has no tall empty strip.

### Fixed
- Clicking picks the nearest point (clicking again picks the next one), and undo during a drag cancels only the drag.
- The fit report measures dresses with a flared skirt correctly; the 3D preview no longer fails on some children's garments.

## [0.25] – 2026-12-30

### Added
- **Sew it.** A new mode for the sewing machine table: one step per screen in large print with drawings and 3D, turned with the
  keyboard, with *Done* ticks, progress and time. The start page says how to sew a sample: pick a size or person, print, sew.
- **Before you start.** Booklets begin with the 5 cm test square and the meaning of every line, and end with a small illustrated
  glossary; printed patterns explain their lines on the cover. An A4 **practice sheet** is in the Export menu.
- **Standard sizes** with ready measurements: women 34–52, men XS–3XL, children 80–164. MCP: `add_sizes`.
- **Waistband, slanted pocket and fly** in one step for skirts and trousers; the pieces follow every size.
  MCP: `add_waistband`, `add_slant_pocket`, `add_fly`, `cut_corner`.
- Shrinkage of a fabric in %, added to the length to buy, and *Copy the shopping list* as text.

### Improved
- The *Instructions* tab opens as a clean full-width reading view; *Edit* switches to the step editor.
- Cutting plans show the fabric **folded** where the instructions fold it, with the fold line and pieces cut two at a time.
- Cross-section drawings name the right part (waistband, cuff, placket, strap), with a new picture for the trouser crotch.
- Instructions: shirt cuffs and collar stand get their buttonholes, the pyjama seam is chosen before sewing, hoodie eyelets
  sit in the right layer, and button counts in the text and the shopping list agree.

### Fixed
- The fit report measures dresses with a waist seam correctly, never takes the inseam for the side seam, and says when
  something cannot be measured.
- An armhole facing made from a piece on the fold is cut twice; facings beside a nearly straight edge end square; slits too
  narrow for a seam allowance stay visible on the cutting line, with a warning.

## [0.24] – 2026-12-30

### Added
- **Drawing with guidance.** Points snap into line with other points and to 0.5 cm; Shift keeps lines level, upright or at 45°,
  Ctrl turns snapping off. The pen shows the length and angle of the edge: type a number and press Enter for an exact length.
- **Shape tool (R).** Draw a pocket, flap or tab, type its size, choose a straight, pointed or rounded bottom, optionally half
  on the fold. MCP: `add_shape_piece`, `set_edge_length`.
- Selected edges show their length: type a new one, drag the edge, or press Delete to join its neighbours.

### Improved
- Dragging a point or an edge shows the new outline **live**, with the old one as a thin line; Esc cancels, and a slightly
  shaky click no longer changes the pattern. Curve handles follow their points and smooth joints stay smooth. The status
  bar shows how a drag changed a formula.
- **Trousers and skirts in 3D** lie on the waist, elastic waists are gathered to the body, and crotches and underarms drape
  smoothly. The mannequin has a more natural back, seat and legs. Satin looks like fabric rather than wet vinyl.
- Samples: hem instructions match the seam allowances, shirt buttons sit in the middle of the placket, the chinos have back
  pocket bags and buttons, hoodie and bomber cuffs fit the wrist. Formulas of samples and blocks are shorter.
- Printing and PDF export tell you when turning the paper would use fewer sheets.

### Fixed
- Sewing for a person no longer overwrites a size with the same name (such as “M”); measurements that could not be
  filled are listed.
- Several open copies of SewingCAD no longer lose each other's people, settings or recent projects, or offer each other's
  live work as lost. A damaged people file is kept as a dated copy and reported.
- Renaming a piece keeps formulas that refer to it working. Notches on the canvas start on the cutting line.

## [0.23] – 2026-12-29

### Added
- **Fit report.** *Dopasowanie / Fit* compares the garment with the body at chest, waist and hips in every size, with a plain
  verdict (too tight, close, loose), and tells whether the neck goes over the head and the waist over the hips. It is in
  the editor, in the booklet and in MCP (`get_fit_report`).
- **A gallery on the start page.** Every sample is shown in 3D, with categories, difficulty and a search that finds
  “spódnica” when you type “spodnica”. Recent projects show a small picture of their pattern.
- **Circle skirt** blocks (full, three-quarter, half, quarter) and **facings from selected edges** in one step, which follow the
  pattern in every size. MCP: `add_facing`.
- When another program changes the open file while you have unsaved edits, a bar asks which version to keep.

### Improved
- Printing needs even fewer sheets (jeans 23 instead of 26) and piece names stay on one sheet where there is room.
- The Polish interface writes numbers with a decimal comma, and long formulas show in full on hover.
- The skirt block has adjustable hip ease and smoother waist and hip lines; the workshop apron has waist ties.
- The pattern check warns about different seam allowances on edges sewn together and about an unsewn waistband.
- Booklet: clearer shopping list and captions under machine settings.
- AI agents: answers say why nothing was saved, numbers work as formulas, renaming a piece updates the formulas that use
  it, and a damaged start file no longer stops the server.

### Fixed
- Circle skirts and facings with a narrow slit lost their hole in the cutting line (since 0.21).
- A formula such as `round(x; 40)` or `asin(2)` is shown as an error and no longer stops a file from opening.
- Very large pieces no longer block the 3D preview for half a minute.

## [0.22] – 2026-12-29

### Added
- **My measurements.** Save the people you sew for once, with a drawing and a sentence that show how to take each
  measurement. *Sew for me* on a sample drafts it for that person in one click. The list stays on your computer; only
  the person you apply enters the project. MCP: `list_people`, `apply_person`.
- Shortcut list under F1. Tool keys work without clicking the drawing first.

### Improved
- **Redrafted samples and blocks.** Trousers have a smooth crotch and legs that grade with the thigh, shorts no knee kink;
  tops have a natural shoulder slope, a scooped front armhole and separate front and back sleeve notches; T-shirt
  neckbands go over the head in every size; the shift dress and skirts have real ease at the hips; the jeans yoke fits the
  waistband; the overshirt gains a front facing. Instructions and seam allowances match the pieces.
- **3D preview.** Drawstrings, fringe, bows, neck straps and ties are real shapes instead of paint. Flared skirts fall in natural
  folds with the mannequin's arms held clear, hems are even, shirt collars sit on their stand, and skirts and trousers are
  framed from the waist.
- The editor fits small windows (from 1000 × 640): icon toolbars, a *View* menu and a properties panel that can be hidden.
  The tool hint takes one line and can be switched off.

### Fixed
- 3D preview: armholes of sleeveless garments were sewn shut, labels on sleeves and waistbands read backwards, stitching
  was missing on one jeans pocket, and pieces cut on the fold had a crease down the middle.

## [0.21] – 2026-12-29

### Added
- **Printing uses far fewer sheets.** Pieces are nested to fit the paper and blank sheets are not printed: the shirt takes 23 A4
  sheets instead of 32, the wizard robe 45 instead of 80. Sheets join with diamonds that show the neighbour's number, and
  a larger map shows piece names and skipped sheets.
- AI agents can correct and remove seams, sizes and notions, **undo** their edits and make many changes in one
  all-or-nothing step. MCP: `update_seam`, `remove_seam`, `remove_profile`, `update_accessory`, `get_piece`, `undo`, `batch`.
- A back block for skirts.
- *Open folder* appears after an export.

### Improved
- Enter confirms a typed value; saving, printing, exporting, closing or switching tabs no longer loses what you just typed.
- Impossible measurements (0, −50, “abc”) are refused with an explanation, unusual ones (860 instead of 86) are marked in red.
- One mistake in a formula is one entry in the pattern check, and the field that causes it has a red border. The check also
  finds edges sewn twice, garment parts without seams and notions with a broken position.
- The printed cover and the sewing booklet are fully translated, use decimal commas in Polish, say how to cut each piece
  and list only the measurements the pattern uses.
- An agent's wrong values are refused with the allowed ones, and mistyped names get a suggestion. It reloads a file you
  changed in the meantime and never replaces an existing one unasked.

### Fixed
- Exporting to a file open in another program no longer crashes the application. After any unexpected error the application
  stays open and puts a copy of unsaved work aside.
- **Decimal commas inside brackets and functions** were misread: `(2,5 + 3)*4`, `sin(22,5)` and `max(2,5; 3)` now work.
- Damaged project files no longer crash the application, and a seam entered twice no longer breaks the 3D preview.
- Cutting lines no longer form little loops at tight inner curves; the test square no longer covers the pattern; pieces too
  wide for the fabric are reported; very long plotter pages open correctly.

## [0.20] – 2026-12-22

### Added
- **Five new sample projects:** a wizard robe with a pointed hood and wide sleeves, a linen shirt with a stand collar,
  a half-circle skirt, a superhero cape with a mask, and a Christmas stocking.
- **Fabric to buy.** Every sample now lists the length of each fabric for every size, worked out from its cutting layout.
- Step pictures show darts, pocket and opening lines, and embroidery.

### Improved
- **The 20 older samples were reviewed.** Missing pieces were added (linings, facings, pocket bags, fly shields, sleeve
  plackets, interfacing), the jeans have a real back yoke, the shift dress has bust and waist darts and an all-in-one
  facing, the hoodie is sewn in the right order, and the bindings of the tank top match its neckline and armholes.
- Tables in the instruction booklet have real columns.

### Fixed
- Long items of numbered lists no longer break into a separate paragraph in the instructions and the booklet.
- 3D preview: capes, robes and wide skirts no longer start with their panels crossed, shorts no longer bunch up at the
  crotch, and cuffs on objects start at the edge they are sewn to.

## [0.19] – 2026-12-22

### Added
- **Projector file.** *Export → Projector file* makes a PDF for cutting without paper: a calibration grid, then one 1:1
  page per fabric with every piece laid out on the open fabric, in bold lines. Pieces cut on the fold are shown whole.
  For dark fabric turn on light lines on black in the print settings. MCP: `export_projector_pdf`.
- **DXF for plotters and cutting machines** (R12, millimetres): one block per piece with separate layers for cutting
  lines, stitching lines, notches, grain and texts; with *All sizes nested* on, every size is written. MCP: `export_dxf`.

### Fixed
- Notches on pieces with different seam allowances start on the cutting line instead of floating beside it.

## [0.18] – 2026-12-22

### Improved
- **Collars look pressed.** In the 3D preview a collar rises to its roll line, turns over it and lies on the shoulders with
  its points spread at the front. The flannel shirt's collar no longer stands up and a classic collar sits on its stand.
- **Plackets** of buttoned fronts lie flat on each other, and **patch pockets** and flaps lie flat on their piece.
- Armhole and shoulder seams run in a more even line, and there is no shading line down the middle of pieces cut on the fold.

### Fixed
- Embroidery and labels that cross the fold are shown whole instead of cut in half, and text on a back piece cut on the
  fold is no longer mirrored.

## [0.17] – 2026-12-22

### Added
- **Darts.** With the *Dart* tool (D) click an edge to draw a dart, or click an existing dart and then another edge to
  **move it there**: a bust dart from the side to the shoulder, armhole or waist, in two clicks. The sewn shape and the
  sewn lengths stay the same. MCP: `add_dart`, `transfer_dart`.
- **Slash and spread** (*Slash*, X): click the edge that should get wider and the edge where the cut ends. Opens like a fan
  (flared hem, puff sleeve) or at both ends (pleats, gathers); a negative amount makes the piece narrower. The amount is a
  variable, so it can be changed afterwards. MCP: `slash_and_spread`.
- Both keep the **formulas**: the piece still follows measurements and sizes, notions, embroidery, notches and internal
  lines on the moved part go along, seams stay attached, and pieces calculated from the changed one do not change.

### Fixed
- A formula with the length of an edge (`SH.len`) keeps its value when that edge is split.

## [0.16] – 2026-12-21

### Added
- **Seams by clicking.** With the *Seam* tool (S) click an edge, then the edge it is sewn to; the seam is made and its
  lengths are compared at the pointer before you click. Shift+click continues a side on another edge, clicking one edge
  twice sews it to its mirror image. Edges already sewn are green, both sides of the seam chosen in the list are shown
  on the pattern, and *Choose on pattern* re-picks the edges of an existing seam.
- **Tape measure** (M): point at an edge for its length, click two places for the distance (straight, across, down and
  along the outline). Snaps to points and edges; Shift keeps it level or upright. MCP: `measure`.
- **Several points at once.** Shift+click, Shift+drag a frame or Ctrl+A select points; drag them, nudge them with the
  arrows, delete them, or line them up (*Same x*, *Same y*). Formulas are kept. MCP: `move_points`, `align_points`.

## [0.15] – 2026-12-21

### Added
- **Pattern check in every size.** The status bar shows how many things need attention, or that the pattern is fine.
  Checked for the default measurements and every size: formulas, outlines that cross themselves, seam lengths, pieces
  wider than the fabric, missing grain lines and sizes that lack a measurement the pattern uses. Clicking an entry opens
  the seam, piece or measurement. MCP: `check_pattern`.
- **Seams of several edges.** A side of a seam can continue on further edges (*+ edge on this side*): a waistband sewn to
  the front and the back, a sleeve to the back and the yoke. Lengths are compared for the whole garment: fold halves and
  mirrored pairs count twice and sewn darts are taken off. MCP `add_seam` has `moreA`, `moreB`.
- **Intended difference** of a seam: in cm, as a formula, or in percent (`-15%` for stretched ribbing). MCP `ease`.
- **Edge lengths in formulas:** `front.SH.len` is the length of the edge of `front` that starts at point `SH`.

### Changed
- **All samples redrafted where the check found mistakes.** Sleeve caps are calculated from the armhole and fit in every
  size (the T-shirt sleeve was 4.6 cm too long in M and 6.2 cm in S), armholes are deeper, collars, neckbands and hem
  bands are as long as the edge they are sewn to, the silk blouse front is longer by its bust dart, the back inseam of
  trousers matches the front, pull-on trousers have a waist that goes over the hips.
- Sizes S–XL and 36–42 of the samples define every measurement (shoulder, arm, wrist, leg…), so the sleeve of the silk
  blouse and the length of trousers now change with the size.
- A sleeve inserted from the block library fits the bodice blocks already in the project.

### Fixed
- Splitting, moving or deleting an outline edge no longer shifts seams and step drawings to the wrong edges.
- Renaming a point also updates variables, notions and seam allowances that use it.

## [0.14] – 2026-12-17

### Added
- **Hood down.** For a garment with a hood the 3D panel has *Hood down*: the hood is shown folded on the back instead
  of up over the head (saved with the project; MCP `set_project_info hoodDown`).

### Changed
- **Turn-down collars fall over.** A collar taller than its stand (polo, shirt) keeps the roll it is pressed into instead
  of springing back up like a mandarin collar.
- The flannel overshirt sample sews its collar to the neckline explicitly.

## [0.13] – 2026-12-17

### Fixed
- **The 3D mannequin is built from the project's measurements again.** Projects with Polish measurement names
  (wzrost, klatka, talia…), which includes every sample since 0.5, were always shown on the default adult body;
  the children's T-shirt now sits on a 128 cm child, and size changes reshape the mannequin.
- **Rib bands and waistbands marked as folded** are shown at half height again (hoodie hem band, trouser and skirt
  waistbands, bomber band). Placing a piece on the body no longer clears its *folded* and *hidden* flags.
- **Trouser crotch in 3D:** the crotch is closed and the legs no longer twist. The trouser samples sew the crotch
  as two seams (front centre and back centre), and the 3D preview continues the inseam from the knee point all the
  way to the crotch point instead of joining the two front legs together.

## [0.12] – 2026-12-17

### Added
- **Objects, not only garments.** On the *Description* tab choose *What you are sewing: Garment / Object*. An object
  (bag, pillow, pouch, toy, blanket…) is shown in 3D on its own, without the mannequin: a piece cut twice becomes the
  front and the back, exactly the listed seams are sewn (openings stay open), the shape is filled out and set down on
  the floor; pieces sewn to nothing lie flat. New 3D region **Handle**: a strap piece rises in an arch over the top
  edge. MCP `set_project_info` has a `kind` parameter.
- The tote bag sample is now an object: boxed corners for a flat bottom, two handles, standing on the floor.

### Fixed
- Check boxes, radio buttons and sliders use the app's indigo accent instead of the system's blue.

## [0.11] – 2026-12-17

### Added
- **Crash recovery.** While a project has unsaved changes, SewingCAD keeps a copy of it every minute. If the app is
  closed by a crash, power cut or killed process, the start page shows *Unsaved work found* with Restore / Discard.

### Changed
- In the dark theme the 3D preview stands in a dark studio (unless the project chose its own backdrop colour); saved
  images and the booklet keep the light studio.

### Fixed
- Home, New project, Open project and dropping a file on the window no longer throw away unsaved changes: they ask
  *Save changes?* first (Save / Don't save / Cancel), like closing the window already did.

## [0.10] – 2026-12-17

### Added
- The pattern canvas shows the pointer position in the coordinates of the selected piece (the same numbers you type
  into point formulas) in its bottom-right corner.
- Shortcuts: Ctrl+N new project, Ctrl+O open, Ctrl+Shift+Z redo, Ctrl+1…Ctrl+4 switch between the Pattern, 3D preview,
  Instructions and Description tabs.

### Changed
- The language choice is shown as a selected option (like the theme), so you can see which one is active.

## [0.9] – 2026-12-17

### Added
- **Nested sizes print.** In the print settings (⚙) tick *All sizes nested on one pattern*: every measurement profile
  (e.g. S, M, L, XL) is drawn on the same pattern sheet, each size in its own colour and line style (readable in
  black and white too), with a legend, the size name at the hem of each outline and per-size notches – like the
  pattern sheets in sewing magazines. Works for PDF printing, the PDF export and SVG; MCP `export_pdf` has a new
  `nested` parameter.

## [0.8] – 2026-12-17

### Changed
- **Cutting layout nests the pieces by their real outlines** instead of stacking their bounding boxes in rows. Trouser
  legs interlock, small pieces fill the gaps between big ones, pieces may be turned by 180° (the grain stays the same;
  not for corduroy and fleece, whose pile runs one way). The fabric estimate is much closer to what you really buy:
  jeans 2.4 m → 1.5 m, chinos 2.3 m → 1.3 m, pyjama trousers 2.4 m → 1.7 m, shirt 1.9 m → 1.7 m. The estimate in
  the editor also says how much of the fabric is used; the booklet and the cutting-plan figure show the new layout.

## [0.7] – 2026-12-17

### Added
- **Dark theme.** Settings (start screen and the ⚙ menu in the editor) have a new *Appearance* choice: System (follows
  Windows), Light or Dark; the ◐ button in the editor toolbar flips between light and dark. The choice is remembered.
  The drafting canvas, hints, descriptions and tables have their own dark colours; the instruction page keeps white
  paper, like the printed booklet.

## [0.6] – 2026-12-15

### Added
- **New 3D preview with cloth simulation.** The pieces are meshed, placed around the mannequin, sewn together along
  their seams and draped by a physical cloth simulation (XPBD: stretch, bending, gravity, friction, collisions with the
  body and between layers). Seams that the project does not list (the back of a sleeve cap, the lower side seam,
  collars and cuffs without a seam) are found automatically. Trousers, shorts and skirts stay at the waist, aprons are
  tied, scarves go around the neck, collars roll over their stand, rib bands contract.
- **OpenGL view** in the editor: instant rotation and zoom, soft shadows, 4x antialiasing; the drape runs in the
  background and is shown live while the fabric settles; results are cached, so colour changes and new angles are
  immediate. Without OpenGL (or with `SEWINGCAD_SOFTWARE_3D=1`) the same scene is drawn by the software renderer.
- **Photographed fabric textures** for all 15 fabric types (CC0 scans from Poly Haven and ambientCG, see
  `src/SewingCAD.Core/Assets/Fabrics/README.md`): weave detail, roughness and normal maps, tinted with the material
  colour; stripes, gingham, flannel plaid, dots and herringbone are woven into the colour.
- New mannequin: smooth anatomical body (shoulders, chest, glutes, knees, hands and feet) built from the measurements,
  in a relaxed A pose.
- Physically based shading for fabrics: wrapped diffuse, GGX highlights, cloth sheen, ACES tone mapping, shadows and
  ambient occlusion – the same model in the OpenGL view, the PDF booklet and MCP renders.
- Stitches, topstitching, embroidery, labels, patches, zippers, ribbons, lace and fringe are painted into the fabric of
  each piece, so they stay fixed to the piece and bend with it when the view turns; buttons, snaps, rivets and buckles
  are small 3D objects. Trouser flies and invisible zips are shown hidden.
- Body region **neck** (scarf around the neck).
- `tools/DrapeLab`: renders samples with timings for working on the simulation and renderer.

### Changed
- Pockets, flaps and patches lie on top of the piece they are sewn to, in order.
- The shirt collar stand is visible again.

### Performance
- A garment drapes in about 1–4 s on a 4-core CPU (in the background); rotating the OpenGL view costs a few
  milliseconds per frame on a GPU.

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
