using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SewingCAD.App.Localization;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Export;
using SewingCAD.Core.Expressions;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Model;

namespace SewingCAD.App.ViewModels;

public abstract class RowBase(EditorViewModel editor) : ObservableObject
{
    protected EditorViewModel Editor { get; } = editor;
    public virtual void Refresh() => OnPropertyChanged(string.Empty);

    internal static bool TryNumber(string? s, out double v) =>
        double.TryParse((s ?? "").Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && double.IsFinite(v);

    /// <summary>Applies a typed number; anything else is refused with a message (the box then shows the old value again).</summary>
    protected void SetNumber(string? text, Action<double> set, bool positive = false)
    {
        if (!TryNumber(text, out var v)) Editor.ShowError(Loc.Instance.Format("NotANumber", text ?? ""));
        else if (positive && v <= 0) Editor.ShowError(Loc.T("MustBePositive"));
        else Editor.Apply(_ => set(v));
    }

    /// <summary>Applies a typed formula; one that cannot be read is refused with a message.</summary>
    protected void SetFormula(string? text, Action<string> set)
    {
        text ??= "";
        if (!Expression.TryParse(text, out _, out var error)) Editor.ShowError(error!);
        else if (Editor.Apply(_ => set(text))) Editor.HintFormula(text);
    }

    protected static string Num(double v) => v.ToString("0.##", Loc.Instance.Culture);
}

public sealed partial class MeasurementRow(EditorViewModel editor, Measurement model) : RowBase(editor)
{
    public Measurement Model { get; } = model;

    private string Standard => NameLocalizer.Translate(Model.Name, "en");

    /// <summary>A readable name for the standard measurements ("Waist"), null for the user's own.</summary>
    public string? Label => ProjectTemplates.Standard.Any(m => m.Name == Standard) ? Loc.T("Meas_" + Standard) : null;
    public bool HasLabel => Label != null;

    public string Name
    {
        get => Model.Name;
        set
        {
            if (value == Model.Name) return;
            // renaming rewrites every formula that uses the name
            Editor.Apply(p => Renaming.RenameName(p, Model.Name, value?.Trim() ?? ""));
        }
    }

    private double Current => Editor.Evaluated.Values.GetValueOrDefault(Model.Name, Model.Value);
    private string? _refused;

    /// <summary>Value for the active profile (or default).</summary>
    public string Value
    {
        get => Num(Current);
        set
        {
            var isNumber = TryNumber(value, out var v);
            // leaving the box writes its text back; that must not round the stored value
            if (value == Value) Refuse(null);
            else if (!isNumber) Refuse(Loc.Instance.Format("NotANumber", value ?? ""));
            else if (!MeasurementRange.IsPossible(v)) Refuse(MeasurementRange.Problem(Editor.Project, Model.Name, v));
            else Editor.SetMeasurementValue(Model, v);
        }
    }

    /// <summary>Why the typed text was not taken over, or what is odd about the value.</summary>
    public string? Problem => _refused ?? MeasurementRange.Problem(Editor.Project, Model.Name, Current);
    public bool HasProblem => Problem != null;

    /// <summary>The formulas of the pattern use it. With the unused ones shown as well, those are faint.</summary>
    public bool IsUsed => Editor.IsMeasurementUsed(Model.Name);
    public bool IsShown => IsUsed || Editor.ShowAllMeasurements || !HasLabel;
    public double Opacity => IsUsed || !Editor.ShowAllMeasurements ? 1 : 0.6;
    public string Tip => IsUsed ? Description : (Description.Length > 0 ? Description + "\n" : "") + Loc.T("MeasurementUnused");
    internal void ShownChanged()
    {
        OnPropertyChanged(nameof(IsShown));
        OnPropertyChanged(nameof(Opacity));
    }

    private void Refuse(string? reason)
    {
        _refused = reason;
        OnPropertyChanged(nameof(Problem));
        OnPropertyChanged(nameof(HasProblem));
    }

    /// <summary>A refused text is forgotten with the next change of the project.</summary>
    public override void Refresh()
    {
        _refused = null;
        base.Refresh();
    }

    public string Description
    {
        get => Model.Description;
        set => Editor.Apply(_ => Model.Description = value);
    }

    [RelayCommand]
    private void Remove() => Editor.Apply(p => ProjectEditor.RemoveMeasurement(p, Model.Name));
}

public sealed partial class VariableRow(EditorViewModel editor, Variable model) : RowBase(editor)
{
    public Variable Model { get; } = model;

