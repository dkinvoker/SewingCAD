using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using SewingCAD.App.Localization;
using SewingCAD.App.ViewModels;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Export;
using SewingCAD.Core.Expressions;
using SewingCAD.Core.Model;
using Vec2 = SewingCAD.Core.Geometry.Vec2;

namespace SewingCAD.App.Controls;

/// <summary>Mouse and keyboard.</summary>
public sealed partial class PatternCanvas
{
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        ZoomBy(Math.Pow(1.15, e.Delta.Y), e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        if (Editor is not { } ed) return;
        var pos = e.GetPosition(this);
        var props = e.GetCurrentPoint(this).Properties;
        _dragStart = _lastPointer = pos;
        _dragDelta = default;
        _dragStarted = false;
        _pointDrag = null;
        TakeModifiers(e.KeyModifiers);

        // Alt pans, except on a curve handle, where it moves the handle on its own
        // or on an end of the fold, which then leaves its line
        var pans = _altDown && !(ed is { Tool: EditorTool.Select, CurrentPiece: { } own } && HitPoint(pos) is { } handle
            && (ProjectEditor.CurveHandles(own).Contains(handle.Point) || own.Outline.Any(s => s.IsFold && (s.From == handle.Point || s.To == handle.Point))));
        _rightDown = props.IsRightButtonPressed;
        if (props.IsMiddleButtonPressed || props.IsRightButtonPressed || pans || _spaceDown)
        {
            _drag = DragMode.Pan;
            e.Pointer.Capture(this);
            return;
        }
        if (!props.IsLeftButtonPressed) return;

        switch (ed.Tool)
        {
            case EditorTool.Select:
            {
                var several = _shiftDown || _ctrlDown;
                if (e.ClickCount == 2 && !several && HitPoint(pos) == null && HitEdgeT(pos) is { Edge: >= 0 } split && ed.CurrentPiece is { } sp)
                {
                    ed.SplitEdgeAt(sp, split.Edge, split.T);
                    break;
                }
                if (several)
                {
                    if (HitPoint(pos) is { } added) ed.TogglePoint(added.Point);
                    else if (ed.CurrentPiece != null)
                    {
                        _drag = DragMode.Marquee;
                        _shiftEdge = HitEdgeT(pos).Edge is var i and >= 0 ? ed.CurrentPiece.Outline.IndexOf(ed.CurrentEvaluated!.Edges[i].Source) : -1;
                    }
                }
                else if (HitPoints(pos) is { Count: > 0 } found)
                {
                    // the same place again: the point picked last can be dragged, a click goes on to the next one
                    _pickNext = found.Count > 1 && _pickedAt is { } at && Vector.Distance(at, pos) <= DragThreshold && ed.SelectedPointName is { } picked && found.Contains(picked);
                    var hp = (Piece: ed.CurrentPiece!, Point: _pickNext ? ed.SelectedPointName! : found[0]);
                    // a point of a selected group drags the whole group
                    var turnsGrain = hp.Piece.Grainline.Contains(hp.Point) && ed.SelectedPoints.All(hp.Piece.Grainline.Contains);
                    if (turnsGrain) ed.SelectPoints([hp.Point]);
                    else if (ed.IsPointSelected(hp.Point)) ed.SetPrimaryPoint(hp.Point);
                    else ed.SelectedPointName = hp.Point;
                    _drag = DragMode.Point;
                    _dragPiece = hp.Piece;
                    _dragPoints = [hp.Point, .. ed.SelectedPoints.Where(n => n != hp.Point)];
                }
                else if (HitNotch(pos) is { } notch)
                {
                    ed.SelectedPointName = notch;
                    _drag = DragMode.Point;
                    _dragPiece = ed.CurrentPiece;
                    _dragPoints = [notch];
                }
                else if (HitNotion(pos, onlySpots: true) is { } spot) PressNotion(ed, spot);
                else if (HitEdgeT(pos).Edge is var edge and >= 0 && ed.CurrentEvaluated!.Edges[edge].Source is { } pressed)
                {
                    ed.SelectedPointName = null;
                    // an edge of a selected group drags the whole group
                    if (ed.IsEdgeSelected(pressed)) ed.SetPrimaryEdge(ed.CurrentPiece!.Outline.IndexOf(pressed));
                    else ed.SelectOnlyEdge(ed.CurrentPiece!.Outline.IndexOf(pressed));
                    _drag = DragMode.Edge;
                    _dragPiece = ed.CurrentPiece;
                    _dragPoints = [.. ed.EdgePoints];
                }
                else if (HitNotion(pos, onlySpots: false) is { } notion) PressNotion(ed, notion);
                else if (HitLine(pos) is { } line)
                {
                    ed.SelectedLine = line;
                    _dragPoints = [.. EditorViewModel.FreeEnds(ed.CurrentPiece!, line)];
                    if (_dragPoints.Count == 0)
                    {
                        ed.Status = Loc.Instance["LineOnOutline"];
                        break;
                    }
                    _drag = DragMode.Edge;
                    _dragPiece = ed.CurrentPiece;
                }
                else if (HitGrain(pos) && ed.SelectedPoints.Count > 0 && ed.SelectedPoints.All(ed.CurrentPiece!.Grainline.Contains))
                {
                    // the selected arrow moves as a whole, its ends turn it; before that a drag moves the piece
                    ed.SelectPoints(ed.CurrentPiece!.Grainline);
                    _drag = DragMode.Point;
                    _dragPiece = ed.CurrentPiece;
                    _dragPoints = [.. ed.CurrentPiece.Grainline];
                }
                else if (HitPiece(pos) is { } piece)
                {
                    if (piece.Source != ed.CurrentPiece) ed.SelectPiece(piece.Source);
                    ed.IsPieceSelected = true;
                    _drag = DragMode.Piece;
                    _dragPiece = piece.Source;
                }
                else _drag = DragMode.Pan;
                break;
            }
            case EditorTool.Pen:
            {
                if (ed.CurrentPiece == null) ed.DrawNewPieceCommand.Execute(null);
                if (ed.CurrentPiece is not { } piece) return;
                var hit = HitPoint(pos, handles: false);
                if (_pen.Previous == null && ed.CurrentEvaluated is { IsOpen: true } unfinished) _pen.Resume(unfinished);
                else if (_pen.Previous == null && piece.Outline.Count > 0)
                {
                    // a finished outline: clicking an edge inserts a point there
                    hit = HitPoint(pos);
                    var eh = hit == null ? HitEdgeT(pos) : (-1, 0.0);
                    if (eh.Item1 >= 0)
                    {
                        ed.SplitEdgeAt(piece, eh.Item1, eh.Item2);
                        break;
                    }
                    if (hit is { } h0) ed.SelectedPointName = h0.Point;
                    else ed.Status = Loc.Instance["HintPenClosed"];
                    break;
                }
                _pen.Hit = _pen.Length == null ? hit?.Point : null;
                _penWorld = _pen.Hit != null && ed.CurrentEvaluated!.Points.TryGetValue(_pen.Hit, out var hv) ? hv : PlaceFor(pos, fromPrevious: true).At;
                _drag = DragMode.PenHandle;
                UpdateDrag();
                break;
            }
            case EditorTool.Point:
            {
                if (ed.CurrentPiece is not { } piece) return;
                var w = PlaceFor(pos).At;
                var name = ed.AddPointAt(piece, w.X, w.Y);
                if (name != null) ed.SelectedPointName = name;
                break;
            }
            case EditorTool.Line:
            case EditorTool.Curve:
            {
                if (HitPoint(pos) is not { } hp) return;
                if (_lineStart == null)
                {
                    _lineStart = hp.Point;
                    ed.SelectedPointName = hp.Point;
                }
                else
                {
                    ed.AddSegmentBetween(hp.Piece, _lineStart, hp.Point, ed.Tool == EditorTool.Curve);
                    _lineStart = hp.Point; // chain
                    ed.SelectedPointName = hp.Point;
                }
                break;
            }
            case EditorTool.Embroidery:
            {
                if (ed.CurrentPiece is not { } piece) return;
                _drag = DragMode.Embroidery;
                _stroke.Clear();
                _stroke.Add(ToWorld(pos) - Layout(piece));
                break;
            }
            case EditorTool.Dart:
            case EditorTool.Slash:
            {
                // clicking another piece works on that piece
                if (HitEdgeT(pos).Edge < 0 && (ed.Tool == EditorTool.Slash || HitDart(pos) == null) &&
                    (HitAnyEdge(pos)?.Piece ?? HitPiece(pos)?.Source.Id) is { } id && id != ed.CurrentPiece?.Id && ed.Project.FindPiece(id) is { } other)
                    ed.SelectPiece(other);
                if (ed.Tool == EditorTool.Dart && ed.PickedDart == null && HitDart(pos) is { } tip) ed.PickDart(tip);
                else if (HitOutline(pos) is not { } spot) break;
                else if (ed.Tool == EditorTool.Dart) ed.DartClick(spot);
                else ed.SlashClick(spot);
                break;
            }
            case EditorTool.Underlay:
                PressPhoto(ed, pos);
                break;
            case EditorTool.Shape:
                _shapeStart = new Snapper([], 0, GridStep).Snap(ToWorld(pos), free: _ctrlDown).At;
                _drag = DragMode.Shape;
                break;
            case EditorTool.Seam:
                if (HitAnyEdge(pos) is { } seamEdge) ed.SeamClick(seamEdge.Piece, seamEdge.Edge, _shiftDown);
                break;
            case EditorTool.Walk:
                _drag = DragMode.Walk;
                SlideWalk(ed, pos);
                break;
            case EditorTool.Measure:
                _hover = pos;
                if (_measureStart is { } from && _measureEnd == null) _measureEnd = Snap(pos, from);
                else
                {
                    _measureStart = Snap(pos, null);
                    _measureEnd = null;
                }
                break;
        }
        if (_drag != DragMode.None) e.Pointer.Capture(this);
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var pos = e.GetPosition(this);
        _hover = pos;
        TakeModifiers(e.KeyModifiers);
        if (Editor?.Tool == EditorTool.Seam)
        {
            _hoverSeamEdge = HitAnyEdge(pos) is { } seamEdge ? (seamEdge.Piece, seamEdge.Edge) : null;
            InvalidateVisual();
        }
        if (Editor is { } edc)
        {
            var piece = edc.CurrentPiece;
            var w = _drag == DragMode.None && piece != null && edc.Tool is EditorTool.Pen or EditorTool.Point
                ? PlaceFor(pos, fromPrevious: edc.Tool == EditorTool.Pen).At : ToWorld(pos) - (piece != null ? Layout(piece) : default);
            edc.CursorPosition = string.Format(Loc.Instance.Culture, "{0}x {1:0.0}   y {2:0.0} cm",
                piece != null ? piece.Name + ":  " : "", w.X, w.Y);
        }
        var he = _drag == DragMode.None && Editor?.Tool is EditorTool.Pen or EditorTool.Select && HitPoint(pos) == null ? HitEdgeT(pos).Edge : -1;
        if (he != _hoverEdge)
        {
            _hoverEdge = he;
            InvalidateVisual();
        }
        switch (_drag)
        {
            case DragMode.Pan:
                _offset += pos - _lastPointer;
                break;
            case DragMode.Walk when Editor is { } walking:
                SlideWalk(walking, pos);
                break;
            case DragMode.Embroidery when Editor?.CurrentPiece is { } piece:
            {
                var w = ToWorld(pos) - Layout(piece);
                if (Vec2.Distance(_stroke[^1], w) >= 0.15) _stroke.Add(w);
                break;
            }
        }
        _lastPointer = pos;
        UpdateDrag();
        if (_drag != DragMode.None || _lineStart != null || Editor?.Tool is EditorTool.Pen or EditorTool.Measure or EditorTool.Dart or EditorTool.Slash or EditorTool.Underlay) InvalidateVisual();
    }

