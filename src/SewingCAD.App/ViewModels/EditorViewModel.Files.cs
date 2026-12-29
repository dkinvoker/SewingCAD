using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SewingCAD.App.Localization;
using SewingCAD.App.Services;

namespace SewingCAD.App.ViewModels;

/// <summary>Writing exports, and telling the user what became of them.</summary>
public partial class EditorViewModel
{
    /// <summary>The status line reports a failure.</summary>
    [ObservableProperty] private bool _statusIsError;
    /// <summary>The file the status line speaks about; it can be shown in its folder.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasExportedFile))] private string? _exportedFile;
    public bool HasExportedFile => ExportedFile != null;

    /// <summary>Asks the view to write the text of the focused box to the model (boxes are bound on losing focus).</summary>
    public event EventHandler? CommitRequested;

    /// <summary>Takes over what is typed in the focused box, before the project is saved, printed or left.</summary>
    public void CommitPendingEdits() => CommitRequested?.Invoke(this, EventArgs.Empty);

    // any new message replaces the previous one together with its colour and button
    partial void OnStatusChanged(string value)
    {
        StatusIsError = false;
        ExportedFile = null;
    }

    internal void ShowError(string message)
    {
        Status = message;
        StatusIsError = true;
        ExportedFile = null;
    }

    /// <summary>Points out "max(2,5)", where the comma was read as a separator but may have been meant as a decimal comma.</summary>
    internal void HintFormula(string formula)
    {
        if (Core.Expressions.Expression.AmbiguousComma(formula) is { } c) Status = Loc.Instance.Format("DecimalCommaHint", c.Call, c.Left, c.Right);
    }

    private void ShowExported(string message, string path)
    {
        Status = message;
        StatusIsError = false;
        ExportedFile = path;
    }

    [RelayCommand]
    private void OpenExportFolder()
    {
        if (ExportedFile is { } path && !Main.Dialogs.ShowInFolder(path)) ShowError(Loc.Instance.Format("NoFolderViewer", path));
    }

    /// <summary>Why a file could not be written, in words that say what to do.</summary>
    private static string FileProblem(string path, Exception ex) => ex switch
    {
        SafeFile.LockedException => Loc.Instance.Format("FileLocked", Path.GetFileName(path)),
        UnauthorizedAccessException => Loc.Instance.Format("FileNoAccess", path),
        _ => Loc.Instance.Format("FileNotWritten", Path.GetFileName(path), ex.Message),
    };

    /// <summary>Writes an export through a temporary file; problems end up in the status line, never in a crash.</summary>
    private bool TryExport(string path, Action<string> write)
    {
        try
        {
            SafeFile.Write(path, write);
            ShowExported(Loc.Instance.Format("ExportedTo", path), path);
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            ShowError(FileProblem(path, ex));
            return false;
        }
    }

    /// <summary>Like <see cref="TryExport"/> for exports that take a while; <paramref name="write"/> runs in the background and
    /// must not touch the open project.</summary>
    private async Task<bool> TryExportAsync(string path, Action<string> write)
    {
        Status = L["Working"];
        try
        {
            await Task.Run(() => SafeFile.Write(path, write));
            ShowExported(Loc.Instance.Format("ExportedTo", path), path);
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            ShowError(FileProblem(path, ex));
            return false;
        }
    }

    /// <summary>Asks where to export; null when cancelled.</summary>
    private Task<string?> AskExportPath(string titleKey, string suffix, string extension, string filter)
    {
        CommitPendingEdits();
        return Main.Dialogs.SaveFileAsync(L[titleKey], SafeFileName(Project.Name) + suffix + extension, extension, filter);
    }
}