    public string Name
    {
        get => Model.Name;
        set
        {
            if (value == Model.Name) return;
            // renaming rewrites every formula that uses the name
            Editor.Apply(p => Renaming.RenameName(p, Model.Name, value?.Trim() ?? ""));
        }
    }

    public string Formula
    {
        get => Model.Formula;
        set
        {
            if (value != Model.Formula && Editor.Apply(p => ProjectEditor.SetVariable(p, Model.Name, value))) Editor.HintFormula(value);
        }
    }

    public string? FormulaError => Editor.Evaluated.ErrorAt(FormulaKey.Variable(Model.Name));
    public bool HasFormulaError => FormulaError != null;

    public string Result => Editor.Evaluated.Values.TryGetValue(Model.Name, out var v) ? "= " + Num(v) : "⚠";

    public string Description
    {
        get => Model.Description;
        set => Editor.Apply(_ => Model.Description = value);
    }

    [RelayCommand]
    private void Remove() => Editor.Apply(p => ProjectEditor.RemoveVariable(p, Model.Name));
}

public sealed partial class PieceRow(EditorViewModel editor, Piece model) : RowBase(editor)
{
    public Piece Model { get; private set; } = model;
    /// <summary>Undo reads the project anew: the row goes on with the new object of the same piece.</summary>
    internal void Bind(Piece piece) => Model = piece;

    public string Name
    {
        get => Model.Name;
        set
        {
            // formulas that name the piece ("front.A.x") follow the new name
            if (!string.IsNullOrWhiteSpace(value) && value != Model.Name) Editor.RenamePiece(Model, value);
        }
    }

    public string MaterialId
    {
        get => Model.MaterialId;
        set
        {
            if (value != null && value != Model.MaterialId) Editor.Apply(p => ProjectEditor.AssignMaterial(p, Model.Id, value));
        }
    }

    public MaterialRow? Material
    {
        get => Editor.Materials.FirstOrDefault(m => m.Model.Id == Model.MaterialId);
        set
        {
            if (value != null) MaterialId = value.Model.Id;
        }
    }

    public string ColorHex => Editor.Project.FindMaterial(Model.MaterialId)?.Color ?? "#CCCCCC";

    public int CutCount
    {
        get => Model.CutCount;
        set => Editor.Apply(_ => Model.CutCount = Math.Max(1, value));
    }

    public bool CutOnFold
    {
        get => Model.CutOnFold;
        set => Editor.Apply(_ => Model.CutOnFold = value);
    }

    public bool MirroredPair
    {
        get => Model.MirroredPair;
        set => Editor.Apply(_ => Model.MirroredPair = value);
    }

    public string SeamAllowance
    {
        get => Model.SeamAllowance;
        set
        {
            if (value != Model.SeamAllowance) SetFormula(value, v => Model.SeamAllowance = v);
        }
    }

    public string? SeamAllowanceError => Editor.Evaluated.ErrorAt(FormulaKey.SeamAllowance(Model.Id));
    public bool HasSeamAllowanceError => SeamAllowanceError != null;

    public string Notes
    {
        get => Model.Notes;
        set => Editor.Apply(_ => Model.Notes = value);
    }

    public string Region
    {
        get => Model.Placement.Region;
        set => Editor.Apply(p => ProjectEditor.SetRegion(p, Model.Id, value ?? "front"));
    }

    public string PlacementTop
    {
        get => Num(Model.Placement.Top);
        set => SetNumber(value, v => Model.Placement.Top = v);
    }

    public string PlacementOffset
    {
        get => Num(Model.Placement.Offset);
        set => SetNumber(value, v => Model.Placement.Offset = v);
    }

    public bool PlacementMirror
    {
        get => Model.Placement.Mirror;
        set => Editor.Apply(_ => Model.Placement.Mirror = value);
    }

    public bool Hidden3D
    {
        get => Model.Placement.Hidden;
        set => Editor.Apply(_ => Model.Placement.Hidden = value);
    }

    public bool Folded3D
    {
        get => Model.Placement.Folded;
        set => Editor.Apply(_ => Model.Placement.Folded = value);
    }