    private void TakeModifiers(KeyModifiers keys) =>
        (_shiftDown, _ctrlDown, _altDown) = (keys.HasFlag(KeyModifiers.Shift), keys.HasFlag(KeyModifiers.Control), keys.HasFlag(KeyModifiers.Alt));

    /// <summary>Works out where the things being dragged are now; also called when Shift or Ctrl goes down or up meanwhile.</summary>
    private void UpdateDrag()
    {
        if (_drag == DragMode.Underlay && Editor != null) DragPhoto(Editor);
        if (Editor is not { } ed || _drag is not (DragMode.Point or DragMode.Edge or DragMode.Piece or DragMode.Shape or DragMode.Notion or DragMode.PenHandle)) return;
        if (_drag == DragMode.PenHandle)
        {
            PullHandle();
            return;
        }
        if (!_dragStarted && Vector.Distance(_lastPointer, _dragStart) <= DragThreshold) return;
        _dragStarted = true;
        var moved = (_lastPointer - _dragStart) / _scale;
        switch (_drag)
        {
            case DragMode.Piece:
                _dragDelta = new Vec2(Math.Round(moved.X, 1), Math.Round(moved.Y, 1));
                if (!_shiftDown) break;
                _dragDelta = Math.Abs(_dragDelta.X) >= Math.Abs(_dragDelta.Y) ? new Vec2(_dragDelta.X, 0) : new Vec2(0, _dragDelta.Y);
                break;
            case DragMode.Shape:
            {
                // the size is rounded, not the corner: 14 cm of movement make 14 cm wherever the drag began
                var (dx, dy) = new Snapper([], 0, GridStep).Snap(new Vec2(moved.X, moved.Y), free: _ctrlDown).At;
                if (_shiftDown) (dx, dy) = (Math.CopySign(Math.Max(Math.Abs(dx), Math.Abs(dy)), dx), Math.CopySign(Math.Max(Math.Abs(dx), Math.Abs(dy)), dy));
                ed.DraftShape(new Vec2(Math.Min(_shapeStart.X, _shapeStart.X + dx), Math.Min(_shapeStart.Y, _shapeStart.Y + dy)), Math.Abs(dx), Math.Abs(dy));
                break;
            }
            case DragMode.Notion when _notionDrag is { } notion:
                notion.MoveTo(new Vec2(moved.X, moved.Y), SnapReach / _scale, GridStep, _shiftDown, _ctrlDown);
                break;
            default:
                if (_dragPiece == null || _dragPoints.Count == 0) break;
                _pointDrag ??= new PointDrag(ed.Project, _dragPiece.Id, _dragPoints, _dragPoints[0]);
                _pointDrag.MoveTo(new Vec2(moved.X, moved.Y), SnapReach / _scale, GridStep, _shiftDown, _ctrlDown, offFold: _altDown);
                if (_drag == DragMode.Point && _pointDrag.Place.At is var held)
                    ed.CursorPosition = string.Format(Loc.Instance.Culture, "{0}:  x {1:0.0#}   y {2:0.0#} cm", _pointDrag.Primary, held.X, held.Y);
                break;
        }
    }

