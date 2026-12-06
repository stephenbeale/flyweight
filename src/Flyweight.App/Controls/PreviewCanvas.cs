using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Flyweight.App.Playback;
using Flyweight.App.Rendering;
using Flyweight.Core.Editing;
using Flyweight.Core.Media;
using Flyweight.Core.Model;

namespace Flyweight.App.Controls;

public enum Tool { Select, Arrow, Box, Text }

/// <summary>
/// Shows the current frame letterboxed to 16:9, draws annotations on top, and lets you
/// create, select, move and resize them with the mouse.
/// </summary>
public sealed class PreviewCanvas : Control
{
    const float HandleSize = 9;

    ProjectSession _session = null!;
    PlaybackEngine _engine = null!;
    MediaLibrary _library = null!;
    Tool _tool = Tool.Select;

    // Short on-screen notice (e.g. why F did nothing), cleared by a timer.
    string? _notice;
    readonly System.Windows.Forms.Timer _noticeTimer = new() { Interval = 3000 };

    // Stand-in picture while a clip's proxy is still being made (one cached at a time).
    string? _standInPath;
    Image? _standIn;

    // Drag state
    enum DragMode { None, Create, Move, Handle1, Handle2, Corner12, Corner21, MoveOverlay, CropOverlay, ResizeOverlay, SlideCrop, Reframe }
    DragMode _drag;
    (Guid Id, double X, double Y) _overlayOrigin;

    /// <summary>A grip on the selected overlay's outline: edges crop, corners resize.</summary>
    enum Grip { None, Left, Top, Right, Bottom, TopLeft, TopRight, BottomLeft, BottomRight }
    Grip _grip;
    // At the start of a resize drag: the overlay's box (canvas fractions) and the kept width of its source.
    RectangleF _gripBox;
    double _gripCropW;
    // Crop mode, sliding the picture under the box: where the drag started and the crop's left/top then.
    (double Left, double Top) _slideOrigin;
    bool _cropMode;
    PointF _dragStartNorm;
    Annotation? _dragOrigin;      // copy of the annotation before the drag
    Annotation? _creating;        // ghost shown while drawing a new shape

    TextBox? _editor;
    Guid? _editingId;