    public string Summary
    {
        get
        {
            var ev = Editor.Evaluated.Piece(Model.Id);
            if (ev == null || Editor.IsBroken(ev)) return "⚠";
            return Loc.Numbers($"{ev.Bounds.Width:0.#} × {ev.Bounds.Height:0.#} cm • {Model.CutCount}×");
        }
    }

    public bool HasError => Editor.Evaluated.Piece(Model.Id) is { } ev && Editor.IsBroken(ev);
}

public sealed partial class PointRow(EditorViewModel editor, Piece piece, PatternPoint model) : RowBase(editor)
{
    public Piece Piece { get; private set; } = piece;
    public PatternPoint Model { get; private set; } = model;
    /// <summary>Shows another point in the same row: its boxes need not be built again.</summary>
    internal void Bind(Piece piece, PatternPoint point) => (Piece, Model) = (piece, point);

    [ObservableProperty] private bool _isSelected;
    /// <summary>The formulas of the selected point use this one.</summary>
    [ObservableProperty] private bool _isReferenced;

    /// <summary>What the formulas come to, shown under the selected point.</summary>
    public string Result => Editor.Evaluated.Piece(Piece.Id)?.Points.TryGetValue(Model.Name, out var v) == true
        ? Loc.Numbers($"= {v.X:0.0#}; {v.Y:0.0#} cm") : "⚠";

    public string Name
    {
        get => Model.Name;
        set
        {
            if (value == Model.Name) return;
            var old = Model.Name;
            if (Editor.Apply(p => ProjectEditor.RenamePoint(p, Piece.Id, old, value)) && Editor.SelectedPointName == old)
                Editor.SelectedPointName = value;
        }
    }

    public string X
    {
        get => Model.X;
        set
        {
            if (value != Model.X && Editor.Apply(p => ProjectEditor.SetPoint(p, Piece.Id, Model.Name, value, Model.Y))) Editor.HintFormula(value);
        }
    }

    public string Y
    {
        get => Model.Y;
        set
        {
            if (value != Model.Y && Editor.Apply(p => ProjectEditor.SetPoint(p, Piece.Id, Model.Name, Model.X, value))) Editor.HintFormula(value);
        }
    }

    public string? XError => Editor.Evaluated.ErrorAt(FormulaKey.Point(Piece.Id, Model.Name, 'x'));
    public bool HasXError => XError != null;
    public string? YError => Editor.Evaluated.ErrorAt(FormulaKey.Point(Piece.Id, Model.Name, 'y'));
    public bool HasYError => YError != null;
    // a long formula does not fit in its box: the tooltip shows it whole (or what is wrong with it)
    public string XTip => XError ?? X;
    public string YTip => YError ?? Y;

    /// <summary>Points that only serve formulas are listed faintly.</summary>
    public double Opacity => Model.IsHidden ? 0.55 : 1;

    public bool IsConstruction
    {
        get => Model.IsConstruction;
        set => Editor.Apply(_ => Model.IsConstruction = value);
    }

    public string Value =>
        Editor.Evaluated.Piece(Piece.Id)?.Points.TryGetValue(Model.Name, out var v) == true ? $"({Num(v.X)}; {Num(v.Y)})" : "⚠";

    public bool IsNotch
    {
        get => Piece.Notches.Contains(Model.Name);
        set => Editor.Apply(_ =>
        {
            if (value && !Piece.Notches.Contains(Model.Name)) Piece.Notches.Add(Model.Name);
            else if (!value) Piece.Notches.Remove(Model.Name);
        });
    }

    [RelayCommand]
    private void Remove() => Editor.RemovePointRow(this);

    [RelayCommand]
    private void Select() => Editor.SelectedPointName = Model.Name;
}

public sealed partial class SegmentRow(EditorViewModel editor, Piece piece, Segment model, bool isInternal) : RowBase(editor)
{
    public Piece Piece { get; private set; } = piece;
    public Segment Model { get; private set; } = model;
    /// <summary>Shows another edge in the same card.</summary>
    internal void Bind(Piece piece, Segment segment) => (Piece, Model) = (piece, segment);
    public bool IsInternal { get; } = isInternal;
    public int Index { get; set; }
    public string Number => (Index + 1).ToString(CultureInfo.InvariantCulture);
    public string AccessibleName => Loc.Instance.Format("EdgeNumber", Number);

    public IReadOnlyList<string> PointNames => Editor.CurrentPointNames;
    public static IReadOnlyList<SegmentKind> Kinds { get; } = Enum.GetValues<SegmentKind>();