    /// <summary>Esc or undo during a drag: everything stays where it was. False when nothing is being dragged.</summary>
    private bool CancelDrag()
    {
        if (_drag is DragMode.None or DragMode.Pan) return false;
        if (_drag == DragMode.Shape) Editor?.ClearShape();
        EndDrag();
        InvalidateVisual();
        return true;
    }

    private void EndDrag()
    {
        _drag = DragMode.None;
        _dragStarted = false;
        _dragDelta = default;
        _dragPiece = null;
        _dragPoints = [];
        _pointDrag = null;
        _notionDrag = null;
        _photoMoved = null;
        _shiftEdge = -1;
        _penIn = _penOut = null;
        _stroke.Clear();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (Editor is { } ed) ed.CursorPosition = "";
        _hoverSeamEdge = null;
        if (_measureEnd == null) _hover = null;
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var ed = Editor;
        if (_drag != DragMode.None && e.GetPosition(this) is var last && (last != _lastPointer || _drag == DragMode.PenHandle))
        {
            _lastPointer = last;
            TakeModifiers(e.KeyModifiers);
            UpdateDrag();
        }
        var (notionDrag, shiftEdge, penIn, penOut, menu) = (_notionDrag, _shiftEdge, _penIn, _penOut, _rightDown);
        _rightDown = false;
        var (mode, started, pointDrag, dragPiece, dragPoints, delta) = (_drag, _dragStarted, _pointDrag, _dragPiece, _dragPoints, _dragDelta);
        var stroke = _stroke.ToList();
        var photo = _photoMoved;
        EndDrag();
        e.Pointer.Capture(null);
        if (ed == null) return;
        switch (mode)
        {
            case DragMode.Point or DragMode.Edge when started && pointDrag != null && dragPiece != null:
                if (pointDrag.Delta != default) ed.DragPoints(dragPiece, dragPoints, pointDrag.Delta.X, pointDrag.Delta.Y, _altDown);
                break;
            case DragMode.Pan when menu && ed.Tool == EditorTool.Select && Vector.Distance(e.GetPosition(this), _dragStart) <= DragThreshold:
                ShowMenu(ed, _dragStart);
                break;
            case DragMode.Underlay:
                ReleasePhoto(ed, photo);
                break;
            case DragMode.Notion when notionDrag != null:
                if (started && notionDrag.Delta != default) ed.MoveNotion(notionDrag.Notion, notionDrag.Delta.X, notionDrag.Delta.Y, notionDrag.Part);
                ed.ShowNotionCard();
                break;
            case DragMode.Point when !started:
            {
                var picked = dragPoints[0];
                if (_pickNext && HitPoints(_dragStart) is { Count: > 1 } here) picked = here[(here.IndexOf(picked) + 1) % here.Count];
                _pickedAt = _dragStart;
                ed.SelectedPointName = null; // a plain click on one point of the group selects only that point
                ed.SelectedPointName = picked;
                break;
            }
            case DragMode.Edge when !started && ed.HasEdgeGroup:
                ed.SelectOnlyEdge(ed.SelectedEdgeIndex);
                break;
            case DragMode.Marquee when shiftEdge >= 0 && Vector.Distance(e.GetPosition(this), _dragStart) <= DragThreshold:
                ed.ToggleEdge(shiftEdge);
                break;
            case DragMode.Shape:
                if (!started) ed.DraftShape(_shapeStart);
                ed.ShapeDrawn();
                break;
            case DragMode.Marquee when ed.CurrentEvaluated is { } framed:
            {
                var frame = new Rect(_dragStart, e.GetPosition(this)).Normalize();
                var handles = ProjectEditor.CurveHandles(framed.Source);
                ed.SelectedEdgeIndex = -1;
                ed.SelectPoints(framed.Source.Points
                    .Where(pt => !pt.IsHidden && (!pt.IsConstruction || ed.ShowConstruction || handles.Contains(pt.Name)))
                    .Where(pt => framed.Points.TryGetValue(pt.Name, out var v) && frame.Contains(ToScreen(v + Layout(framed.Source))))
                    .Select(pt => pt.Name).ToList(), add: true);
                break;
            }
            case DragMode.Piece when !started && dragPiece == ed.CurrentPiece && HitGrain(_dragStart):
                ed.SelectPoints(ed.CurrentPiece!.Grainline);
                break;
            case DragMode.Piece when dragPiece != null && delta != default:
                ed.MovePiece(dragPiece, delta.X, delta.Y);
                break;
            case DragMode.PenHandle when ed.CurrentPiece is { } piece:
                PlacePenPoint(ed, piece, penIn, penOut);
                break;
            case DragMode.Embroidery when ed.CurrentPiece is { } piece && stroke.Count > 1:
                ed.AddEmbroideryStroke(piece, stroke.SelectMany(p => new[] { Math.Round(p.X, 2), Math.Round(p.Y, 2) }).ToList());
                break;
        }
        InvalidateVisual();
    }

