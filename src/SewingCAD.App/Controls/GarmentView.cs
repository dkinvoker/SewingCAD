using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.OpenGL;
using Avalonia.OpenGL.Controls;
using Avalonia.Platform;
using Avalonia.Threading;
using SewingCAD.App.Localization;
using SewingCAD.App.Rendering;
using SewingCAD.Core.Drape;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;
using SewingCAD.Core.Rendering;

namespace SewingCAD.App.Controls;

/// <summary>
/// Interactive 3D preview of the garment on a mannequin. The pieces are sewn and draped by a cloth simulation on a
/// background thread (the drape is shown live while it settles and is cached), then drawn with OpenGL: rotation and
/// zoom are instant. Without OpenGL the same scene is drawn by the software renderer.
/// </summary>
public sealed class GarmentView : Panel
{
    public static readonly StyledProperty<Project?> ProjectProperty =
        AvaloniaProperty.Register<GarmentView, Project?>(nameof(Project));
    public static readonly StyledProperty<int?> StepProperty =
        AvaloniaProperty.Register<GarmentView, int?>(nameof(Step));
    public static readonly StyledProperty<double> AngleProperty =
        AvaloniaProperty.Register<GarmentView, double>(nameof(Angle), 20, defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);
    public static readonly StyledProperty<double> ElevationProperty =
        AvaloniaProperty.Register<GarmentView, double>(nameof(Elevation), 6);
    public static readonly StyledProperty<double> ZoomProperty =
        AvaloniaProperty.Register<GarmentView, double>(nameof(Zoom), 1);
    public static readonly StyledProperty<bool> ShowMannequinProperty =
        AvaloniaProperty.Register<GarmentView, bool>(nameof(ShowMannequin), true);
    public static readonly StyledProperty<bool> ShowSeamsProperty =
        AvaloniaProperty.Register<GarmentView, bool>(nameof(ShowSeams), true);
    public static readonly StyledProperty<bool> ShowAccessoriesProperty =
        AvaloniaProperty.Register<GarmentView, bool>(nameof(ShowAccessories), true);
    public static readonly StyledProperty<bool> ShowEmbroideryProperty =
        AvaloniaProperty.Register<GarmentView, bool>(nameof(ShowEmbroidery), true);
    /// <summary>Any change of this value rebuilds the preview (bind it to a project revision counter).</summary>
    public static readonly StyledProperty<int> RevisionProperty =
        AvaloniaProperty.Register<GarmentView, int>(nameof(Revision));

    public Project? Project { get => GetValue(ProjectProperty); set => SetValue(ProjectProperty, value); }
    public int? Step { get => GetValue(StepProperty); set => SetValue(StepProperty, value); }
    public double Angle { get => GetValue(AngleProperty); set => SetValue(AngleProperty, value); }
    public double Elevation { get => GetValue(ElevationProperty); set => SetValue(ElevationProperty, value); }
    public double Zoom { get => GetValue(ZoomProperty); set => SetValue(ZoomProperty, value); }
    public bool ShowMannequin { get => GetValue(ShowMannequinProperty); set => SetValue(ShowMannequinProperty, value); }
    public bool ShowSeams { get => GetValue(ShowSeamsProperty); set => SetValue(ShowSeamsProperty, value); }
    public bool ShowAccessories { get => GetValue(ShowAccessoriesProperty); set => SetValue(ShowAccessoriesProperty, value); }
    public bool ShowEmbroidery { get => GetValue(ShowEmbroideryProperty); set => SetValue(ShowEmbroideryProperty, value); }
    public int Revision { get => GetValue(RevisionProperty); set => SetValue(RevisionProperty, value); }

    /// <summary>When true, everything happens synchronously on the UI thread with the software renderer (headless tests).</summary>
    public static bool Synchronous { get; set; }