    public SegmentKind Kind
    {
        get => Model.Kind;
        set
        {
            if (value == Model.Kind) return;
            Editor.Apply(p =>
            {
                if (value != SegmentKind.Line && Model.Control1 == null)
                {
                    // create a control point in the middle so the curve is immediately visible
                    var ev = Editor.Evaluated.Piece(Piece.Id)!;
                    var a = ev.Points[Model.From];
                    var b = ev.Points[Model.To];
                    var mid = (a + b) / 2 + (b - a).Perp.Normalized * (Core.Geometry.Vec2.Distance(a, b) * 0.15);
                    var name = Editor.NextPointName(Piece);
                    ProjectEditor.SetPoint(p, Piece.Id, name, Expression.FormatNumber(mid.X), Expression.FormatNumber(mid.Y), true);
                    Model.Control1 = name;
                }
                if (value == SegmentKind.Cubic && Model.Control2 == null) Model.Control2 = Model.Control1;
                Model.Kind = value;
                if (value == SegmentKind.Line) Model.Control1 = Model.Control2 = null;
                if (value == SegmentKind.Quadratic) Model.Control2 = null;
            });
        }
    }

    public string From
    {
        get => Model.From;
        set => SetPointRef(value, (s, v) => s.From = v);
    }

    public string To
    {
        get => Model.To;
        set => SetPointRef(value, (s, v) => s.To = v);
    }

    public string? Control1
    {
        get => Model.Control1;
        set => SetPointRef(value, (s, v) => s.Control1 = v);
    }

    public string? Control2
    {
        get => Model.Control2;
        set => SetPointRef(value, (s, v) => s.Control2 = v);
    }

    public bool IsCurve => Model.Kind != SegmentKind.Line;
    public bool IsCubic => Model.Kind == SegmentKind.Cubic;

    private void SetPointRef(string? value, Action<Segment, string> set)
    {
        if (string.IsNullOrEmpty(value)) return;
        Editor.Apply(_ =>
        {
            if (Piece.FindPoint(value) == null) throw new EditException(Core.Localization.CoreText.F("No point '{0}'", value));
            set(Model, value);
        });
    }

    public string SeamAllowance
    {
        get => Model.SeamAllowance ?? "";
        set
        {
            if (string.IsNullOrWhiteSpace(value)) Editor.Apply(_ => Model.SeamAllowance = null);
            else SetFormula(value, v => Model.SeamAllowance = v);
        }
    }

    public string? SeamAllowanceError => IsInternal ? null : Editor.Evaluated.ErrorAt(FormulaKey.EdgeSeamAllowance(Piece.Id, Index));
    public bool HasSeamAllowanceError => SeamAllowanceError != null;

    public bool IsFold
    {
        get => Model.IsFold;
        set => Editor.Apply(_ => Model.IsFold = value);
    }

    public string Label
    {
        get => Model.Label;
        set => Editor.Apply(_ => Model.Label = value ?? "");
    }

    public string Length
    {
        get
        {
            var ev = Editor.Evaluated.Piece(Piece.Id);
            var list = IsInternal ? ev?.InternalLines : ev?.Edges;
            var seg = list?.FirstOrDefault(e => e.Source == Model);
            return seg == null ? "⚠" : Loc.Numbers($"{seg.Length:0.0} cm");
        }
    }

    public bool IsSelected => IsInternal ? Editor.SelectedLine == Model : Editor.IsEdgeSelected(Model);

    /// <summary>The boxes of an edge are built only for the card that is open: the one clicked last.</summary>
    public bool IsOpen => IsInternal ? IsSelected : Editor.SelectedEdgeIndex == Index && Editor.CurrentPiece == Piece;
    /// <summary>What the open part of the card shows; null keeps it empty.</summary>
    public SegmentRow? Opened => IsOpen ? this : null;

    /// <summary>The closed card: "A → B", a bent arrow for a curve, and the label.</summary>
    public string Title => $"{Model.From} {(IsCurve ? "⤳" : "→")} {Model.To}" + (string.IsNullOrWhiteSpace(Model.Label) ? "" : $"  ·  {Model.Label}");
    public string TitleTip => $"{Loc.T("Kind_" + Model.Kind)}: {Title}";

    public void SelectionChanged()
    {
        OnPropertyChanged(nameof(IsSelected));
        OnPropertyChanged(nameof(IsOpen));
        OnPropertyChanged(nameof(Opened));
    }