    /// <summary>
    /// The handles pulled out of the point under the pen: one each way, in a line. With Alt only the one for the next edge follows
    /// the pointer, so the line gets a corner. The point that closes the outline arrives on the handle it was given at the start.
    /// </summary>
    private void PullHandle()
    {
        if (Editor?.CurrentPiece is not { } piece) return;
        _penOut = Vector.Distance(_lastPointer, _dragStart) > DragThreshold ? PenDraft.Handle(_penWorld, ToWorld(_lastPointer) - Layout(piece), _shiftDown) : null;
        if (!_altDown) _penIn = (_penOut ?? (_pen.Closes ? _pen.FirstOutgoing : null)) * -1;
    }

    private void PlacePenPoint(EditorViewModel ed, Piece piece, Vec2? incoming, Vec2? outgoing)
    {
        var name = ed.PenClick(piece, _pen.Previous, _pen.Hit, _penWorld.X, _penWorld.Y, _pen.Outgoing, incoming, closes: _pen.Closes);
        if (name == null) return;
        _pen.Placed(name, outgoing);
        ed.DrawnPieceId = _pen.Previous != null ? piece.Id : null;
    }

    /// <summary>Backspace or Delete with the pen: the last point goes away with the edge that leads to it.</summary>
    private bool PenStepBack(EditorViewModel ed)
    {
        if (ed is not { Tool: EditorTool.Pen, CurrentPiece: { } piece } || _pen.Previous is not { } last) return false;
        _steppingBack = true; // the point the pen stands on is about to disappear
        var line = ed.PenStepBack(piece, last, _pen.LastIsNew);
        _steppingBack = false;
        if (!_pen.SteppedBack(line) && line != null && ed.CurrentEvaluated is { } now) _pen.Resume(now);
        ed.DrawnPieceId = _pen.Previous != null ? piece.Id : null;
        InvalidateVisual();
        return true;
    }

