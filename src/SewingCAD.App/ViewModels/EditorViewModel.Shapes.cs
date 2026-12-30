using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SewingCAD.App.Localization;
using SewingCAD.Core.Editing;
using SewingCAD.Core.Evaluation;
using SewingCAD.Core.Expressions;
using SewingCAD.Core.Geometry;

namespace SewingCAD.App.ViewModels;

/// <summary>The shape tool: a piece from its width and height, dragged on the canvas and then given exact sizes.</summary>
public partial class EditorViewModel
{
    [ObservableProperty] private string _shapeName = "";
    [ObservableProperty] private string _shapeWidth = "14";
    [ObservableProperty] private string _shapeHeight = "16";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasShapeBottomSize), nameof(ShapeBottomSizeLabel))] private int _shapeBottomIndex;
    [ObservableProperty] private string _shapeBottomSize = "3";
    [ObservableProperty] private bool _shapeOnFold;
    [ObservableProperty] private bool _shapeVariables = true;

    /// <summary>Upper left corner of the finished shape on the canvas; null before anything is drawn.</summary>
    private Vec2? _shapeOrigin;
    private (ShapeSpec Spec, EvaluatedProject Pattern, EvaluatedPiece? Piece)? _shapePreview;

    public IReadOnlyList<string> ShapeBottoms => Enum.GetNames<ShapeBottom>().Select(n => L["ShapeBottom" + n]).ToList();
    public bool HasShapeBottomSize => ShapeBottomIndex > 0;
    public string ShapeBottomSizeLabel => L[ShapeBottomIndex == (int)ShapeBottom.Rounded ? "ShapeRadius" : "ShapePoint"];
    public bool HasShapeDraft => _shapeOrigin != null;

    /// <summary>The rectangle has been dragged: the width can be typed.</summary>
    public event EventHandler? ShapeReady;

    private ShapeSpec Shape => new(ShapeWidth, ShapeHeight)
    {
        Bottom = (ShapeBottom)Math.Max(0, ShapeBottomIndex), BottomSize = ShapeBottomSize, HalfOnFold = ShapeOnFold, NamedVariables = ShapeVariables,
    };

    /// <summary>The piece as it would be made; null when there is none or its sizes make no sense.</summary>
    public EvaluatedPiece? ShapePreview
    {
        get
        {
            if (_shapeOrigin == null) return null;
            if (_shapePreview is not { } last || last.Spec != Shape || last.Pattern != Evaluated)
                _shapePreview = last = (Shape, Evaluated, ProjectEditor.PreviewShape(Project, Shape));
            return last.Piece;
        }
    }

    /// <summary>Where the origin of the piece lies: the upper left corner, or the top of the fold in the middle.</summary>
    public Vec2? ShapePlace => _shapeOrigin is { } o && ShapePreview is { } piece
        ? ShapeOnFold ? o + new Vec2(Rect.FromPoints(piece.SeamLine).Width, 0) : o : null;

    /// <summary>A rectangle was dragged (or, without sizes, a place was clicked).</summary>
    public void DraftShape(Vec2 origin, double width = 0, double height = 0)
    {
        _shapeOrigin = origin;
        if (width > 0) ShapeWidth = Expression.FormatNumber(width);
        if (height > 0) ShapeHeight = Expression.FormatNumber(height);
        ShapeChanged();
    }

    public void ShapeDrawn() => ShapeReady?.Invoke(this, EventArgs.Empty);

    /// <summary>Forgets the drawn rectangle. Returns false when there was none.</summary>
    public bool ClearShape()
    {
        var any = _shapeOrigin != null;
        _shapeOrigin = null;
        ShapeChanged();
        return any;
    }

    private void ShapeChanged()
    {
        OnPropertyChanged(nameof(HasShapeDraft));
        OnPropertyChanged(nameof(ToolHint));
        RequestRedraw();
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName == nameof(ToolHint)) base.OnPropertyChanged(new PropertyChangedEventArgs(nameof(ToolHintShort)));
        if (_shapeOrigin != null && e.PropertyName is nameof(ShapeWidth) or nameof(ShapeHeight) or nameof(ShapeBottomIndex) or nameof(ShapeBottomSize) or nameof(ShapeOnFold))
            RequestRedraw();
    }

    private void PrepareShapeTool()
    {
        ClearShape();
        if (Tool == EditorTool.Shape) ShapeName = UniqueName(L["PieceDefaultName"] + " ", n => Project.Pieces.Any(p => p.Name == n));
    }

    [RelayCommand]
    private void CreateShape()
    {
        if (_shapeOrigin == null) return;
        var place = ShapePlace;
        string? id = null;
        var made = Apply(p =>
        {
            var name = string.IsNullOrWhiteSpace(ShapeName) ? UniqueName(L["PieceDefaultName"] + " ", n => p.Pieces.Any(x => x.Name == n)) : ShapeName.Trim();
            var piece = ProjectEditor.AddShape(p, name, Shape);
            if (place is { } at) (piece.LayoutX, piece.LayoutY) = (Math.Round(at.X, 2), Math.Round(at.Y, 2));
            id = piece.Id;
        });
        if (!made) return;
        SelectedPiece = Pieces.FirstOrDefault(r => r.Model.Id == id);
        Tool = EditorTool.Select;
        if (ShapeVariables) Status = Loc.Instance.Format("ShapeMade", SelectedPiece?.Name ?? "");
    }
}