    [RelayCommand]
    private void Remove() => Editor.RemoveSegmentRow(this);

    [RelayCommand]
    private void MoveUp() => Editor.MoveSegmentRow(this, -1);

    [RelayCommand]
    private void MoveDown() => Editor.MoveSegmentRow(this, 1);

    [RelayCommand]
    private void Select()
    {
        if (IsInternal) Editor.SelectedLine = IsOpen ? null : Model;
        else Editor.SelectedEdgeIndex = IsOpen ? -1 : Index;
    }
}

public sealed partial class MaterialRow(EditorViewModel editor, Material model) : RowBase(editor)
{
    public Material Model { get; } = model;

    public string Name
    {
        get => Model.Name;
        set => Editor.Apply(_ => Model.Name = value);
    }

    public bool CutFolded
    {
        get => Model.CutFolded;
        set { if (value != Model.CutFolded) Editor.Apply(_ => Model.CutFolded = value); }
    }

    public string Fabric
    {
        get => Model.Fabric;
        set => Editor.Apply(_ => Model.Fabric = value ?? FabricTypes.Cotton);
    }

    public string Color
    {
        get => Model.Color;
        set
        {
            if (ColorUtil.IsValid(value)) Editor.Apply(_ => Model.Color = ColorUtil.Normalize(value));
            else OnPropertyChanged();
        }
    }

    public Avalonia.Media.Color AvaloniaColor
    {
        get => Avalonia.Media.Color.Parse(Model.Color);
        set => Color = $"#{value.R:X2}{value.G:X2}{value.B:X2}";
    }

    public string Pattern
    {
        get => Model.Pattern;
        set => Editor.Apply(_ => Model.Pattern = value ?? "none");
    }

    public string PatternColor
    {
        get => Model.PatternColor ?? "";
        set
        {
            if (string.IsNullOrWhiteSpace(value)) Editor.Apply(_ => Model.PatternColor = null);
            else if (ColorUtil.IsValid(value)) Editor.Apply(_ => Model.PatternColor = ColorUtil.Normalize(value));
        }
    }

    public Avalonia.Media.Color AvaloniaPatternColor
    {
        get => Avalonia.Media.Color.Parse(string.IsNullOrEmpty(Model.PatternColor) ? "#FFFFFF" : Model.PatternColor);
        set => PatternColor = $"#{value.R:X2}{value.G:X2}{value.B:X2}";
    }

    public string Gsm
    {
        get => Model.Gsm.HasValue ? Num(Model.Gsm.Value) : "";
        set
        {
            if (string.IsNullOrWhiteSpace(value)) Editor.Apply(_ => Model.Gsm = null);
            else SetNumber(value, v => Model.Gsm = v, positive: true);
        }
    }

    public string Width
    {
        get => Num(Model.Width);
        set => SetNumber(value, v => Model.Width = v, positive: true);
    }

    public string Shrinkage
    {
        get => Num(Model.Shrinkage);
        set => SetNumber(value, v => Model.Shrinkage = Math.Clamp(v, 0, Core.Export.MaterialLayout.MaxShrinkage));
    }

    public string Notes
    {
        get => Model.Notes;
        set => Editor.Apply(_ => Model.Notes = value);
    }

    public string Display => Model.Name;
    public int UsageCount => Editor.Project.Pieces.Count(p => p.MaterialId == Model.Id);

    [RelayCommand]
    private void Remove() => Editor.RemoveMaterialRow(this);

    public override string ToString() => Model.Name;
}

public sealed partial class AccessoryRow(EditorViewModel editor, Accessory model) : RowBase(editor)
{
    public string Sets
    {
        get => Model.Sets.ToString(System.Globalization.CultureInfo.InvariantCulture);
        set
        {
            if (int.TryParse(value, out var n) && n is >= 1 and <= 100 && n != Model.Sets) Editor.Apply(_ => Model.Sets = n);
            else OnPropertyChanged();
        }
    }

    public Accessory Model { get; } = model;
    /// <summary>Picked on the canvas.</summary>
    public bool IsSelected => Editor.SelectedNotion == Model;
    public void SelectionChanged() => OnPropertyChanged(nameof(IsSelected));