    /// <summary>Forces the software renderer (set SEWINGCAD_SOFTWARE_3D=1 to use it on machines with broken OpenGL drivers).</summary>
    public static bool ForceSoftware { get; set; } = Environment.GetEnvironmentVariable("SEWINGCAD_SOFTWARE_3D") == "1";

    private readonly GlLayer _gl;
    private readonly TextBlock _status;
    private readonly Image _image = new() { Stretch = Stretch.Fill, IsHitTestVisible = false };
    private bool _glReady, _glFailed;
    private DispatcherTimer? _glTimer;

    private Scene? _scene;
    private DrapeResult? _drape;
    private OrbitCamera? _camera;
    private string? _drapeKey;
    private CancellationTokenSource? _cts;
    private int _sceneRequest;
    private string? _error;

    // software fallback
    private WriteableBitmap? _bitmap;
    private bool _swBusy, _swPending, _swPendingDraft;

    private Point? _dragStart;
    private double _dragAngle, _dragElevation;
    private bool _dragging;

    static GarmentView()
    {
        foreach (var p in new AvaloniaProperty[] { ProjectProperty, StepProperty, ShowMannequinProperty, ShowSeamsProperty,
                     ShowAccessoriesProperty, ShowEmbroideryProperty, RevisionProperty })
            p.Changed.AddClassHandler<GarmentView>((v, _) => v.RequestScene());
        foreach (var p in new AvaloniaProperty[] { AngleProperty, ElevationProperty, ZoomProperty })
            p.Changed.AddClassHandler<GarmentView>((v, _) => v.CameraChanged());
        FocusableProperty.OverrideDefaultValue<GarmentView>(true);
        ClipToBoundsProperty.OverrideDefaultValue<GarmentView>(true);
        
    }

    public GarmentView()
    {
        _gl = new GlLayer(this) { IsHitTestVisible = false };
        _status = new TextBlock
        {
            Margin = new Thickness(12, 10), FontSize = 13,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false,
            IsVisible = false,
        };
        Children.Add(_image);
        if (!Synchronous && !ForceSoftware) Children.Add(_gl);
        else _glFailed = true;
        Children.Add(_status);
        _status.Foreground = StatusBrush;
        ActualThemeVariantChanged += (_, _) =>
        {
            _status.Foreground = StatusBrush;
            RequestScene();
        };
    }

