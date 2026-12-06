using Flyweight.Core.Editing;
using Flyweight.Core.Export;
using Flyweight.Core.Model;

namespace Flyweight.Core.Tests;

public class IntroChapterAndFreezeOverlayTests
{
    static TimeSpan S(double s) => TimeSpan.FromSeconds(s);

    static Project OneMinute()
    {
        var p = new Project();
        var a = new SourceMedia { OriginalPath = "a.mp4", Duration = S(60), Fps = 30, Width = 1920, Height = 1080 };
        p.Media.Add(a);
        TimelineOps.Append(p, a);
        return p;
    }

    static SourceMedia Still() =>
        new() { OriginalPath = "f.png", IsStill = true, Duration = SourceMedia.StillMaxDuration, Width = 1920, Height = 1080, Fps = 30 };

    // ---------------- Automatic 0:00 Intro chapter ----------------

    [Fact]
    public void First_chapter_adds_an_intro_marker_at_0_00()
    {
        var p = OneMinute();
        var m = MarkerOps.AddChapter(p, S(20), "Setup")!;

        Assert.Equal(2, p.Markers.Count);
        var visible = MarkerOps.Visible(p);
        Assert.Equal((TimeSpan.Zero, "Intro"), (visible[0].Time, visible[0].Marker.Title));
        Assert.Equal(m.Id, visible[1].Marker.Id);
    }

    [Fact]
    public void Intro_is_added_only_once()
    {
        var p = OneMinute();
        MarkerOps.AddChapter(p, S(20), "A");
        MarkerOps.AddChapter(p, S(40), "B");
        Assert.Single(p.Markers, m => m.Title == "Intro");
        Assert.Equal(3, p.Markers.Count);
    }

    [Fact]
    public void A_marker_already_at_the_start_is_kept_as_the_first_chapter()
    {
        var p = OneMinute();
        MarkerOps.AddChapter(p, S(0.4), "Welcome");
        MarkerOps.AddChapter(p, S(30), "Main");
        Assert.DoesNotContain(p.Markers, m => m.Title == "Intro");
        Assert.Equal(2, p.Markers.Count);
    }

    [Fact]
    public void Default_titles_are_intro_at_the_start_then_chapter_numbers()
    {
        var p = OneMinute();
        Assert.Equal("Intro", MarkerOps.NextDefaultTitle(p, S(0)));
        Assert.Equal("Chapter 1", MarkerOps.NextDefaultTitle(p, S(20)));
        MarkerOps.AddChapter(p, S(20)); // + Intro
        Assert.Equal("Chapter 1", p.Markers.Single(m => m.Title != "Intro").Title);
        Assert.Equal("Chapter 2", MarkerOps.NextDefaultTitle(p, S(40)));
    }

    [Fact]
    public void An_intro_marker_pushed_off_0_00_is_listed_at_0_00_not_twice()
    {
        var p = OneMinute();
        MarkerOps.AddChapter(p, S(20), "Setup");
        // Something goes in before the first clip: the Intro marker now sits at 10 s.
        TimelineOps.InsertMedia(p, new SourceMedia { OriginalPath = "pre.mp4", Duration = S(10), Fps = 30 }, 0);

        var c = YouTubeChapters.Build(p);
        Assert.Equal([(S(0), "Intro"), (S(30), "Setup")], c.Chapters);
    }

    // ---------------- Freeze frame as an overlay (sound carries on) ----------------

    [Fact]
    public void Freeze_overlay_covers_the_frame_without_rippling_the_timeline()
    {
        var p = OneMinute();
        var before = TimelineOps.TotalDuration(p);

        var o = TimelineOps.AddFreezeOverlay(p, S(12), Still(), S(4))!;

        Assert.Equal(before, TimelineOps.TotalDuration(p));     // nothing moved: the audio stays in sync
        Assert.Single(p.Timeline);
        Assert.Equal((S(12), S(16), 1), (o.Start, o.End, o.Track));
        Assert.Equal((0.5, 0.5), (o.X, o.Y));
        Assert.Equal(1.0, o.Scale, 3);                           // full frame
    }

    [Fact]
    public void Freeze_overlay_goes_above_overlays_it_overlaps()
    {
        var p = OneMinute();
        var pip = new SourceMedia { OriginalPath = "cam.mp4", Duration = S(30), Fps = 30, Width = 1280, Height = 720 };
        TimelineOps.AddOverlay(p, pip, S(10), track: 2);

        var o = TimelineOps.AddFreezeOverlay(p, S(12), Still(), S(4))!;
        Assert.Equal(3, o.Track);

        var later = TimelineOps.AddFreezeOverlay(p, S(45), Still(), S(4))!; // nothing there
        Assert.Equal(1, later.Track);
    }

    [Fact]
    public void Freeze_overlay_outside_the_timeline_does_nothing()
    {
        var p = OneMinute();
        Assert.Null(TimelineOps.AddFreezeOverlay(p, S(90), Still(), S(4)));
        Assert.Empty(p.Overlays);
    }
}