    public string Type
    {
        get => Model.Type;
        set => Editor.Apply(_ =>
        {
            Model.Type = value ?? AccessoryTypes.Button;
            // a button made into an elastic has no end yet
            if (AccessoryTypes.IsLinear(Model.Type) && (Model.X2 == null || Model.Y2 == null))
                (Model.X2, Model.Y2) = (Model.X, FormulaMath.Shift(Model.Y, 15));
        });
    }

    public bool IsCutToLength => AccessoryTypes.IsCutToLength(Model.Type);
    public string CutLength { get => Model.CutLength ?? ""; set => SetOptionalFormula(value, v => Model.CutLength = v); }

    public string Name
    {
        get => Model.Name;
        set => Editor.Apply(_ => Model.Name = value);
    }

    public string PieceName => Editor.Project.FindPiece(Model.PieceId)?.Name ?? "?";

    public PieceRow? Piece
    {
        get => Editor.Pieces.FirstOrDefault(p => p.Model.Id == Model.PieceId);
        set
        {
            if (value != null) Editor.Apply(_ => Model.PieceId = value.Model.Id);
        }
    }

    public string X { get => Model.X; set => SetFormula(value, v => Model.X = v); }
    public string Y { get => Model.Y; set => SetFormula(value, v => Model.Y = v); }
    public string X2 { get => Model.X2 ?? ""; set => SetOptionalFormula(value, v => Model.X2 = v); }
    public string Y2 { get => Model.Y2 ?? ""; set => SetOptionalFormula(value, v => Model.Y2 = v); }

    private void SetOptionalFormula(string value, Action<string?> set)
    {
        if (string.IsNullOrWhiteSpace(value)) Editor.Apply(_ => set(null));
        else SetFormula(value, set);
    }

    public string Size
    {
        get => Num(Model.Size);
        set => SetNumber(value, v => Model.Size = v, positive: true);
    }

    public string Count
    {
        get => Model.Count.ToString(CultureInfo.InvariantCulture);
        set
        {
            if (int.TryParse(value, out var v) && v > 0) Editor.Apply(_ => Model.Count = v);
            else Editor.ShowError(Loc.T("WholeNumber"));
        }
    }

    public string Color
    {
        get => Model.Color;
        set
        {
            if (ColorUtil.IsValid(value)) Editor.Apply(_ => Model.Color = ColorUtil.Normalize(value));
        }
    }

    public Avalonia.Media.Color AvaloniaColor
    {
        get => Avalonia.Media.Color.Parse(Model.Color);
        set => Color = $"#{value.R:X2}{value.G:X2}{value.B:X2}";
    }

    public string Finish
    {
        get => Model.Finish;
        set => Editor.Apply(_ => Model.Finish = value ?? "plastic");
    }

    public string Text
    {
        get => Model.Text;
        set => Editor.Apply(_ => Model.Text = value ?? "");
    }

    [RelayCommand]
    private void Remove() => Editor.RemoveAccessoryRow(this);
}

public sealed partial class SeamRow(EditorViewModel editor, Seam model) : RowBase(editor)
{
    public Seam Model { get; } = model;

    public string Name
    {
        get => Model.Name;
        set => Editor.Apply(_ => Model.Name = value);
    }

    public PieceRow? PieceA
    {
        get => Editor.Pieces.FirstOrDefault(p => p.Model.Id == Model.PieceA);
        set
        {
            if (value != null) Editor.Apply(_ => { Model.PieceA = value.Model.Id; Model.EdgeA = 0; });
        }
    }

    public PieceRow? PieceB
    {
        get => Editor.Pieces.FirstOrDefault(p => p.Model.Id == Model.PieceB);
        set
        {
            if (value != null) Editor.Apply(_ => { Model.PieceB = value.Model.Id; Model.EdgeB = 0; });
        }
    }

    public IEnumerable<string> EdgesA => EdgeNames(Model.PieceA);
    public IEnumerable<string> EdgesB => EdgeNames(Model.PieceB);

    internal EditorViewModel EditorModel => Editor;

    internal IEnumerable<string> EdgeNames(string pieceId)
    {
        var piece = Editor.Project.FindPiece(pieceId);
        if (piece == null) return [];
        return piece.Outline.Select((s, i) => $"{i + 1}: {s.From}–{s.To}" + (string.IsNullOrEmpty(s.Label) ? "" : $" ({s.Label})"));
    }

    public string? EdgeA
    {
        get => EdgesA.ElementAtOrDefault(Model.EdgeA);
        set => SetEdge(value, i => Model.EdgeA = i);
    }

