using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using SewingCAD.Core.IO;
using SewingCAD.Core.Model;
using SewingCAD.Core.Rendering;

namespace SewingCAD.App.Controls;

/// <summary>
/// Interactive 3D preview of the garment on a mannequin. Rendering is done by the software
/// <see cref="GarmentRenderer"/> on a background thread; dragging rotates the view (draft quality while
/// dragging), the mouse wheel zooms.
/// </summary>
public sealed class GarmentView : Control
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
    /// <summary>Any change of this value forces a re-render (bind it to a project revision counter).</summary>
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

    /// <summary>When true, rendering happens synchronously on the UI thread (used by headless UI tests).</summary>
    public static bool Synchronous { get; set; }

    private WriteableBitmap? _bitmap;
    private bool _busy;
    private bool _pending;
    private bool _pendingDraft;
    private Point? _dragStart;
    private double _dragAngle, _dragElevation;
    private bool _dragging;
    private string? _error;

    static GarmentView()
    {
        AffectsRender<GarmentView>(ProjectProperty);
        foreach (var p in new AvaloniaProperty[] { ProjectProperty, StepProperty, AngleProperty, ElevationProperty, ZoomProperty,
                     ShowMannequinProperty, ShowSeamsProperty, ShowAccessoriesProperty, ShowEmbroideryProperty, RevisionProperty })
            p.Changed.AddClassHandler<GarmentView>((v, _) => v.Schedule(v._dragging));
        FocusableProperty.OverrideDefaultValue<GarmentView>(true);
        ClipToBoundsProperty.OverrideDefaultValue<GarmentView>(true);
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Schedule(false);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Schedule(false);
    }

    /// <summary>Request a render. Coalesces requests while a render is running.</summary>
    public void Schedule(bool draft)
    {
        if (VisualRoot == null || Project == null || Bounds.Width < 4 || Bounds.Height < 4) return;
        if (_busy)
        {
            _pending = true;
            _pendingDraft = draft;
            return;
        }
        _busy = true;
        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        var quality = draft ? 0.5 : scale;
        var w = Math.Max(8, (int)(Bounds.Width * quality));
        var h = Math.Max(8, (int)(Bounds.Height * quality));
        // Snapshot the project so the background render never sees a half-edited model.
        var project = ProjectSerializer.Clone(Project);
        var options = new GarmentRenderOptions
        {
            Width = w, Height = h, Angle = Angle, Elevation = Elevation, Zoom = Zoom, Step = Step,
            ShowMannequin = ShowMannequin, ShowSeams = ShowSeams, ShowAccessories = ShowAccessories,
            ShowEmbroidery = ShowEmbroidery, Draft = draft,
        };

        if (Synchronous)
        {
            Complete(RenderSafe(project, options));
            return;
        }
        Task.Run(() => RenderSafe(project, options)).ContinueWith(t => Dispatcher.UIThread.Post(() => Complete(t.Result)));
    }

    private static (RasterImage? Image, string? Error) RenderSafe(Project project, GarmentRenderOptions options)
    {
        try { return (GarmentRenderer.Render(project, options), null); }
        catch (Exception ex) { return (null, ex.Message); }
    }

    private void Complete((RasterImage? Image, string? Error) result)
    {
        _busy = false;
        _error = result.Error;
        if (result.Image is { } img)
        {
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
        }
        InvalidateVisual();
        if (_pending)
        {
            _pending = false;
            Schedule(_pendingDraft);
        }
    }

    public override void Render(DrawingContext context)
    {
        var bg = Project?.Preview.Background is { } hex && Color.TryParse(hex, out var c) ? c : Color.Parse("#ECEFF3");
        context.FillRectangle(new SolidColorBrush(bg), new Rect(Bounds.Size));
        if (_bitmap != null)
            context.DrawImage(_bitmap, new Rect(_bitmap.Size), new Rect(Bounds.Size));
        if (_error != null)
        {
            var text = new FormattedText(_error, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                Typeface.Default, 13, Brushes.DarkRed);
            context.DrawText(text, new Point(12, 12));
        }
    }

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
        Schedule(false);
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
        return GarmentRenderer.Render(Project, new GarmentRenderOptions
        {
            Width = width, Height = height, Angle = Angle, Elevation = Elevation, Zoom = Zoom, Step = Step,
            ShowMannequin = ShowMannequin, ShowSeams = ShowSeams, ShowAccessories = ShowAccessories, ShowEmbroidery = ShowEmbroidery,
        }).ToPng();
    }
}