    public PreviewCanvas()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        BackColor = Color.FromArgb(18, 18, 20);
        _noticeTimer.Tick += (_, _) => { _noticeTimer.Stop(); _notice = null; Invalidate(); };
    }

    /// <summary>Show a message over the top of the preview for a few seconds.</summary>
    public void ShowNotice(string message)
    {
        _notice = message;
        _noticeTimer.Stop();
        _noticeTimer.Start();
        Invalidate();
    }

    public Guid? SelectedAnnotationId { get; private set; }

    /// <summary>The overlay selected on the timeline (MainForm keeps it in step): drawn with a dashed outline.</summary>
    public Guid? SelectedOverlayId
    {
        get => _selectedOverlayId;
        set
        {
            if (_selectedOverlayId == value) return;
            _selectedOverlayId = value;
            CropMode = false; // crop mode belongs to one overlay
        }
    }
    Guid? _selectedOverlayId;

    /// <summary>
    /// Crop mode for the selected overlay: every handle crops (corners crop two edges), the cut-off picture shows
    /// dimmed, and dragging inside the box slides the picture under it. Off again with Enter/Esc/X or a click elsewhere.
    /// </summary>
    public bool CropMode
    {
        get => _cropMode;
        set
        {
            value &= SelectedOverlayId is not null;
            if (_cropMode == value) return;
            _cropMode = value;
            if (value) ShowNotice("Crop: drag the edges or corners, drag inside to move the picture. Enter when done.");
            else if (_notice?.StartsWith("Crop:") == true) { _notice = null; _noticeTimer.Stop(); }
            CropModeChanged?.Invoke(this, EventArgs.Empty);
            Invalidate();
        }
    }

    public event EventHandler? CropModeChanged;

    /// <summary>An overlay was clicked in the picture (null = clicked off every overlay and annotation).</summary>
    public event Action<Guid?>? OverlayClicked;

    public event EventHandler? SelectionChanged;
    public event EventHandler? ToolChanged;
    public bool IsEditingText => _editor is not null;

    public Tool Tool
    {
        get => _tool;
        set { _tool = value; if (value != Tool.Select) CropMode = false; Cursor = value == Tool.Select ? Cursors.Default : Cursors.Cross; ToolChanged?.Invoke(this, EventArgs.Empty); }
    }

    public void Bind(ProjectSession session, PlaybackEngine engine, MediaLibrary library)
    {
        _session = session;
        _engine = engine;
        _library = library;
        _engine.FrameReady += (_, _) => Invalidate(); // raised on the UI thread, once per tick at most
        _engine.PositionChanged += (_, _) => Invalidate();
    }

    public void Select(Guid? annotationId)
    {
        if (SelectedAnnotationId == annotationId) return;
        CommitTextEdit();
        SelectedAnnotationId = annotationId;
        SelectionChanged?.Invoke(this, EventArgs.Empty);
        Invalidate();
    }

    /// <summary>The rectangle the video occupies inside the control: 16:9, or 9:16 for a vertical project (D41).</summary>
    public RectangleF CanvasRect
    {
        get
        {
            float w = ClientSize.Width, h = ClientSize.Height;
            float a = (float)Canvas.Aspect(_session?.Project.Shape ?? CanvasShape.Landscape);
            float cw = Math.Min(w, h * a), ch = cw / a;
            return new RectangleF((w - cw) / 2, (h - ch) / 2, cw, ch);
        }
    }

    PointF ToNorm(Point p)
    {
        var c = CanvasRect;
        return new PointF(Math.Clamp((p.X - c.X) / c.Width, 0, 1), Math.Clamp((p.Y - c.Y) / c.Height, 0, 1));
    }

    // ---------------- Painting ----------------

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        if (_session is null) return;
        if (_drag == DragMode.Reframe && _reframeMoved && PaintReframe(g)) return;
        var canvas = CanvasRect;

        using (var b = new SolidBrush(Color.Black)) g.FillRectangle(b, canvas);

        if (_engine.HasFrame)
        {
            g.InterpolationMode = InterpolationMode.Bilinear;
            var look = TimelineOps.Locate(_session.Project, _engine.Position)?.Clip;
            lock (_engine.FrameLock)
            {
                Bitmap frame = _engine.Frame;
                if (_engine.PlayingOriginal && _engine.PlayingMedia is { Width: > 0, Height: > 0 } pm &&
                    Math.Abs(pm.Width / (double)pm.Height - 16.0 / 9) > 0.01)
                    frame = Letterboxed(frame, pm.Width, pm.Height);
                if (_session.Project.Shape == CanvasShape.Vertical && look is not null)
                {
                    var lm = _session.Project.FindMedia(look.SourceId);
                    frame = Upright(frame, lm, ClipLook.Fills(_session.Project, look, lm) ? look : null);
                }
                if (look is not null && _session.Project.FindMedia(look.SourceId) is { } bm && ClipLook.BlursBars(_session.Project, look, bm))
                    frame = Blurred(frame, bm);
                if (look is not null && ClipLook.IsCropped(look) &&
                    _session.Project.FindMedia(look.SourceId) is { Width: > 0, Height: > 0 } cm)
                    frame = Masked(frame, cm, look);
                if (look is not null && ClipLook.HasTone(look)) frame = Toned(frame, look);
                if (look is null || !ClipLook.IsZoomed(look))
                {
                    // Fast path, as before zoom existed: GDI+'s ImageAttributes draw is several times
                    // slower, which showed as lag when the window was maximised during playback.
                    g.DrawImage(frame, canvas);
                }
                else
                {
                    var (x, y, w, h) = ClipLook.ViewRect(look);
                    var src = new RectangleF((float)(x * frame.Width), (float)(y * frame.Height), (float)(w * frame.Width), (float)(h * frame.Height));
                    g.PixelOffsetMode = PixelOffsetMode.Half; // no half-pixel shift when drawing a zoomed part
                    using var attrs = new ImageAttributes();
                    attrs.SetWrapMode(WrapMode.TileFlipXY); // edge pixels repeat instead of fading to transparent
                    g.DrawImage(frame, Rectangle.Round(canvas), src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel, attrs);
                    g.PixelOffsetMode = PixelOffsetMode.Default;
                }
            }
            if (_engine.PlayingOriginal && _engine.PlayingMedia is { } om)
                Badge(g, canvas, $"Optimising {_library.GetState(om.Id).Progress:P0}: playing the original for now");
        }
        else if (_engine.WaitingForProxy && StandIn() is { } img)
        {
            // Proxy not ready: show the photo itself (stills) or the thumbnail (videos) so you can keep working.
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.DrawImage(img, Fit(img.Size, canvas));
            Badge(g, canvas, "Optimising for playback…");
        }
        else
        {
            var msg = _session.Project.Timeline.Count == 0 ? "Drop video files here, or click Import"
                    : _engine.WaitingForProxy ? "Optimising clip for editing…"
                    : "";
            TextRenderer.DrawText(g, msg, Font, Rectangle.Round(canvas), Color.Gray,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        g.SetClip(canvas);
        // Overlay tracks (picture-in-picture / cutaways) over the main picture, under the annotations (as in the export).
        _engine.Overlays.Draw(g, canvas, _session.Project, _engine.Position, SelectedOverlayId, Font, CropMode && SelectedOverlayNow() is not null);
        foreach (var a in TimelineOps.VisibleAt(_session.Project, _engine.Position))
        {
            if (a.Id == _editingId) continue; // the inline editor is showing it
            // Fades: the selected one is drawn fully visible so you can see what you're editing.
            float opacity = a.Id == SelectedAnnotationId ? 1f : TimelineOps.AnnotationOpacity(_session.Project, a, _engine.Position);
            AnnotationRenderer.Draw(g, a, canvas, opacity);
        }
        if (_creating is not null) AnnotationRenderer.Draw(g, _creating, canvas);
        g.ResetClip();

        if (Selected() is { } sel && IsVisibleNow(sel)) DrawSelection(g, sel, canvas);

        if (_notice is { } notice)
        {
            var size = TextRenderer.MeasureText(g, notice, Font);
            var r = new Rectangle((int)(canvas.X + (canvas.Width - size.Width) / 2) - 14, (int)canvas.Y + 14, size.Width + 28, size.Height + 14);
            Theme.FillRounded(g, Color.FromArgb(225, 20, 20, 24), r, 8);
            Theme.DrawRounded(g, Color.FromArgb(120, Theme.Accent), 1, r, 8);
            TextRenderer.DrawText(g, notice, Font, r, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    // ---------------- Reframe: where a wide clip's vertical frame sits (D45) ----------------

    (Guid Id, double FrameX) _reframeOrigin;
    int _reframeStartX;
    bool _reframeMoved;

    /// <summary>The clip under the playhead if it fills a vertical frame (so it has a slice to move), with its media.</summary>
    (Clip Clip, SourceMedia Media)? FillClipNow()
    {
        if (_session is null || TimelineOps.Locate(_session.Project, _engine.Position)?.Clip is not { } c) return null;
        var m = _session.Project.FindMedia(c.SourceId);
        return m is not null && ClipLook.Fills(_session.Project, c, m) ? (c, m) : null;
    }

    /// <summary>The clip being reframed, found by id (not by the playhead, which could cross a cut mid-drag).</summary>
    (Clip Clip, SourceMedia Media)? ReframeTarget()
    {
        if (_session?.Project.FindClip(_reframeOrigin.Id) is not { } c) return null;
        var m = _session.Project.FindMedia(c.SourceId);
        return m is not null && ClipLook.Fills(_session.Project, c, m) ? (c, m) : null;
    }

    /// <summary>While reframing, the whole landscape picture is shown in a 16:9 area (not the result's 9:16 frame).</summary>
    RectangleF ReframeStage()
    {
        float w = ClientSize.Width, h = ClientSize.Height, a = 16f / 9;
        float cw = Math.Min(w, h * a), ch = cw / a;
        return new RectangleF((w - cw) / 2, (h - ch) / 2, cw, ch);
    }

    /// <summary>
    /// The reframe view: the whole picture, the 9:16 frame over it, everything outside dimmed. Only the frame is ever
    /// exported; this view exists just while dragging. False if there's nothing to show (falls back to normal paint).
    /// </summary>
    bool PaintReframe(Graphics g)
    {
        if (!_engine.HasFrame || ReframeTarget() is not { } fc) return false;
        var stage = ReframeStage();
        var pic = Fit(new Size(fc.Media.Width, fc.Media.Height), stage);
        lock (_engine.FrameLock)
        {
            Bitmap frame = _engine.Frame;
            if (_engine.PlayingOriginal && _engine.PlayingMedia is { Width: > 0, Height: > 0 } pm &&
                Math.Abs(pm.Width / (double)pm.Height - 16.0 / 9) > 0.01)
                frame = Letterboxed(frame, pm.Width, pm.Height);
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.DrawImage(frame, stage);
        }
        var win = FrameSliceOf(pic, fc.Clip, fc.Media);
        using (var dim = new SolidBrush(Color.FromArgb(170, 0, 0, 0)))
        using (var outside = new Region(stage))
        {
            outside.Exclude(win);
            g.FillRegion(dim, outside);
        }
        using (var pen = new Pen(Theme.Accent, 2)) g.DrawRectangle(pen, win.X, win.Y, win.Width, win.Height);
        Badge(g, stage, "Drag to choose what's in the vertical frame");
        return true;
    }

    void Badge(Graphics g, RectangleF canvas, string text)
    {
        var size = TextRenderer.MeasureText(g, text, Font);
        var badge = new Rectangle((int)canvas.X + 10, (int)canvas.Bottom - 34, size.Width + 22, 24);
        Theme.FillRounded(g, Color.FromArgb(185, 0, 0, 0), badge, 12); // pill
        TextRenderer.DrawText(g, text, Font, badge, Color.Gainsboro, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    Bitmap? _boxed;

    /// <summary>
    /// LibVLC stretches an original to fill 960×540. Squeeze it back to its own shape with black bars,
    /// like the proxy's fit/pad, so zoom and annotations line up the same. Call while holding FrameLock.
    /// </summary>
    Bitmap Letterboxed(Bitmap frame, int mediaW, int mediaH)
    {
        if (_boxed is null || _boxed.Size != frame.Size)
        {
            _boxed?.Dispose();
            _boxed = new Bitmap(frame.Width, frame.Height, PixelFormat.Format32bppRgb);
        }
        using var g = Graphics.FromImage(_boxed);
        g.Clear(Color.Black);
        g.InterpolationMode = InterpolationMode.Bilinear;
        g.DrawImage(frame, Fit(new Size(mediaW, mediaH), new RectangleF(0, 0, frame.Width, frame.Height)));
        return _boxed;
    }

    Bitmap? _upright;

    /// <summary>
    /// Vertical projects (D41): proxies are always 16:9 with the picture fitted in, so cut the picture back out and fit
    /// it into a 9:16 frame of the same height (540x960 from a 960x540 proxy), with black bars like Canvas.FitFilter.
    /// Everything after this (blur, crop mask, tone, zoom) then works on the vertical frame exactly as it does on a
    /// landscape one. A clip that FILLS the frame (D45) gets its full-height 9:16 slice instead, as the export cuts it.
    /// Call while holding FrameLock.
    /// </summary>
    Bitmap Upright(Bitmap frame, SourceMedia? media, Clip? fill)
    {
        int w = frame.Height, h = frame.Width; // 540x960 from a 960x540 proxy: the same pixel count, turned upright
        if (_upright is null || _upright.Width != w || _upright.Height != h)
        {
            _upright?.Dispose();
            _upright = new Bitmap(w, h, PixelFormat.Format32bppRgb);
        }
        var full = new RectangleF(0, 0, frame.Width, frame.Height);
        var pic = media is { Width: > 0, Height: > 0 } ? Fit(new Size(media.Width, media.Height), full) : full;
        var dest = media is { Width: > 0, Height: > 0 } ? Fit(new Size(media.Width, media.Height), new RectangleF(0, 0, w, h)) : new RectangleF(0, 0, w, h);
        if (fill is not null && media is { Width: > 0, Height: > 0 })
        {
            pic = FrameSliceOf(pic, fill, media);
            dest = new RectangleF(0, 0, w, h);
        }
        using var g = Graphics.FromImage(_upright);
        g.Clear(Color.Black);
        g.InterpolationMode = InterpolationMode.Bilinear;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        using var attrs = new ImageAttributes();
        attrs.SetWrapMode(WrapMode.TileFlipXY); // no soft dark edge where the picture meets the proxy's bars
        // Inset the source by half a pixel on padded edges so the proxy's black bars never bleed in.
        var src = RectangleF.FromLTRB(pic.Left > 0.5f ? pic.Left + 0.5f : pic.Left, pic.Top > 0.5f ? pic.Top + 0.5f : pic.Top,
                                      pic.Right < frame.Width - 0.5f ? pic.Right - 0.5f : pic.Right, pic.Bottom < frame.Height - 0.5f ? pic.Bottom - 0.5f : pic.Bottom);
        g.DrawImage(frame, Rectangle.Round(dest), src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel, attrs);
        return _upright;
    }

    /// <summary>The part of <paramref name="picture"/> (where the clip's picture is drawn) that a filling clip shows (D45).</summary>
    static RectangleF FrameSliceOf(RectangleF picture, Clip clip, SourceMedia media)
    {
        var (x, w) = ClipLook.FrameSlice(clip, media.Width / (double)media.Height, Canvas.Aspect(CanvasShape.Vertical));
        return new RectangleF(picture.X + (float)x * picture.Width, picture.Y, (float)w * picture.Width, picture.Height);
    }

    Bitmap? _blurred, _blurSmall;
    byte[]? _blurPixels;

    /// <summary>
    /// The bars filled with a blurred copy of the picture, as the export makes them (ClipLook.BlurFitFilter, D40):
    /// the picture scaled to fill 64×36, blurred and dimmed there (ClipLook.BlurSmall), scaled back up, and the sharp
    /// picture put back where it was. About 2 ms at 960×540. Call while holding FrameLock.
    /// </summary>
    Bitmap Blurred(Bitmap frame, SourceMedia media)
    {
        if (_blurred is null || _blurred.Size != frame.Size)
        {
            _blurred?.Dispose();
            _blurred = new Bitmap(frame.Width, frame.Height, PixelFormat.Format32bppRgb);
        }
        var (bw, bh) = ClipLook.BlurSize(frame.Width, frame.Height); // 64x36, or 36x64 when vertical
        if (_blurSmall is null || _blurSmall.Width != bw || _blurSmall.Height != bh)
        {
            _blurSmall?.Dispose();
            _blurSmall = new Bitmap(bw, bh, PixelFormat.Format32bppRgb);
        }

        // The picture inside the barred frame, and the centred canvas-shaped part of it that fills the background.
        var pic = Fit(new Size(media.Width, media.Height), new RectangleF(0, 0, frame.Width, frame.Height));
        float a = frame.Width / (float)frame.Height;
        float fillW = Math.Min(pic.Width, pic.Height * a), fillH = fillW / a;
        var fill = new RectangleF(pic.X + (pic.Width - fillW) / 2, pic.Y + (pic.Height - fillH) / 2, fillW, fillH);

        using (var g = Graphics.FromImage(_blurSmall))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic; // averages, like ffmpeg's area scale
            g.PixelOffsetMode = PixelOffsetMode.Half;
            using var attrs = new ImageAttributes();
            attrs.SetWrapMode(WrapMode.TileFlipXY);
            g.DrawImage(frame, new Rectangle(0, 0, bw, bh), fill.X, fill.Y, fill.Width, fill.Height, GraphicsUnit.Pixel, attrs);
        }
        var rect = new Rectangle(0, 0, bw, bh);
        var data = _blurSmall.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppRgb);
        try
        {
            int bytes = data.Stride * data.Height;
            if (_blurPixels?.Length != bytes) _blurPixels = new byte[bytes];
            System.Runtime.InteropServices.Marshal.Copy(data.Scan0, _blurPixels, 0, bytes);
            ClipLook.BlurSmall(_blurPixels, bw, bh, data.Stride);
            System.Runtime.InteropServices.Marshal.Copy(_blurPixels, 0, data.Scan0, bytes);
        }
        finally { _blurSmall.UnlockBits(data); }

        using (var g = Graphics.FromImage(_blurred))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            using (var attrs = new ImageAttributes())
            {
                attrs.SetWrapMode(WrapMode.TileFlipXY); // edges repeat instead of fading to black
                g.DrawImage(_blurSmall, new Rectangle(Point.Empty, frame.Size), 0, 0, bw, bh, GraphicsUnit.Pixel, attrs);
            }
            // The sharp picture back on top, pixel for pixel. Inset 1 px from any padded edge so the proxy's black
            // padding never shows as a hairline; edges that touch the frame stay put.
            int W = frame.Width, H = frame.Height;
            var keep = Rectangle.FromLTRB(
                pic.Left > 0.5f ? (int)Math.Ceiling(pic.Left) + 1 : 0,
                pic.Top > 0.5f ? (int)Math.Ceiling(pic.Top) + 1 : 0,
                pic.Right < W - 0.5f ? (int)Math.Floor(pic.Right) - 1 : W,
                pic.Bottom < H - 0.5f ? (int)Math.Floor(pic.Bottom) - 1 : H);
            if (keep.Width > 0 && keep.Height > 0)
            {
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Default;
                g.DrawImage(frame, keep, keep, GraphicsUnit.Pixel);
            }
        }
        return _blurred;
    }

    Bitmap? _masked;

    /// <summary>
    /// A cropped clip, as the export makes it (ClipLook.MaskFilter): the cut edges are blacked out IN PLACE, nothing
    /// moves or rescales; tone and zoom then run as usual. By now the frame holds the picture fitted to 16:9 with bars
    /// (proxy, or a letterboxed original), so find the picture first. Call while holding FrameLock.
    /// </summary>
    Bitmap Masked(Bitmap frame, SourceMedia media, Clip c)
    {
        if (_masked is null || _masked.Size != frame.Size)
        {
            _masked?.Dispose();
            _masked = new Bitmap(frame.Width, frame.Height, PixelFormat.Format32bppRgb);
        }
        var full = new RectangleF(0, 0, frame.Width, frame.Height);
        var pic = Fit(new Size(media.Width, media.Height), full);
        double l = ClipLook.CleanCrop(c.CropLeft), t = ClipLook.CleanCrop(c.CropTop), r = ClipLook.CleanCrop(c.CropRight), b = ClipLook.CleanCrop(c.CropBottom);
        using var g = Graphics.FromImage(_masked);
        g.DrawImageUnscaled(frame, 0, 0);
        using var black = new SolidBrush(Color.Black);
        if (l > 0) g.FillRectangle(black, pic.X, pic.Y, (float)(pic.Width * l), pic.Height);
        if (r > 0) g.FillRectangle(black, pic.Right - (float)(pic.Width * r), pic.Y, (float)(pic.Width * r) + 1, pic.Height);
        if (t > 0) g.FillRectangle(black, pic.X, pic.Y, pic.Width, (float)(pic.Height * t));
        if (b > 0) g.FillRectangle(black, pic.X, pic.Bottom - (float)(pic.Height * b), pic.Width, (float)(pic.Height * b) + 1);
        return _masked;
    }

    Bitmap? _toned;
    byte[]? _toneTable;
    (double B, double C) _toneKey = (double.NaN, double.NaN);

    /// <summary>
    /// The frame with the clip's brightness/contrast curve applied (ClipLook's table, the same values the
    /// export's lutrgb produces). A 960×540 pass is ~1–2 ms. Call while holding the engine's FrameLock.
    /// </summary>
    unsafe Bitmap Toned(Bitmap frame, Clip look)
    {
        if (_toneKey != (look.Brightness, look.Contrast) || _toneTable is null)
        {
            _toneTable = ClipLook.ToneTable(look);
            _toneKey = (look.Brightness, look.Contrast);
        }
        if (_toned is null || _toned.Size != frame.Size)
        {
            _toned?.Dispose();
            _toned = new Bitmap(frame.Width, frame.Height, PixelFormat.Format32bppRgb);
        }
        var rect = new Rectangle(Point.Empty, frame.Size);
        var src = frame.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        var dst = _toned.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
        try
        {
            fixed (byte* t = _toneTable)
            {
                for (int yy = 0; yy < rect.Height; yy++)
                {
                    byte* s = (byte*)src.Scan0 + yy * src.Stride;
                    byte* d = (byte*)dst.Scan0 + yy * dst.Stride;
                    for (int xx = 0; xx < rect.Width; xx++, s += 4, d += 4)
                    {
                        d[0] = t[s[0]];
                        d[1] = t[s[1]];
                        d[2] = t[s[2]];
                        d[3] = 255;
                    }
                }
            }
        }
        finally
        {
            frame.UnlockBits(src);
            _toned.UnlockBits(dst);
        }
        return _toned;
    }

    /// <summary>Picture for the clip under the playhead while its proxy is being made, or null.</summary>
    Image? StandIn()
    {
        if (TimelineOps.Locate(_session.Project, _engine.Position) is not { } hit ||
            _session.Project.FindMedia(hit.Clip.SourceId) is not { } media) return null;
        var path = media.IsStill ? media.OriginalPath : _library.GetState(media.Id).ThumbnailPath;
        if (path is null || !File.Exists(path)) return null;
        if (path == _standInPath) return _standIn;

        _standIn?.Dispose();
        _standIn = null;
        _standInPath = path;
        try
        {
            using var fs = File.OpenRead(path);
            using var src = Image.FromStream(fs);
            ApplyExifOrientation(src);
            // Keep at most ~1080p in memory: a 12 MP photo is 48 MB as a bitmap.
            float scale = Math.Min(1f, Math.Min(1920f / src.Width, 1080f / src.Height));
            _standIn = new Bitmap(src, Math.Max(1, (int)(src.Width * scale)), Math.Max(1, (int)(src.Height * scale)));
        }
        catch (Exception) { /* unreadable by GDI+ (e.g. HEIC): fall back to the text message */ }
        return _standIn;
    }

    /// <summary>Phone photos store rotation in EXIF tag 0x0112; GDI+ doesn't apply it on its own.</summary>
    static void ApplyExifOrientation(Image img)
    {
        if (!img.PropertyIdList.Contains(0x0112)) return;
        var rf = img.GetPropertyItem(0x0112)?.Value?[0] switch
        {
            2 => RotateFlipType.RotateNoneFlipX,
            3 => RotateFlipType.Rotate180FlipNone,
            4 => RotateFlipType.Rotate180FlipX,
            5 => RotateFlipType.Rotate90FlipX,
            6 => RotateFlipType.Rotate90FlipNone,
            7 => RotateFlipType.Rotate270FlipX,
            8 => RotateFlipType.Rotate270FlipNone,
            _ => (RotateFlipType?)null,
        };
        if (rf is { } r) img.RotateFlip(r);
    }

    /// <summary>Letterbox/pillarbox <paramref name="size"/> into <paramref name="box"/>, like Canvas.FitFilter.</summary>
    static RectangleF Fit(Size size, RectangleF box)
    {
        float s = Math.Min(box.Width / size.Width, box.Height / size.Height);
        float w = size.Width * s, h = size.Height * s;
        return new RectangleF(box.X + (box.Width - w) / 2, box.Y + (box.Height - h) / 2, w, h);
    }

    void DrawSelection(Graphics g, Annotation a, RectangleF canvas)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(Color.FromArgb(0, 170, 255), 1.5f) { DashStyle = DashStyle.Dash };
        if (a.Kind == AnnotationKind.Text)
        {
            var r = AnnotationRenderer.TextBounds(a, canvas);
            g.DrawRectangle(pen, r.X - 2, r.Y - 2, r.Width + 4, r.Height + 4);
            return;
        }
        var p1 = AnnotationRenderer.ToCanvas(canvas, a.X1, a.Y1);
        var p2 = AnnotationRenderer.ToCanvas(canvas, a.X2, a.Y2);
        if (a.Kind == AnnotationKind.Box)
        {
            var r = AnnotationRenderer.RectFrom(p1, p2);
            g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
        }
        foreach (var hp in Handles(a, canvas)) DrawHandle(g, hp);
    }

    static void DrawHandle(Graphics g, PointF p)
    {
        var r = new RectangleF(p.X - HandleSize / 2, p.Y - HandleSize / 2, HandleSize, HandleSize);
        g.FillRectangle(Brushes.White, r);
        using var pen = new Pen(Color.FromArgb(0, 170, 255), 1.5f);
        g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
    }

    /// <summary>Handles in order: P1, P2, then for boxes the other two corners (X1,Y2) and (X2,Y1).</summary>
    static PointF[] Handles(Annotation a, RectangleF canvas) => a.Kind switch
    {
        AnnotationKind.Arrow => [AnnotationRenderer.ToCanvas(canvas, a.X1, a.Y1), AnnotationRenderer.ToCanvas(canvas, a.X2, a.Y2)],
        AnnotationKind.Box =>
        [
            AnnotationRenderer.ToCanvas(canvas, a.X1, a.Y1), AnnotationRenderer.ToCanvas(canvas, a.X2, a.Y2),
            AnnotationRenderer.ToCanvas(canvas, a.X1, a.Y2), AnnotationRenderer.ToCanvas(canvas, a.X2, a.Y1),
        ],
        _ => [],
    };

    /// <summary>Resize cursor when hovering a handle of the selected annotation, else null.</summary>
    Cursor? HandleCursorAt(Point p)
    {
        if (Selected() is not { } sel || !IsVisibleNow(sel)) return null;
        var hs = Handles(sel, CanvasRect);
        foreach (var h in hs)
        {
            if (Distance(h, p) > HandleSize) continue;
            if (sel.Kind != AnnotationKind.Box) return Cursors.Cross; // arrow end: free movement
            // Box corner: diagonal depends on which corner it is relative to the box centre.
            float cx = hs.Average(q => q.X), cy = hs.Average(q => q.Y);
            return (h.X - cx) * (h.Y - cy) > 0 ? Cursors.SizeNWSE : Cursors.SizeNESW;
        }
        return null;
    }

    Annotation? Selected() => SelectedAnnotationId is { } id ? _session.Project.FindAnnotation(id) : null;

    // Scrolling over an overlay zooms into it (crop). A burst of wheel notches is ONE undo step: the edit stays open
    // until the wheel has been still for a moment.
    readonly System.Windows.Forms.Timer _wheelCommit = new() { Interval = 600 };
    bool _wheelEditing;

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (_session is null || _drag != DragMode.None || OverlayAt(e.Location) is not { } ov) return;
        if (ov.Id != SelectedOverlayId) OverlayClicked?.Invoke(ov.Id);
        _engine.Pause();
        if (!_wheelEditing)
        {
            _wheelEditing = true;
            _session.BeginEdit();
            _wheelCommit.Tick += WheelCommit;
        }
        var id = ov.Id;
        double factor = Math.Pow(1.1, e.Delta / 120.0);
        _session.Preview(p => { if (p.FindOverlay(id) is { } o) TimelineOps.SetOverlayZoom(p, id, o.Zoom * factor); });
        _wheelCommit.Stop();
        _wheelCommit.Start();
    }

    void WheelCommit(object? sender, EventArgs e)
    {
        _wheelCommit.Stop();
        _wheelCommit.Tick -= WheelCommit;
        _wheelEditing = false;
        _session.CommitEdit();
    }

    /// <summary>The topmost overlay showing under a point, if any.</summary>
    OverlayClip? OverlayAt(Point pt)
    {
        var p = _session.Project;
        return Enumerable.Reverse(TimelineOps.OverlaysAt(p, _engine.Position))
            .FirstOrDefault(o => OverlayLanePlayer.Dest(CanvasRect, o, p.FindMedia(o.SourceId)).Contains(pt));
    }

    bool IsVisibleNow(Annotation a) => TimelineOps.VisibleAt(_session.Project, _engine.Position).Any(v => v.Id == a.Id);

    /// <summary>The selected overlay, if it is showing now.</summary>
    OverlayClip? SelectedOverlayNow() => SelectedOverlayId is { } id
        ? TimelineOps.OverlaysAt(_session.Project, _engine.Position).FirstOrDefault(o => o.Id == id) : null;

    /// <summary>Which grip of the selected overlay is under a point: corners (resize) win over edges (crop).</summary>
    Grip OverlayGripAt(Point pt)
    {
        if (SelectedOverlayNow() is not { } o) return Grip.None;
        var r = OverlayLanePlayer.Dest(CanvasRect, o, _session.Project.FindMedia(o.SourceId));
        float edge = CropMode ? 10 : 7; // crop handles sit just outside the box, so reach a little further
        bool nearL = Math.Abs(pt.X - r.Left) <= edge, nearR = Math.Abs(pt.X - r.Right) <= edge;
        bool nearT = Math.Abs(pt.Y - r.Top) <= edge, nearB = Math.Abs(pt.Y - r.Bottom) <= edge;
        bool inX = pt.X >= r.Left - edge && pt.X <= r.Right + edge, inY = pt.Y >= r.Top - edge && pt.Y <= r.Bottom + edge;
        if (nearT && nearL) return Grip.TopLeft;
        if (nearT && nearR) return Grip.TopRight;
        if (nearB && nearL) return Grip.BottomLeft;
        if (nearB && nearR) return Grip.BottomRight;
        if (nearL && inY) return Grip.Left;
        if (nearR && inY) return Grip.Right;
        if (nearT && inX) return Grip.Top;
        if (nearB && inX) return Grip.Bottom;
        return Grip.None;
    }

    static Cursor GripCursor(Grip g) => g switch
    {
        Grip.Left or Grip.Right => Cursors.SizeWE,
        Grip.Top or Grip.Bottom => Cursors.SizeNS,
        Grip.TopLeft or Grip.BottomRight => Cursors.SizeNWSE,
        _ => Cursors.SizeNESW,
    };

    /// <summary>Start cropping (edge) or resizing (corner) the selected overlay.</summary>
    void BeginOverlayGrip(Grip grip)
    {
        if (SelectedOverlayNow() is not { } o) return;
        var m = _session.Project.FindMedia(o.SourceId);
        var (x, y, w, h) = OverlayLayout.Rect(o, m, Canvas.Aspect(_session.Project.Shape));
        _gripBox = new RectangleF((float)x, (float)y, (float)w, (float)h);
        _gripCropW = ClipLook.CropBox(o.CropLeft, o.CropTop, o.CropRight, o.CropBottom).W;
        _grip = grip;
        _overlayOrigin = (o.Id, o.X, o.Y);
        // Normally edges crop and corners resize; in crop mode everything crops.
        _drag = CropMode || grip is Grip.Left or Grip.Top or Grip.Right or Grip.Bottom ? DragMode.CropOverlay : DragMode.ResizeOverlay;
        _session.BeginEdit();
    }

    /// <summary>
    /// Crop: the dragged edge follows the pointer and the picture stays put. Resize: the opposite corner stays put,
    /// the shape is kept, and the corner follows the pointer.
    /// </summary>
    void DragOverlayGrip(Point pt)
    {
        var c = CanvasRect;
        double mx = (pt.X - c.X) / c.Width, my = (pt.Y - c.Y) / c.Height; // unclamped, so edges can reach the frame edge
        var id = _overlayOrigin.Id;
        if (_drag == DragMode.CropOverlay)
        {
            // The edge (a corner: both its edges) goes where the pointer is; the picture (even zoomed) stays put.
            CropSide? across = _grip switch
            {
                Grip.Left or Grip.TopLeft or Grip.BottomLeft => CropSide.Left,
                Grip.Right or Grip.TopRight or Grip.BottomRight => CropSide.Right,
                _ => null,
            };
            CropSide? down = _grip switch
            {
                Grip.Top or Grip.TopLeft or Grip.TopRight => CropSide.Top,
                Grip.Bottom or Grip.BottomLeft or Grip.BottomRight => CropSide.Bottom,
                _ => null,
            };
            _session.Preview(p =>
            {
                if (across is { } a) TimelineOps.TrimOverlayEdge(p, id, a, mx);
                if (down is { } d) TimelineOps.TrimOverlayEdge(p, id, d, my);
            });
            return;
        }

        var box = _gripBox;
        bool right = _grip is Grip.TopRight or Grip.BottomRight, bottom = _grip is Grip.BottomLeft or Grip.BottomRight;
        double ax = right ? box.Left : box.Right, ay = bottom ? box.Top : box.Bottom; // the corner that stays put
        double ratio = box.Width / box.Height;
        double w = Math.Max(Math.Max(0, right ? mx - ax : ax - mx), Math.Max(0, bottom ? my - ay : ay - my) * ratio);
        double scale = Math.Clamp(w / _gripCropW, OverlayLayout.MinScale, OverlayLayout.MaxScale);
        w = scale * _gripCropW;
        double h = w / ratio;
        double cx = ax + (right ? w : -w) / 2, cy = ay + (bottom ? h : -h) / 2;
        _session.Preview(p => TimelineOps.SetOverlayLayout(p, id, cx, cy, scale));
    }

    // ---------------- Mouse ----------------

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Button != MouseButtons.Left || _session is null) return;
        CommitTextEdit();
        _engine.Pause();

        var canvas = CanvasRect;
        var norm = ToNorm(e.Location);
        _dragStartNorm = norm;

        if (_tool is Tool.Arrow or Tool.Box)
        {
            if (TimelineOps.Locate(_session.Project, _engine.Position) is null) return;
            _drag = DragMode.Create;
            _creating = new Annotation
            {
                Kind = _tool == Tool.Arrow ? AnnotationKind.Arrow : AnnotationKind.Box,
                X1 = norm.X, Y1 = norm.Y, X2 = norm.X, Y2 = norm.Y,
            };
            return;
        }

        if (_tool == Tool.Text)
        {
            Annotation? created = null;
            _session.Execute(p => created = TimelineOps.CreateAnnotation(p, _engine.Position, AnnotationKind.Text, norm.X, norm.Y, 0, 0));
            Tool = Tool.Select;
            if (created is not null)
            {
                Select(created.Id);
                BeginTextEdit(created.Id, selectAll: true);
            }
            return;
        }

        // Crop mode: the overlay being cropped takes every click on it (even under an annotation); a click anywhere
        // else ends crop mode and then does what it normally would.
        if (CropMode)
        {
            if (OverlayGripAt(e.Location) is var cropGrip and not Grip.None) { Select(null); BeginOverlayGrip(cropGrip); return; }
            if (SelectedOverlayNow() is { } co && OverlayLanePlayer.Dest(canvas, co, _session.Project.FindMedia(co.SourceId)).Contains(e.Location))
            {
                Select(null);
                _drag = DragMode.SlideCrop;
                _overlayOrigin = (co.Id, co.X, co.Y);
                _slideOrigin = (co.CropLeft, co.CropTop);
                _session.BeginEdit();
                return;
            }
            CropMode = false;
        }

        // Select tool: handles of the current selection first, then topmost annotation.
        if (Selected() is { } sel && IsVisibleNow(sel))
        {
            var hs = Handles(sel, canvas);
            for (int i = 0; i < hs.Length; i++)
            {
                if (Distance(hs[i], e.Location) <= HandleSize)
                {
                    _drag = i switch { 0 => DragMode.Handle1, 1 => DragMode.Handle2, 2 => DragMode.Corner12, _ => DragMode.Corner21 };
                    _dragOrigin = sel.Clone();
                    _session.BeginEdit();
                    return;
                }
            }
        }

        // The selected overlay's grips: drag an edge to crop, a corner to resize.
        if (OverlayGripAt(e.Location) is var grip and not Grip.None)
        {
            Select(null);
            BeginOverlayGrip(grip);
            return;
        }

        var hit = TimelineOps.VisibleAt(_session.Project, _engine.Position).Reverse()
            .FirstOrDefault(a => AnnotationRenderer.HitTest(a, canvas, e.Location));
        if (hit is null && OverlayAt(e.Location) is { } ov)
        {
            // Drag an overlay around the picture (annotations are on top, so they win the click).
            Select(null);
            OverlayClicked?.Invoke(ov.Id);
            _drag = DragMode.MoveOverlay;
            _overlayOrigin = (ov.Id, ov.X, ov.Y);
            _session.BeginEdit();
            return;
        }
        Select(hit?.Id);
        if (hit is null) OverlayClicked?.Invoke(null);
        if (hit is null && _engine.HasFrame && canvas.Contains(e.Location) && FillClipNow() is { } fc)
        {
            // Empty picture of a clip that fills a vertical frame: drag to move the frame across it (D45). The whole-
            // picture view (and the edit: Preview opens it) only start once the mouse moves, so a plain click to
            // deselect neither flashes the view nor makes an empty edit. Needs a frame on screen to drag against.
            _drag = DragMode.Reframe;
            _reframeOrigin = (fc.Clip.Id, ClipLook.CleanFrameX(fc.Clip.FrameX));
            _reframeStartX = e.X;
            _reframeMoved = false;
            return;
        }
        if (hit is not null)
        {
            _drag = DragMode.Move;
            _dragOrigin = hit.Clone();
            _session.BeginEdit();
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_session is null) return;
        var norm = ToNorm(e.Location);

        if (_drag == DragMode.None)
        {
            if (_tool == Tool.Select && CropMode && SelectedOverlayNow() is { } co)
            {
                var cg = OverlayGripAt(e.Location);
                Cursor = cg != Grip.None ? GripCursor(cg)
                    : OverlayLanePlayer.Dest(CanvasRect, co, _session.Project.FindMedia(co.SourceId)).Contains(e.Location) ? Cursors.SizeAll
                    : Cursors.Default;
            }
            else if (_tool == Tool.Select)
            {
                var grip = HandleCursorAt(e.Location) is null ? OverlayGripAt(e.Location) : Grip.None;
                Cursor = HandleCursorAt(e.Location) ?? (grip != Grip.None ? GripCursor(grip) : null) ?? (TimelineOps.VisibleAt(_session.Project, _engine.Position)
                    .Any(a => AnnotationRenderer.HitTest(a, CanvasRect, e.Location)) || OverlayAt(e.Location) is not null
                    ? Cursors.SizeAll
                    : _engine.HasFrame && CanvasRect.Contains(e.Location) && FillClipNow() is not null ? Cursors.SizeWE : Cursors.Default);
            }
            return;
        }

        if (_drag == DragMode.Reframe)
        {
            if (!_reframeMoved && Math.Abs(e.X - _reframeStartX) < 4) return;
            _reframeMoved = true;
            if (ReframeTarget() is not { } fc) return;
            // The frame follows the mouse across the whole picture, as drawn in the reframe view.
            var pic = Fit(new Size(fc.Media.Width, fc.Media.Height), ReframeStage());
            float travel = pic.Width - FrameSliceOf(pic, fc.Clip, fc.Media).Width;
            if (travel < 1) return;
            var (rid, startX) = _reframeOrigin;
            double fx = startX + (e.X - _reframeStartX) / travel;
            _session.Preview(p => TimelineOps.SetClipFrameX(p, rid, fx));
            Invalidate();
            return;
        }

        if (_drag == DragMode.Create && _creating is not null)
        {
            _creating.X2 = norm.X;
            _creating.Y2 = norm.Y;
            Invalidate();
            return;
        }

        if (_drag is DragMode.CropOverlay or DragMode.ResizeOverlay)
        {
            DragOverlayGrip(e.Location);
            return;
        }

        if (_drag == DragMode.SlideCrop)
        {
            // The picture follows the pointer under the box: crop moves the opposite way, by the pointer's travel as
            // a fraction of the WHOLE picture. Offsets are from the drag's start, so hitting a limit doesn't drift.
            var sid = _overlayOrigin.Id;
            if (_session.Project.FindOverlay(sid) is not { } so) return;
            var c = CanvasRect;
            var (_, _, pw, ph) = OverlayLayout.PictureRect(so, _session.Project.FindMedia(so.SourceId), Canvas.Aspect(_session.Project.Shape));
            if (pw <= 0 || ph <= 0) return;
            double wantX = -((e.X - c.X) / c.Width - _dragStartNorm.X) / pw;
            double wantY = -((e.Y - c.Y) / c.Height - _dragStartNorm.Y) / ph;
            double sdx = wantX - (so.CropLeft - _slideOrigin.Left), sdy = wantY - (so.CropTop - _slideOrigin.Top);
            _session.Preview(p => TimelineOps.SlideOverlayCrop(p, sid, sdx, sdy));
            return;
        }

        if (_drag == DragMode.MoveOverlay)
        {
            // Unclamped mouse position, so the overlay follows the pointer even near the edges.
            var c = CanvasRect;
            double ox = _overlayOrigin.X + (e.X - c.X) / c.Width - _dragStartNorm.X;
            double oy = _overlayOrigin.Y + (e.Y - c.Y) / c.Height - _dragStartNorm.Y;
            var oid = _overlayOrigin.Id;
            _session.Preview(p => TimelineOps.SetOverlayLayout(p, oid, ox, oy, null));
            return;
        }

        if (_dragOrigin is not { } o || SelectedAnnotationId is not { } id) return;
        float dx = norm.X - _dragStartNorm.X, dy = norm.Y - _dragStartNorm.Y;
        var mode = _drag;
        _session.Preview(p =>
        {
            if (p.FindAnnotation(id) is not { } a) return;
            switch (mode)
            {
                case DragMode.Move:
                    // Clamp so the shape can't be dragged off-canvas.
                    float minX = Math.Min(o.X1, o.Kind == AnnotationKind.Text ? o.X1 : o.X2);
                    float maxX = Math.Max(o.X1, o.Kind == AnnotationKind.Text ? o.X1 : o.X2);
                    float minY = Math.Min(o.Y1, o.Kind == AnnotationKind.Text ? o.Y1 : o.Y2);
                    float maxY = Math.Max(o.Y1, o.Kind == AnnotationKind.Text ? o.Y1 : o.Y2);
                    float cdx = Math.Clamp(dx, -minX, 1 - maxX), cdy = Math.Clamp(dy, -minY, 1 - maxY);
                    a.X1 = o.X1 + cdx; a.Y1 = o.Y1 + cdy; a.X2 = o.X2 + cdx; a.Y2 = o.Y2 + cdy;
                    break;
                case DragMode.Handle1: a.X1 = norm.X; a.Y1 = norm.Y; break;
                case DragMode.Handle2: a.X2 = norm.X; a.Y2 = norm.Y; break;
                case DragMode.Corner12: a.X1 = norm.X; a.Y2 = norm.Y; break;
                case DragMode.Corner21: a.X2 = norm.X; a.Y1 = norm.Y; break;
            }
            TimelineOps.SyncLinked(p, id);
        });
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_drag == DragMode.Create && _creating is { } c)
        {
            var canvas = CanvasRect;
            float pxW = Math.Abs(c.X2 - c.X1) * canvas.Width, pxH = Math.Abs(c.Y2 - c.Y1) * canvas.Height;
            _creating = null;
            if (pxW + pxH > 8) // ignore accidental clicks
            {
                Annotation? created = null;
                // Default look (e.g. yellow box) is set in Core, so every piece of a run across a cut gets it.
                _session.Execute(p => created = TimelineOps.CreateAnnotation(p, _engine.Position, c.Kind, c.X1, c.Y1, c.X2, c.Y2));
                if (created is not null) Select(created.Id);
            }
            Tool = Tool.Select;
            Invalidate();
        }
        else if (_drag != DragMode.None)
        {
            _session.CommitEdit();
        }
        bool wasReframing = _drag == DragMode.Reframe && _reframeMoved;
        _drag = DragMode.None;
        _dragOrigin = null;
        _reframeMoved = false;
        if (wasReframing) Invalidate(); // back to the 9:16 result
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (Selected() is { Kind: AnnotationKind.Text } a && AnnotationRenderer.HitTest(a, CanvasRect, e.Location))
            BeginTextEdit(a.Id, selectAll: false);
        // Double-click an overlay to crop it.
        else if (!CropMode && _tool == Tool.Select && OverlayAt(e.Location) is { } ov && ov.Id == SelectedOverlayId)
            CropMode = true;
    }

    static float Distance(PointF a, PointF b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    // ---------------- Inline text editing ----------------

    public void BeginTextEdit(Guid id, bool selectAll)
    {
        if (_session.Project.FindAnnotation(id) is not { Kind: AnnotationKind.Text } a) return;
        CommitTextEdit();
        var canvas = CanvasRect;
        var bounds = AnnotationRenderer.TextBounds(a, canvas);
        var font = AnnotationRenderer.CreateFont(a, canvas);

        _editingId = id;
        _editor = new TextBox
        {
            Multiline = true,
            Text = a.Text.Replace("\n", Environment.NewLine),
            Font = font,
            ForeColor = ColorHex.Parse(a.StrokeColor, Color.White),
            BackColor = Color.FromArgb(40, 40, 40),
            BorderStyle = BorderStyle.FixedSingle,
            Location = Point.Round(bounds.Location),
            Size = new Size((int)Math.Max(bounds.Width + 40, 160), (int)Math.Max(bounds.Height + 10, font.Height + 12)),
        };
        _editor.KeyDown += (_, ke) =>
        {
            if (ke.KeyCode == Keys.Enter && !ke.Shift) { ke.SuppressKeyPress = true; CommitTextEdit(); }
            else if (ke.KeyCode == Keys.Escape) { ke.SuppressKeyPress = true; CancelTextEdit(); }
        };
        _editor.TextChanged += (_, _) =>
        {
            if (_editor is null) return;
            using var g = _editor.CreateGraphics();
            var sz = g.MeasureString(_editor.Text + "W", _editor.Font);
            _editor.Width = (int)Math.Max(160, sz.Width + 20);
            _editor.Height = (int)Math.Max(_editor.Font.Height + 12, sz.Height + 10);
        };
        _editor.LostFocus += (_, _) => CommitTextEdit();
        Controls.Add(_editor);
        _editor.Focus();
        if (selectAll) _editor.SelectAll(); else _editor.SelectionStart = _editor.TextLength;
        Invalidate();
    }

    public void CommitTextEdit()
    {
        if (_editor is null || _editingId is not { } id) return;
        var text = _editor.Text.Replace("\r\n", "\n").TrimEnd();
        CloseEditor();
        _session.Execute(p =>
        {
            if (p.FindAnnotation(id) is null) return;
            if (string.IsNullOrWhiteSpace(text)) TimelineOps.DeleteAnnotation(p, id); // empty text = delete
            else { p.FindAnnotation(id)!.Text = text; TimelineOps.SyncLinked(p, id); }
        });
    }

    void CancelTextEdit() => CloseEditor();

    void CloseEditor()
    {
        var ed = _editor;
        _editor = null;
        _editingId = null;
        if (ed is not null)
        {
            var font = ed.Font;
            Controls.Remove(ed);
            ed.Dispose();
            font.Dispose();
        }
        Focus();
        Invalidate();
    }
}
