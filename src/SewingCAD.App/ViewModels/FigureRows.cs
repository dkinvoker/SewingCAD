using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.Input;
using SewingCAD.App.Localization;
using SewingCAD.Core.Export;
using SewingCAD.Core.Model;
using CoreDrawing = SewingCAD.Core.Export.Drawing;

namespace SewingCAD.App.ViewModels;

/// <summary>An illustration of an instruction step (diagram, cross-section, machine card, cutting plan or picture).</summary>
public sealed partial class FigureRow(EditorViewModel editor, StepRow step, StepFigure model) : RowBase(editor)
{
    public StepFigure Model { get; } = model;
    public StepRow Step { get; } = step;

    public int Number => Step.Model.Figures.IndexOf(Model) + 1;
    public string Kind => Model.Kind;
    public string KindLabel => Loc.T("Fig_" + Model.Kind);
    public string Header => $"{Loc.T("Figure")} {Step.Number}.{Number} · {KindLabel}";
    public string FigureLabel => $"{Loc.T("FigureShort")} {Step.Number}.{Number}" + (string.IsNullOrWhiteSpace(Model.Caption) ? "" : " ");
    public bool IsDiagram => Model.Kind == FigureKinds.Diagram;
    public bool IsSection => Model.Kind == FigureKinds.Section;
    public bool IsMachine => Model.Kind == FigureKinds.Machine;
    public bool IsCutting => Model.Kind == FigureKinds.Cutting;
    public bool IsImage => Model.Kind == FigureKinds.Image;
    public bool IsVector => !IsImage;

    public string Caption
    {
        get => Model.Caption;
        set => Editor.Apply(_ => Model.Caption = value ?? "", "FigCaption:" + GetHashCode(), coalesce: true);
    }

    public bool HasCaption => !string.IsNullOrWhiteSpace(Model.Caption);

    private CoreDrawing? _drawing;

    /// <summary>The figure drawn from the current pattern (re-created when the project changes).</summary>
    public CoreDrawing? Drawing
    {
        get
        {
            if (IsImage) return null;
            return _drawing ??= FigureRenderer.Render(Editor.Evaluated, Model,
                new FigureStyle { Language = Loc.Instance.Language, PaperWidthCm = Model.Kind == FigureKinds.Section ? 8 : 14 });
        }
    }

    public Bitmap? Bitmap => IsImage ? ImageCache.Get(Editor.Project.FindImage(Model.ImageId)) : null;

    // ---------------------------------------------------------------- section

    public static IReadOnlyList<string> SectionList => SectionTypes.All;

    public string? Section
    {
        get => Model.Section;
        set
        {
            if (value != null && value != Model.Section) Editor.Apply(_ => Model.Section = value);
        }
    }

    // ---------------------------------------------------------------- machine

    public static IReadOnlyList<string> MachineStitchList => MachineStitches.All;
    private MachineSettings M => Model.Machine ??= new MachineSettings();

    public string? MachineStitch
    {
        get => M.Stitch;
        set
        {
            if (value != null && value != M.Stitch) Editor.Apply(_ => M.Stitch = value);
        }
    }

    public string MachineLength
    {
        get => Num(M.Length);
        set
        {
            if (TryNumber(value, out var v)) Editor.Apply(_ => M.Length = Math.Clamp(v, 0, 10));
        }
    }

    public string MachineWidth
    {
        get => Num(M.Width);
        set
        {
            if (TryNumber(value, out var v)) Editor.Apply(_ => M.Width = Math.Clamp(v, 0, 12));
        }
    }

    public string MachineNeedle { get => M.Needle; set => Editor.Apply(_ => M.Needle = value ?? ""); }
    public string MachineFoot { get => M.Foot; set => Editor.Apply(_ => M.Foot = value ?? ""); }
    public string MachineThread { get => M.Thread; set => Editor.Apply(_ => M.Thread = value ?? ""); }
    public string MachineNotes { get => M.Notes; set => Editor.Apply(_ => M.Notes = value ?? ""); }

    // ---------------------------------------------------------------- cutting

    public MaterialRow? CuttingMaterial
    {
        get => Editor.Materials.FirstOrDefault(m => m.Model.Id == Model.MaterialId) ?? Editor.Materials.FirstOrDefault();
        set
        {
            if (value != null && value.Model.Id != Model.MaterialId) Editor.Apply(_ => Model.MaterialId = value.Model.Id);
        }
    }

    // ---------------------------------------------------------------- diagram

    public bool Pins
    {
        get => Model.Pins;
        set => Editor.Apply(_ => Model.Pins = value);
    }

    public IReadOnlyList<FigurePieceRow> Pieces => Model.Pieces.Select(p => new FigurePieceRow(this, p)).ToList();
    public IReadOnlyList<FigureStitchRow> Stitches => Model.Stitches.Select(s => new FigureStitchRow(this, s)).ToList();
    public IEnumerable<PieceRow> AllPieces => Editor.Pieces;

    internal void Edit(Action change) => Editor.Apply(_ => change());

    [RelayCommand]
    private void AddPiece()
    {
        var used = Model.Pieces.Select(p => p.PieceId).ToHashSet();
        var next = Step.Model.Pieces.FirstOrDefault(id => !used.Contains(id))
                   ?? Editor.Project.Pieces.FirstOrDefault(p => !used.Contains(p.Id))?.Id;
        if (next == null) return;
        Editor.Apply(_ => Model.Pieces.Add(new FigurePiece { PieceId = next }));
    }