    private bool UseSoftware => Synchronous || _glFailed || ForceSoftware;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (!UseSoftware && !_glReady)
        {
            // OpenGL initialises with the first composed frame; if it never does, fall back to software rendering
            _glTimer = new DispatcherTimer(TimeSpan.FromSeconds(2), DispatcherPriority.Background, (_, _) =>
            {
                _glTimer?.Stop();
                if (!_glReady) GlFailed(null);
            });
            _glTimer.Start();
        }
        RequestScene();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _glTimer?.Stop();
        _cts?.Cancel();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        CameraChanged();
    }

    internal void GlReady()
    {
        _glReady = true;
        Dispatcher.UIThread.Post(() =>
        {
            _glTimer?.Stop();
            _image.IsVisible = false;
        });
    }

    internal void GlFailed(Exception? ex)
    {
        if (_glFailed) return;
        _glFailed = true;
        Console.Error.WriteLine("OpenGL preview unavailable, using software rendering: " + (ex?.Message ?? "no OpenGL context"));
        Dispatcher.UIThread.Post(() =>
        {
            Children.Remove(_gl);
            ScheduleSoftware(false);
        });
    }

    // ================================================================== scene

    private GarmentSceneOptions SceneOptions(bool light) => new()
    {
        ShowMannequin = ShowMannequin,
        ShowSeams = ShowSeams && !light,
        ShowAccessories = ShowAccessories && !light,
        ShowEmbroidery = ShowEmbroidery && !light,
        Step = Step,
        Background = ThemeBackground,
    };

    private const string DefaultBackground = "#ECEFF3";
    private const string DarkStudio = "#3A3F48";
    private bool IsDark => ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;

    /// <summary>In the dark theme the default light studio becomes a dark one; a colour chosen in the project is kept.</summary>
    private string? ThemeBackground =>
        IsDark && (string.IsNullOrEmpty(Project?.Preview.Background) || string.Equals(Project.Preview.Background, DefaultBackground, StringComparison.OrdinalIgnoreCase))
            ? DarkStudio : null;

    private IBrush StatusBrush => new SolidColorBrush(Color.Parse(IsDark && ThemeBackground != null ? "#C7CBD3" : "#555B66"));

    /// <summary>Rebuilds the preview after a change of the project (re-drapes only when the geometry changed).</summary>
    public void RequestScene()
    {
        UpdateBackground();
        if (VisualRoot == null || Project == null) return;
        var project = ProjectSerializer.Clone(Project);
        var request = ++_sceneRequest;
        var options = SceneOptions(false);
        string key;
        try { key = GarmentDrape.CacheKey(project); }
        catch (Exception ex) { ShowError(ex.Message); return; }

        if (Synchronous)
        {
            try
            {
                var drape = GarmentDrape.GetOrSimulate(project);
                SetScene(request, GarmentScene.Build(project, drape, options), drape, 1);
                _drapeKey = key;
            }
            catch (Exception ex) { ShowError(ex.Message); }
            return;
        }

        if (key == _drapeKey && _drape is { Complete: true } current)
        {
            // only colours, notions or the step changed: the drape stays
            Task.Run(() => GarmentScene.Build(project, current, options))
                .ContinueWith(t => Dispatcher.UIThread.Post(() =>
                {
                    if (t.Exception != null) ShowError(t.Exception.InnerException?.Message);
                    else SetScene(request, t.Result, current, 1);
                }));
            return;
        }

        _cts?.Cancel();
        var cts = _cts = new CancellationTokenSource();
        _drapeKey = key;
        if (GarmentDrape.TryGetCached(project) is { } cached)
        {
            Task.Run(() => GarmentScene.Build(project, cached, options))
                .ContinueWith(t => Dispatcher.UIThread.Post(() =>
                {
                    if (t.Exception != null) ShowError(t.Exception.InnerException?.Message);
                    else SetScene(request, t.Result, cached, 1);
                }));
            return;
        }
        var light = SceneOptions(true);
        Task.Run(() =>
        {
            var drapeOptions = new DrapeOptions
            {
                Cancel = cts.Token,
                ProgressInterval = TimeSpan.FromMilliseconds(UseSoftware ? 400 : 60),
                Progress = (partial, progress) =>
                {
                    // show the garment settling while the simulation runs
                    if (cts.IsCancellationRequested) return;
                    var scene = GarmentScene.Build(project, partial, light);
                    Dispatcher.UIThread.Post(() => { if (!cts.IsCancellationRequested) SetScene(request, scene, partial, progress); });
                },
            };
            var result = GarmentDrape.Simulate(project, drapeOptions);
            if (cts.IsCancellationRequested || !result.Complete) return;
            GarmentDrape.Store(project, null, result);
            var full = GarmentScene.Build(project, result, options);
            Dispatcher.UIThread.Post(() => { if (!cts.IsCancellationRequested) SetScene(request, full, result, 1); });
        }, cts.Token).ContinueWith(t =>
        {
            if (t.Exception != null) Dispatcher.UIThread.Post(() => ShowError(t.Exception.InnerException?.Message));
        });
    }

    private void ShowError(string? message)
    {
        _error = message;
        _status.Text = message ?? "";
        _status.Foreground = Brushes.DarkRed;
        _status.IsVisible = message != null;
    }

    private void SetScene(int request, Scene scene, DrapeResult drape, float progress)
    {
        if (request != _sceneRequest && progress < 1) return;
        _scene = scene;
        _drape = drape;
        _error = null;
        _status.Foreground = StatusBrush;
        _status.IsVisible = progress < 1;
        if (progress < 1) _status.Text = string.Format(Loc.T("DrapeProgress"), (int)(progress * 100));
        UpdateCamera();
        if (UseSoftware) ScheduleSoftware(false);
        else _gl.RequestNextFrameRendering();
    }

    private GarmentRenderOptions RenderOptions(int w, int h, bool draft) => new()
    {
        Width = w, Height = h, Angle = Angle, Elevation = Elevation, Zoom = Zoom, Step = Step,
        ShowMannequin = ShowMannequin, ShowSeams = ShowSeams, ShowAccessories = ShowAccessories,
        ShowEmbroidery = ShowEmbroidery, Draft = draft,
    };

    private void UpdateCamera()
    {
        if (_scene == null || _drape == null) return;
        var w = Math.Max(8, (int)Bounds.Width);
        var h = Math.Max(8, (int)Bounds.Height);
        _camera = GarmentRenderer.FrameCamera(_scene, _drape, RenderOptions(w, h, false));
    }

    private void CameraChanged()
    {
        UpdateCamera();
        if (UseSoftware) ScheduleSoftware(_dragging);
        else _gl.RequestNextFrameRendering();
    }

    internal (Scene? Scene, OrbitCamera? Camera) Current => (_scene, _camera);

    // ================================================================== software fallback

    private void ScheduleSoftware(bool draft)
    {
        if (VisualRoot == null || _scene == null || _camera == null || Bounds.Width < 4 || Bounds.Height < 4) return;
        if (_swBusy)
        {
            _swPending = true;
            _swPendingDraft = draft;
            return;
        }
        _swBusy = true;
        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        var quality = draft ? 0.5 : scale;
        var w = Math.Max(8, (int)(Bounds.Width * quality));
        var h = Math.Max(8, (int)(Bounds.Height * quality));
        var scene = _scene;
        var camera = _camera;
        if (Synchronous)
        {
            CompleteSoftware(SoftwareRenderer.Render(scene, camera, w, h, draft ? 1 : 2));
            return;
        }
        Task.Run(() => SoftwareRenderer.Render(scene, camera, w, h, draft ? 1 : 2))
            .ContinueWith(t => Dispatcher.UIThread.Post(() =>
            {
                if (t.Exception != null)
                {
                    _swBusy = false;
                    ShowError(t.Exception.InnerException?.Message);
                    return;
                }
                CompleteSoftware(t.Result);
            }));
    }

    private void CompleteSoftware(RasterImage img)
    {
        _swBusy = false;
        if (_bitmap == null || _bitmap.PixelSize.Width != img.Width || _bitmap.PixelSize.Height != img.Height)
        {
            _bitmap?.Dispose();
            _bitmap = new WriteableBitmap(new PixelSize(img.Width, img.Height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        }
        using (var fb = _bitmap.Lock())
        {
            var bytes = MemoryMarshal.AsBytes(img.Pixels.AsSpan());
            for (var y = 0; y < img.Height; y++)
                Marshal.Copy(bytes.Slice(y * img.Width * 4, img.Width * 4).ToArray(), 0, fb.Address + y * fb.RowBytes, img.Width * 4);
        }
        _image.Source = null;
        _image.Source = _bitmap;
        _image.InvalidateVisual();
        if (_swPending)
        {
            _swPending = false;
            ScheduleSoftware(_swPendingDraft);
        }
    }

    private void UpdateBackground()
    {
        var bg = (ThemeBackground ?? Project?.Preview.Background) is { } hex && Color.TryParse(hex, out var c) ? c : Color.Parse(DefaultBackground);
        Background = new SolidColorBrush(bg);
    }

    // ================================================================== input

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        _dragStart = e.GetPosition(this);
        _dragAngle = Angle;
        _dragElevation = Elevation;
        _dragging = true;
        e.Pointer.Capture(this);
        Focus();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragStart is not { } start) return;
        var p = e.GetPosition(this);
        var angle = (_dragAngle - (p.X - start.X) * 0.5) % 360;
        if (angle < 0) angle += 360;
        Angle = Math.Round(angle, 1);
        Elevation = Math.Clamp(_dragElevation + (p.Y - start.Y) * 0.25, -30, 60);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_dragStart == null) return;
        _dragStart = null;
        _dragging = false;
        e.Pointer.Capture(null);
        if (UseSoftware) ScheduleSoftware(false);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        Zoom = Math.Clamp(Zoom * (e.Delta.Y > 0 ? 1.15 : 1 / 1.15), 0.4, 6);
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        switch (e.Key)
        {
            case Key.Left: Angle = (Angle + 345) % 360; break;
            case Key.Right: Angle = (Angle + 15) % 360; break;
            case Key.Up: Elevation = Math.Min(60, Elevation + 5); break;
            case Key.Down: Elevation = Math.Max(-30, Elevation - 5); break;
            case Key.Add or Key.OemPlus: Zoom = Math.Min(6, Zoom * 1.15); break;
            case Key.Subtract or Key.OemMinus: Zoom = Math.Max(0.4, Zoom / 1.15); break;
            default: return;
        }
        e.Handled = true;
    }

    /// <summary>Renders the current view at the given size to PNG (used by "save image").</summary>
    public byte[] RenderPng(int width, int height)
    {
        if (Project == null) return [];
        return GarmentRenderer.Render(Project, RenderOptions(width, height, false)).ToPng();
    }

    // ================================================================== OpenGL layer

    private sealed class GlLayer(GarmentView owner) : OpenGlControlBase
    {
        private GlSceneRenderer? _renderer;
        private static readonly bool Stats = Environment.GetEnvironmentVariable("SEWINGCAD_GL_STATS") == "1";
        private int _frames;
        private double _ms;
        private long _since = System.Diagnostics.Stopwatch.GetTimestamp();

        protected override void OnOpenGlInit(GlInterface gl)
        {
            try
            {
                var api = new GlApi(gl.GetProcAddress);
                _renderer = new GlSceneRenderer(api, GlVersion.Type == GlProfileType.OpenGLES);
                owner.GlReady();
            }
            catch (Exception ex)
            {
                _renderer = null;
                owner.GlFailed(ex);
            }
        }

        protected override void OnOpenGlDeinit(GlInterface gl)
        {
            _renderer?.Dispose();
            _renderer = null;
        }

        protected override void OnOpenGlLost()
        {
            _renderer = null;
            base.OnOpenGlLost();
        }

        protected override void OnOpenGlRender(GlInterface gl, int fb)
        {
            if (_renderer == null) return;
            var (scene, camera) = owner.Current;
            var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
            var w = Math.Max(1, (int)(Bounds.Width * scale));
            var h = Math.Max(1, (int)(Bounds.Height * scale));
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                _renderer.SetScene(scene);
                _renderer.Render(fb, w, h, camera ?? new OrbitCamera { Target = new System.Numerics.Vector3(0, 100, 0), Distance = 500 });
                if (Stats)
                {
                    // developer aid: spin and report frame times (SEWINGCAD_GL_STATS=1)
                    _frames++;
                    _ms += sw.Elapsed.TotalMilliseconds;
                    if (_frames % 30 == 0)
                    {
                        var fps = 30 / (System.Diagnostics.Stopwatch.GetElapsedTime(_since).TotalSeconds);
                        Console.WriteLine($"gl {w}x{h}: {_ms / 30:0.0} ms per frame (CPU side), {fps:0} fps");
                        _ms = 0;
                        _since = System.Diagnostics.Stopwatch.GetTimestamp();
                    }
                    Dispatcher.UIThread.Post(() => owner.Angle = (owner.Angle + 2) % 360);
                }
            }
            catch (Exception ex)
            {
                _renderer = null;
                owner.GlFailed(ex);
            }
        }
    }
}