    private void PressNotion(EditorViewModel ed, (Accessory Notion, NotionPart Part, Vec2 At) hit)
    {
        if (hit.Notion.PieceId != ed.CurrentPiece?.Id && ed.Project.FindPiece(hit.Notion.PieceId) is { } owner) ed.SelectPiece(owner);
        ed.SelectedNotion = hit.Notion;
        _drag = DragMode.Notion;
        _notionDrag = new NotionDrag(ed.Project, hit.Notion, hit.Part, hit.At);
    }

    /// <summary>Enter after typing a length: the edge gets it in the direction of the pointer.</summary>
    private bool PlaceTypedLength(EditorViewModel ed)
    {
        if (_pen.Length == null || ed.CurrentPiece is not { } piece || ed.CurrentEvaluated?.Points.TryGetValue(_pen.Previous ?? "", out var from) != true) return false;
        _pen.Hit = null;
        _penWorld = PlaceFor(_hover ?? ToScreen(from + Layout(piece)) + new Point(100, 0), fromPrevious: true).At;
        PlacePenPoint(ed, piece, null, null);
        InvalidateVisual();
        return true;
    }

    /// <summary>Digits typed while an edge is drawn are its length.</summary>
    private bool TypeLength(Key key)
    {
        var sign = key switch
        {
            >= Key.D0 and <= Key.D9 => (char)('0' + (key - Key.D0)),
            >= Key.NumPad0 and <= Key.NumPad9 => (char)('0' + (key - Key.NumPad0)),
            Key.OemComma or Key.OemPeriod or Key.Decimal => '.',
            _ => '\0',
        };
        if (key == Key.Back ? !_pen.Backspace() : sign == '\0' || !_pen.Type(sign)) return false;
        InvalidateVisual();
        return true;
    }