    public string? EdgeB
    {
        get => EdgesB.ElementAtOrDefault(Model.EdgeB);
        set => SetEdge(value, i => Model.EdgeB = i);
    }

    private void SetEdge(string? value, Action<int> set)
    {
        if (value == null) return;
        var colon = value.IndexOf(':');
        if (colon > 0 && int.TryParse(value[..colon], out var n)) Editor.Apply(_ => set(n - 1));
    }

    public string ThreadColor
    {
        get => string.IsNullOrEmpty(Model.ThreadColor) ? Editor.Project.ThreadColor : Model.ThreadColor;
        set
        {
            if (ColorUtil.IsValid(value)) Editor.Apply(_ => Model.ThreadColor = ColorUtil.Normalize(value));
        }
    }

    public Avalonia.Media.Color AvaloniaThreadColor
    {
        get => Avalonia.Media.Color.Parse(ThreadColor);
        set => ThreadColor = $"#{value.R:X2}{value.G:X2}{value.B:X2}";
    }

    public string TopstitchRows
    {
        get => Model.TopstitchRows.ToString(CultureInfo.InvariantCulture);
        set
        {
            if (int.TryParse(value, out var v) && v >= 0) Editor.Apply(_ => Model.TopstitchRows = Math.Min(v, 3));
        }
    }

    /// <summary>Intended length difference ("3" cm, "-15%"), empty = none.</summary>
    public string Ease
    {
        get => Model.Ease ?? "";
        set => Editor.Apply(p => ProjectEditor.SetSeamEase(p, Model.Id, value));
    }

    private SeamLengths Lengths => SeamCheck.Measure(Editor.Evaluated, Model);

    public string LengthCheck
    {
        get
        {
            var m = Lengths;
            if (m.Error != null) return "⚠";
            return m.Ok ? Loc.Numbers($"✓ {m.A:0.0} cm") : Loc.Numbers($"⚠ {m.Excess:+0.0;-0.0} cm");
        }
    }

    public bool IsLengthOk => Lengths.Ok;

    public string LengthDetails
    {
        get
        {
            var m = Lengths;
            return m.Error ?? Loc.Instance.Format(m.Whole ? "SeamLengthsWhole" : "SeamLengthsHalf", Loc.Numbers($"{m.A:0.0}"), Loc.Numbers($"{m.B:0.0}"), Loc.Numbers($"{m.Ease:0.0}"));
        }
    }

    /// <summary>Set when the pattern check points at this seam.</summary>
    [ObservableProperty] private bool _isHighlighted;

    public IReadOnlyList<SeamEdgeRow> MoreA => Model.MoreA.Select(e => new SeamEdgeRow(this, e, Model.MoreA)).ToList();
    public IReadOnlyList<SeamEdgeRow> MoreB => Model.MoreB.Select(e => new SeamEdgeRow(this, e, Model.MoreB)).ToList();

    [RelayCommand]
    private void AddEdgeToA() => AddEdge(true);

    [RelayCommand]
    private void AddEdgeToB() => AddEdge(false);

    /// <summary>Adds the next free edge: the selected one if it is not in the seam yet, otherwise the first free one.</summary>
    private void AddEdge(bool sideA) => Editor.Apply(p =>
    {
        var taken = Model.AllEdges().ToHashSet();
        var candidates = p.Pieces.SelectMany(x => Enumerable.Range(0, x.Outline.Count).Where(i => !x.Outline[i].IsFold).Select(i => (x.Id, i))).ToList();
        if (Editor.CurrentPiece is { } cp && Editor.SelectedEdgeIndex >= 0) candidates.Insert(0, (cp.Id, Editor.SelectedEdgeIndex));
        var free = candidates.FirstOrDefault(c => !taken.Contains(c));
        if (free.Id != null) ProjectEditor.AddSeamEdge(p, Model.Id, sideA, free.Id, free.i);
    });

    [RelayCommand]
    private void Remove() => Editor.RemoveSeamRow(this);

    /// <summary>Choose both sides again by clicking edges on the pattern.</summary>
    [RelayCommand]
    private void Pick() => Editor.PickSeamEdges(Model.Id);

    /// <summary>Lay the two edges against each other on the pattern.</summary>
    [RelayCommand]
    private void Walk() => Editor.StartWalk(Model.Id);