    [RelayCommand]
    private void AddStitch()
    {
        var piece = Model.Pieces.LastOrDefault()?.PieceId ?? Editor.Project.Pieces.FirstOrDefault()?.Id;
        if (piece == null) return;
        Editor.Apply(_ => Model.Stitches.Add(new FigureStitch { PieceId = piece, Edge = 0 }));
    }

    [RelayCommand]
    private void Remove() => Editor.Apply(p =>
    {
        Step.Model.Figures.Remove(Model);
        Core.Editing.ProjectEditor.RemoveUnusedImages(p);
    });

    [RelayCommand]
    private void MoveUp() => Move(-1);

    [RelayCommand]
    private void MoveDown() => Move(1);

    private void Move(int delta)
    {
        var list = Step.Model.Figures;
        var i = list.IndexOf(Model);
        var j = i + delta;
        if (i < 0 || j < 0 || j >= list.Count) return;
        Editor.Apply(_ => (list[i], list[j]) = (list[j], list[i]));
    }
}

public sealed partial class FigurePieceRow(FigureRow figure, FigurePiece model)
{
    public FigurePiece Model { get; } = model;
    public static IReadOnlyList<string> Sides { get; } = ["right", "wrong"];

    public PieceRow? Piece
    {
        get => figure.AllPieces.FirstOrDefault(p => p.Model.Id == Model.PieceId);
        set
        {
            if (value != null && value.Model.Id != Model.PieceId) figure.Edit(() => Model.PieceId = value.Model.Id);
        }
    }

    public string Side
    {
        get => Model.Side;
        set
        {
            if (value != null && value != Model.Side) figure.Edit(() => Model.Side = value);
        }
    }

    public static readonly string[] Rotations = ["0°", "90°", "180°", "270°"];

    /// <summary>Rotation as one of <see cref="Rotations"/> (other angles are shown rounded to the nearest quarter turn).</summary>
    public string RotationText
    {
        get => Rotations[(int)Math.Round(Model.Rotation / 90) % 4];
        set
        {
            if (value == null) return;
            var deg = double.Parse(value.TrimEnd('°'), System.Globalization.CultureInfo.InvariantCulture);
            if (Math.Abs(deg - Model.Rotation) > 1e-9) Rotation = deg;
        }
    }

    public double Rotation
    {
        get => Model.Rotation;
        set => figure.Edit(() => Model.Rotation = ((value % 360) + 360) % 360);
    }

    public bool Interfacing
    {
        get => Model.Interfacing;
        set => figure.Edit(() => Model.Interfacing = value);
    }

    public bool Mirror
    {
        get => Model.Mirror;
        set => figure.Edit(() => Model.Mirror = value);
    }

    [RelayCommand]
    private void Remove() => figure.Edit(() =>
    {
        figure.Model.Pieces.Remove(Model);
        figure.Model.Stitches.RemoveAll(s => figure.Model.Pieces.All(p => p.PieceId != s.PieceId));
    });
}

public sealed partial class FigureStitchRow(FigureRow figure, FigureStitch model)
{
    public FigureStitch Model { get; } = model;
    public static IReadOnlyList<string> Styles => StitchStyles.All;

    public IEnumerable<PieceRow> Pieces => figure.AllPieces.Where(p => figure.Model.Pieces.Any(f => f.PieceId == p.Model.Id));

    public PieceRow? Piece
    {
        get => figure.AllPieces.FirstOrDefault(p => p.Model.Id == Model.PieceId);
        set
        {
            if (value != null && value.Model.Id != Model.PieceId) figure.Edit(() =>
            {
                Model.PieceId = value.Model.Id;
                Model.Edge = 0;
            });
        }
    }

    public IReadOnlyList<string> Edges
    {
        get
        {
            var piece = figure.AllPieces.FirstOrDefault(p => p.Model.Id == Model.PieceId)?.Model;
            if (piece == null) return [];
            return piece.Outline.Select((s, i) => $"{i + 1}: {s.From}–{s.To}" + (string.IsNullOrEmpty(s.Label) ? "" : $" ({s.Label})")).ToList();
        }
    }

    public string? Edge
    {
        get => Edges.ElementAtOrDefault(Model.Edge);
        set
        {
            var i = value == null ? -1 : Edges.ToList().IndexOf(value);
            if (i >= 0 && i != Model.Edge) figure.Edit(() => Model.Edge = i);
        }
    }

    public string Style
    {
        get => Model.Style;
        set
        {
            if (value != null && value != Model.Style) figure.Edit(() => Model.Style = value);
        }
    }

    [RelayCommand]
    private void Remove() => figure.Edit(() => figure.Model.Stitches.Remove(Model));
}

/// <summary>Decoded project pictures, cached by content.</summary>
internal static class ImageCache
{
    private static readonly Dictionary<string, Bitmap> Cache = [];

    public static Bitmap? Get(ProjectImage? image)
    {
        if (image == null || string.IsNullOrEmpty(image.Data)) return null;
        var key = image.Id + ":" + image.Data.Length + ":" + image.Data.GetHashCode();
        lock (Cache)
        {
            if (Cache.TryGetValue(key, out var bmp)) return bmp;
            try
            {
                using var ms = new MemoryStream(Convert.FromBase64String(image.Data));
                bmp = new Bitmap(ms);
            }
            catch (Exception ex) when (ex is FormatException or ArgumentException or InvalidOperationException or IOException)
            {
                return null;
            }
            if (Cache.Count > 64) Cache.Clear();
            Cache[key] = bmp;
            return bmp;
        }
    }
}
