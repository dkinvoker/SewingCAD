using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using CommunityToolkit.Mvvm.Input;
using SewingCAD.App.Localization;
using SewingCAD.App.ViewModels;
using SewingCAD.Core.Editing;

namespace SewingCAD.App.Controls;

/// <summary>The right-click menu: what can be done with the thing under the pointer.</summary>
public sealed partial class PatternCanvas
{
    private void ShowMenu(EditorViewModel ed, Point at)
    {
        var menu = new MenuFlyout { Placement = PlacementMode.Pointer };
        foreach (var item in MenuItems(ed, at)) menu.Items.Add(item);
        OpenMenu = menu;
        menu.ShowAt(this, showAtPointer: true);
    }

    /// <summary>Selects what was clicked and lists what can be done with it.</summary>
    private List<Control> MenuItems(EditorViewModel ed, Point at)
    {
        var items = new List<Control>();
        void Add(string text, ICommand command, object? parameter = null, KeyGesture? key = null, bool? ticked = null)
        {
            var item = new MenuItem { Header = Loc.Instance[text], Command = command, CommandParameter = parameter, InputGesture = key };
            if (ticked is { } on) (item.ToggleType, item.IsChecked) = (MenuItemToggleType.CheckBox, on);
            items.Add(item);
        }
        void Line() => items.Add(new Separator());
        // pocket, waistband, fly…
        void Parts()
        {
            var add = new MenuItem { Header = Loc.Instance["AddPart"] };
            foreach (var part in ed.AddParts) add.Items.Add(new MenuItem { Header = part.Title, Command = ed.StartAddPartCommand, CommandParameter = part });
            items.Add(add);
        }
        ICommand Do(Action action) => new RelayCommand(action);
        var delete = new KeyGesture(Key.Delete);

        if ((HitPoint(at)?.Point ?? HitNotch(at)) is { } point)
        {
            if (ed.IsPointSelected(point)) ed.SetPrimaryPoint(point);
            else ed.SelectedPointName = point;
            if (ed.HasPointGroup)
            {
                Add("Menu_AlignVertical", ed.AlignPointsVerticallyCommand);
                Add("Menu_AlignHorizontal", ed.AlignPointsHorizontallyCommand);
            }
            else if (!ProjectEditor.CurveHandles(ed.CurrentPiece!).Contains(point)) Add("Menu_Notch", ed.ToggleNotchCommand, ticked: ed.IsNotch(point));
            if (items.Count > 0) Line();
            Add(ed.HasPointGroup ? "Menu_DeletePoints" : "Menu_DeletePoint", Do(() => ed.RemoveSelection()), key: delete);
            return items;
        }
        if (HitNotion(at, onlySpots: true) is { } spot) return Notion(spot.Notion);
        if (HitEdgeT(at) is { Edge: >= 0 } edge && ed.CurrentPiece is { } piece)
        {
            var source = ed.CurrentEvaluated!.Edges[edge.Edge].Source;
            var index = piece.Outline.IndexOf(source);
            ed.SelectedPointName = null;
            if (ed.IsEdgeSelected(source)) ed.SetPrimaryEdge(index);
            else ed.SelectOnlyEdge(index);
            if (!ed.HasEdgeGroup)
            {
                Add("Menu_PointHere", Do(() => ed.SplitEdgeAt(piece, index, edge.T)));
                if (ed.SelectedEdgeIsLine) Add("CurveEdge", ed.CurveSelectedEdgeCommand);
                else Add("StraightenEdge", ed.StraightenSelectedEdgeCommand);
            }
            Add("Menu_Fold", ed.ToggleFoldSelectedEdgeCommand, ticked: source.IsFold);
            if (!ed.HasEdgeGroup)
            {
                Add("Menu_GrainAlong", ed.GrainAlongEdgeCommand);
                if (ed.SelectedEdgeIsLine) Add("LinkEdge", ed.StartLinkEdgeCommand);
                if (ed.SeamOfEdge(index) is { } seam) Add("WalkSeam", Do(() => ed.StartWalk(seam.Id)));
            }
            Parts();
            Line();
            Add(ed.HasEdgeGroup ? "Menu_DeleteEdges" : "Menu_DeleteEdge", Do(() => ed.RemoveSelection()), key: delete);
            return items;
        }
        if (HitNotion(at, onlySpots: false) is { } notion) return Notion(notion.Notion);
        if (HitLine(at) is { } line)
        {
            ed.SelectedLine = line;
            Add("Menu_DeleteLine", Do(() => ed.RemoveSelection()), key: delete);
            return items;
        }

        var paste = new KeyGesture(Key.V, KeyModifiers.Control);
        if (HitPiece(at) is { } whole)
        {
            if (whole.Source != ed.CurrentPiece) ed.SelectPiece(whole.Source);
            ed.IsPieceSelected = true;
            Add("Menu_Copy", ed.CopyPieceCommand, key: new KeyGesture(Key.C, KeyModifiers.Control));
            if (ed.CanPastePiece) Add("Menu_Paste", ed.PastePieceCommand, key: paste);
            Add("Menu_Duplicate", ed.DuplicatePieceCommand, key: new KeyGesture(Key.D, KeyModifiers.Control));
            Line();
            foreach (var turn in Enum.GetValues<PieceTurn>()) Add("Menu_" + turn, ed.TurnPieceCommand, turn);
            Line();
            if (ed.HasPieceTools) Add("LinkPiece", ed.StartLinkPieceCommand);
            if (ed.CanMakeBack) Add("MakeBack", ed.MakeBackCommand);
            Add("Menu_GrainUpright", ed.GrainUprightCommand);
            Parts();
            Line();
            Add("Menu_DeletePiece", Do(() => ed.RemoveSelection()), key: delete);
            return items;
        }
        if (ed.CanPastePiece) Add("Menu_Paste", ed.PastePieceCommand, key: paste);
        Add("ToolShape", Do(() => ed.Tool = EditorTool.Shape), key: new KeyGesture(Key.R));
        Add("DrawNewPiece", ed.DrawNewPieceCommand);
        Add("Fit", Do(ZoomToFit), key: new KeyGesture(Key.F));
        return items;

        List<Control> Notion(Core.Model.Accessory picked)
        {
            if (picked.PieceId != ed.CurrentPiece?.Id && ed.Project.FindPiece(picked.PieceId) is { } owner) ed.SelectPiece(owner);
            ed.SelectedNotion = picked;
            ed.ShowNotionCard();
            Add("Menu_DeleteNotion", Do(() => ed.RemoveSelection()), key: delete);
            return items;
        }
    }
}