    public bool CanWalk => !Model.IsSelfSeam();
}

/// <summary>An additional edge of a seam side.</summary>
public sealed partial class SeamEdgeRow(SeamRow seam, SeamEdge model, List<SeamEdge> side)
{
    private EditorViewModel Editor => seam.EditorModel;

    public PieceRow? Piece
    {
        get => Editor.Pieces.FirstOrDefault(p => p.Model.Id == model.Piece);
        set
        {
            if (value != null && value.Model.Id != model.Piece) Editor.Apply(_ => (model.Piece, model.Edge) = (value.Model.Id, 0));
        }
    }

    public IEnumerable<string> Edges => seam.EdgeNames(model.Piece);

    public string? Edge
    {
        get => Edges.ElementAtOrDefault(model.Edge);
        set
        {
            if (value != null && int.TryParse(value.Split(':')[0], out var n) && n - 1 != model.Edge) Editor.Apply(_ => model.Edge = n - 1);
        }
    }

    [RelayCommand]
    private void Remove() => Editor.Apply(_ => side.Remove(model));
}

public sealed partial class StepRow(EditorViewModel editor, InstructionStep model) : RowBase(editor)
{
    public InstructionStep Model { get; } = model;

    public string Title
    {
        get => Model.Title;
        set => Editor.Apply(_ => Model.Title = value ?? "");
    }

    public string Body
    {
        get => Model.Body;
        set => Editor.Apply(_ => Model.Body = value ?? "", "StepBody:" + GetHashCode(), coalesce: true);
    }

    public string Header => $"{Number}. {Model.Title}";
    /// <summary>"Zrobione": ticked by whoever sews it, kept outside the project.</summary>
    public bool IsDone
    {
        get => Editor.IsStepDone(Model);
        set => Editor.SetStepDone(Model, value);
    }
    internal void RefreshDone() => OnPropertyChanged(nameof(IsDone));
    public int Number => Editor.Project.Instructions.IndexOf(Model) + 1;

    /// <summary>Illustrations of the step.</summary>
    public IReadOnlyList<FigureRow> Figures => Model.Figures.Select(f => new FigureRow(Editor, this, f)).ToList();
    public bool HasFigures => Model.Figures.Count > 0;
    public string FiguresSummary => Localization.Loc.Instance.Format("FiguresCount", Model.Figures.Count);

    public bool Involves(string pieceId) => Model.Pieces.Contains(pieceId);

    public void TogglePiece(string pieceId, bool include) => Editor.Apply(_ =>
    {
        if (include && !Model.Pieces.Contains(pieceId)) Model.Pieces.Add(pieceId);
        if (!include) Model.Pieces.Remove(pieceId);
    });

    public IEnumerable<StepPieceToggle> PieceToggles => Editor.Pieces.Select(p => new StepPieceToggle(this, p.Model));

    public PieceTransform GetPose(string pieceId) =>
        Model.Poses.TryGetValue(pieceId, out var t) ? t : new PieceTransform();

    public void SetPose(string pieceId, PieceTransform pose) => Editor.Apply(_ => Model.Poses[pieceId] = pose, "Pose:" + pieceId, coalesce: true);
}

public sealed class StepPieceToggle(StepRow step, Piece piece)
{
    public string Name => piece.Name;

    public bool IsIncluded
    {
        get => step.Involves(piece.Id);
        set => step.TogglePiece(piece.Id, value);
    }

    private PieceTransform Pose => step.GetPose(piece.Id);

    private void Update(Action<PieceTransform> change)
    {
        var p = Pose;
        var copy = new PieceTransform { X = p.X, Y = p.Y, Z = p.Z, RotX = p.RotX, RotY = p.RotY, RotZ = p.RotZ, Flipped = p.Flipped };
        change(copy);
        step.SetPose(piece.Id, copy);
    }

    /// <summary>Rotation around the vertical axis (degrees) shown in the step's 3D view.</summary>
    public double RotY { get => Pose.RotY; set => Update(t => t.RotY = value); }
    public double RotX { get => Pose.RotX; set => Update(t => t.RotX = value); }
    public double RotZ { get => Pose.RotZ; set => Update(t => t.RotZ = value); }
    /// <summary>Distance (cm) the piece is pulled away from the body, to show it "in hand".</summary>
    public double Lift { get => Pose.Z; set => Update(t => t.Z = value); }
    public bool Flipped { get => Pose.Flipped; set => Update(t => t.Flipped = value); }
}
