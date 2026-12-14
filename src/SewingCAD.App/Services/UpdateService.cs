using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SewingCAD.App.Localization;
using Velopack;
using Velopack.Sources;

namespace SewingCAD.App.Services;

/// <summary>Checks GitHub Releases for new versions and applies them (Velopack).</summary>
public sealed partial class UpdateService : ObservableObject
{
    public const string RepositoryUrl = "https://github.com/dkinvoker/SewingCAD";

    private UpdateInfo? _pending;

    [ObservableProperty] private string _status = "";
    [ObservableProperty] private bool _updateAvailable;
    [ObservableProperty] private string _newVersion = "";
    [ObservableProperty] private bool _isBusy;

    public static string CurrentVersion =>
        typeof(UpdateService).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "dev";

    private static UpdateManager? CreateManager()
    {
        try
        {
            var mgr = new UpdateManager(new GithubSource(RepositoryUrl, null, false));
            return mgr.IsInstalled ? mgr : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    [RelayCommand]
    public async Task CheckAsync()
    {
        var mgr = CreateManager();
        if (mgr == null)
        {
            Status = Loc.T("UpdatesPortable");
            return;
        }
        IsBusy = true;
        try
        {
            _pending = await mgr.CheckForUpdatesAsync();
            UpdateAvailable = _pending != null;
            NewVersion = _pending?.TargetFullRelease.Version.ToString() ?? "";
            Status = _pending == null ? Loc.T("UpToDate") : Loc.Instance.Format("UpdateAvailable", NewVersion);
        }
        catch (Exception ex)
        {
            Status = Loc.Instance.Format("UpdateCheckFailed", ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    public async Task InstallAsync()
    {
        var mgr = CreateManager();
        if (mgr == null || _pending == null) return;
        IsBusy = true;
        try
        {
            Status = Loc.T("Downloading");
            await mgr.DownloadUpdatesAsync(_pending);
            mgr.ApplyUpdatesAndRestart(_pending);
        }
        catch (Exception ex)
        {
            Status = Loc.Instance.Format("UpdateCheckFailed", ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }
}
