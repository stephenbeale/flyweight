using System.Drawing.Imaging;
using Flyweight.Core.Editing;
using Flyweight.Core.Model;

namespace Flyweight.App.Rendering;

/// <summary>Renders each visible annotation to a transparent full-frame PNG for ffmpeg to overlay.</summary>
public static class OverlayRenderer
{
    /// <summary>
    /// Drawing stays on the calling (UI) thread: AnnotationRenderer shares GDI+ objects that aren't thread-safe. The
    /// slow part, PNG encoding a full frame, runs on the thread pool, and awaiting it lets the dialog repaint and take
    /// clicks between annotations. Rendering everything in one go froze the window long enough on big projects for
    /// Windows to swap in its "Not responding" ghost, which swallowed clicks on Cancel.
    /// </summary>
    public static async Task<Dictionary<Guid, string>> RenderAllAsync(Project project, int width, int height, string directory,
        IProgress<double>? progress = null, CancellationToken ct = default)
    {
        Directory.CreateDirectory(directory);
        var result = new Dictionary<Guid, string>();
        var canvas = new RectangleF(0, 0, width, height);
        var visible = project.Annotations.Where(a => TimelineOps.AnnotationRange(project, a) is not null).ToList(); // skip trimmed-out ones

        for (int i = 0; i < visible.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var a = visible[i];
            using var bmp = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                AnnotationRenderer.Draw(g, a, canvas);
            }
            var path = Path.Combine(directory, $"{a.Id:N}.png");
            await Task.Run(() => bmp.Save(path, ImageFormat.Png), ct);
            result[a.Id] = path;
            progress?.Report((i + 1) / (double)visible.Count);
        }
        return result;
    }
}
