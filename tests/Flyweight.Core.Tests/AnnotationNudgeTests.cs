using Flyweight.Core.Editing;
using Flyweight.Core.Media;
using Flyweight.Core.Model;

namespace Flyweight.Core.Tests;

public sealed class AnnotationNudgeTests
{
    static TimeSpan S(double s) => TimeSpan.FromSeconds(s);

    static (Project p, Annotation a) WithBox(CanvasShape shape = CanvasShape.Landscape)
    {
        var p = new Project { Shape = shape };
        var m = new SourceMedia { OriginalPath = "a.mp4", Duration = S(10), Fps = 30 };
        p.Media.Add(m);
        TimelineOps.Append(p, m);
        var box = TimelineOps.CreateAnnotation(p, S(1), AnnotationKind.Box, .5f, .5f, .6f, .6f)!;
        return (p, box);
    }

    [Fact]
    public void Nudge_moves_by_whole_1080p_pixels_and_keeps_the_size()
    {
        var (p, a) = WithBox();
        TimelineOps.NudgeAnnotation(p, a.Id, 10, -5);
        Assert.Equal(.5f + 10f / 1920, a.X1, 1e-5f);
        Assert.Equal(.6f + 10f / 1920, a.X2, 1e-5f);
        Assert.Equal(.5f - 5f / 1080, a.Y1, 1e-5f);
        Assert.Equal(.6f - 5f / 1080, a.Y2, 1e-5f);
    }

    [Fact]
    public void Vertical_projects_use_1080x1920_pixels()
    {
        var (p, a) = WithBox(CanvasShape.Vertical);
        TimelineOps.NudgeAnnotation(p, a.Id, 10, 10);
        Assert.Equal(.5f + 10f / 1080, a.X1, 1e-5f);
        Assert.Equal(.5f + 10f / 1920, a.Y1, 1e-5f);
    }

    [Fact]
    public void Nudge_stops_at_the_canvas_edge_without_squashing_the_shape()
    {
        var (p, a) = WithBox();
        TimelineOps.NudgeAnnotation(p, a.Id, 5000, 5000);
        Assert.Equal(1f, a.X2, 1e-5f);
        Assert.Equal(1f, a.Y2, 1e-5f);
        Assert.Equal(.1f, a.X2 - a.X1, 1e-4f);
        Assert.Equal(.1f, a.Y2 - a.Y1, 1e-4f);
    }

    [Fact]
    public void Nudge_never_deletes_and_is_one_undo_step()
    {
        var (p, a) = WithBox();
        var session = new ProjectSession();
        session.Load(p, null);
        session.Execute(proj => TimelineOps.NudgeAnnotation(proj, a.Id, 1, 0));
        Assert.Single(session.Project.Annotations);
        Assert.NotEqual(.5f, session.Project.Annotations[0].X1);
        session.Undo();
        Assert.Equal(.5f, session.Project.Annotations[0].X1, 1e-5f);
    }
}