    private bool ModifierChanged(Key key, bool down)
    {
        if (key is Key.LeftShift or Key.RightShift) _shiftDown = down;
        else if (key is Key.LeftCtrl or Key.RightCtrl) _ctrlDown = down;
        else if (key is Key.LeftAlt or Key.RightAlt) _altDown = down;
        else return false;
        UpdateDrag();
        InvalidateVisual();
        // Alt alone would move the focus to the window menu in the middle of a drag
        return _drag != DragMode.None;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Editor == null) return;
        if (ModifierChanged(e.Key, true)) e.Handled = true;
        else if (e.Key == Key.Space)
        {
            _spaceDown = true;
            Cursor = new Cursor(StandardCursorType.Hand);
            e.Handled = true;
        }
        else e.Handled = HandleShortcut(e.Key, e.KeyModifiers);
    }

    /// <summary>A key of the drawing tools; the view passes them on when the focus is elsewhere on the pattern tab.</summary>
    public bool HandleShortcut(Key key, KeyModifiers modifiers)
    {
        if (Editor is not { } ed) return false;
        switch (key)
        {
            case Key.Escape when CancelDrag():
                return true;
            case Key.Escape when ed.Tool == EditorTool.Pen && _pen.ClearTyped():
                InvalidateVisual();
                return true;
            case Key.Enter when ed.Tool == EditorTool.Pen && PlaceTypedLength(ed):
                return true;
            case Key.Enter when ed.Tool == EditorTool.Shape && ed.ShapePreview != null:
                ed.CreateShapeCommand.Execute(null);
                return true;
            case Key.Enter when ed.Tool == EditorTool.Walk:
                ed.WalkNotchesCommand.Execute(null);
                return true;
            case Key.Left or Key.Up or Key.Right or Key.Down when ed.Tool == EditorTool.Walk:
                ed.StepWalk((key is Key.Left or Key.Up ? -1 : 1) * (modifiers.HasFlag(KeyModifiers.Shift) ? 1 : 0.1));
                return true;
            case Key.Escape when ed.Tool == EditorTool.Shape && ed.ClearShape():
                return true;
            case Key.Enter when ed.Tool == EditorTool.Pen:
                ResetTool();
                InvalidateVisual();
                return true;
            case Key.V when modifiers == KeyModifiers.None:
                ed.Tool = EditorTool.Select;
                return true;
            case Key.P when modifiers == KeyModifiers.None:
                ed.Tool = EditorTool.Pen;
                return true;
            case Key.S when modifiers == KeyModifiers.None:
                ed.Tool = EditorTool.Seam;
                return true;
            case Key.M when modifiers == KeyModifiers.None:
                ed.Tool = EditorTool.Measure;
                return true;
            case Key.D when modifiers == KeyModifiers.None:
                ed.Tool = EditorTool.Dart;
                return true;
            case Key.X when modifiers == KeyModifiers.None:
                ed.Tool = EditorTool.Slash;
                return true;
            case Key.R when modifiers == KeyModifiers.None:
                ed.Tool = EditorTool.Shape;
                return true;
            case Key.C when modifiers == KeyModifiers.Control && ed.CurrentPiece != null:
                ed.CopyPieceCommand.Execute(null);
                return true;
            case Key.V when modifiers == KeyModifiers.Control && ed.CanPastePiece:
                ed.Tool = EditorTool.Select;
                ed.PastePieceCommand.Execute(null);
                return true;
            case Key.D when modifiers == KeyModifiers.Control && ed.CurrentPiece != null:
                ed.Tool = EditorTool.Select;
                ed.DuplicatePieceCommand.Execute(null);
                return true;
            case Key.Delete or Key.Back when ed.Tool == EditorTool.Pen && _pen.Typed == "" && (key == Key.Back || ed.SelectedPointName == _pen.Previous) && PenStepBack(ed):
                return true;
            case Key.Delete when ed.PickedDart != null:
                ed.RemovePickedDart();
                return true;
            case Key.A when modifiers == KeyModifiers.Control && ed.CurrentPiece is { } all:
                ed.Tool = EditorTool.Select;
                ed.SelectPoints(all.Points.Where(pt => !pt.IsHidden).Select(pt => pt.Name));
                return true;
            case Key.Escape when ed.Tool is EditorTool.Dart or EditorTool.Slash && ed.ClearConstruction():
                return true;
            case Key.Escape when ed.Tool == EditorTool.Seam && ed.ClearSeamDraft():
                return true;
            case Key.Escape when ed.Tool == EditorTool.Underlay && ed.ClearUnderlayMarks():
                return true;
            case Key.Escape when ed.Tool == EditorTool.Measure && _measureStart != null:
                _measureStart = _measureEnd = null;
                InvalidateVisual();
                return true;
            case Key.Escape when ed.Tool == EditorTool.Select:
                ed.ClearSelection();
                return true;
            case Key.Escape when ed.Tool == EditorTool.Pen && _pen.Previous != null:
                ResetTool();
                InvalidateVisual();
                return true;
            case Key.Escape:
                _lineStart = null;
                ed.Tool = EditorTool.Select;
                InvalidateVisual();
                return true;
            case Key.Delete when ed.SelectedPointName != null || ed.Tool == EditorTool.Select:
                return ed.RemoveSelection();
            case Key.Left or Key.Right or Key.Up or Key.Down:
            {
                var step = modifiers.HasFlag(KeyModifiers.Shift) ? 1 : 0.1;
                var (dx, dy) = key switch { Key.Left => (-step, 0.0), Key.Right => (step, 0.0), Key.Up => (0.0, -step), _ => (0.0, step) };
                return ed.MoveSelection(dx, dy);
            }
            case Key.F:
                ZoomToFit();
                return true;
        }
        return ed.Tool == EditorTool.Pen && modifiers == KeyModifiers.None && TypeLength(key);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (ModifierChanged(e.Key, false)) e.Handled = true;
        if (e.Key == Key.Space)
        {
            _spaceDown = false;
            Cursor = null;
            e.Handled = true;
        }
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (!_fitted) Avalonia.Threading.Dispatcher.UIThread.Post(ZoomToFit);
    }

    /// <summary>Tool changes cancel a pending line.</summary>
    public void ResetTool()
    {
        _lineStart = null;
        _pen.Reset();
        if (Editor != null) Editor.DrawnPieceId = null;
        if (Editor?.Tool != EditorTool.Measure) _measureStart = _measureEnd = null;
        _hoverSeamEdge = null;
    }
}
