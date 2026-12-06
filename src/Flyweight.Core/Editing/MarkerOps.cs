using Flyweight.Core.Model;

namespace Flyweight.Core.Editing;

/// <summary>Chapter markers: add, move, and map between source time and timeline time.</summary>
public static class MarkerOps
{
    /// <summary>Add a marker at timeline time <paramref name="t"/>, anchored to the clip there.</summary>
    public static Marker? Add(Project p, TimeSpan t, string? title = null)
    {
        if (TimelineOps.Locate(p, t) is not { } hit) return null;
        var m = new Marker
        {
            ClipId = hit.Clip.Id,
            SourceTime = hit.SourceTime,
            Title = string.IsNullOrWhiteSpace(title) ? NextDefaultTitle(p) : title.Trim(),
        };
        p.Markers.Add(m);
        return m;
    }

    /// <summary>Re-anchor a marker to whatever is at timeline time <paramref name="t"/> (dragging it).</summary>
    public static void MoveTo(Project p, Guid markerId, TimeSpan t)
    {
        if (p.FindMarker(markerId) is not { } m || TimelineOps.Locate(p, t) is not { } hit) return;
        m.ClipId = hit.Clip.Id;
        m.SourceTime = hit.SourceTime;
    }

    /// <summary>Where the marker sits on the timeline, or null if its clip is gone or it is trimmed out of view.</summary>
    public static TimeSpan? TimelineTime(Project p, Marker m)
    {
        int idx = p.Timeline.FindIndex(c => c.Id == m.ClipId);
        if (idx < 0) return null;
        var clip = p.Timeline[idx];
        if (m.SourceTime < clip.In || m.SourceTime >= clip.Out) return null;
        return TimelineOps.ClipStart(p, idx) + clip.TimelineOffset(m.SourceTime); // speed-aware (D28)
    }

    /// <summary>All visible markers in timeline order.</summary>
    public static List<(Marker Marker, TimeSpan Time)> Visible(Project p) =>
        [.. p.Markers
            .Select(m => (Marker: m, Time: TimelineTime(p, m)))
            .Where(x => x.Time is not null)
            .Select(x => (x.Marker, x.Time!.Value))
            .OrderBy(x => x.Item2)];

    /// <summary>Title of the automatic first chapter (YouTube chapters must start at 0:00).</summary>
    public const string IntroTitle = "Intro";

    /// <summary>Markers this close to the start count as the 0:00 chapter (YouTube works in whole seconds).</summary>
    static readonly TimeSpan IntroWindow = TimeSpan.FromSeconds(1);

    /// <summary>True if a visible marker already sits at 0:00 (within the first second).</summary>
    public static bool HasStartMarker(Project p) => Visible(p) is [var first, ..] && first.Time < IntroWindow;

    /// <summary>
    /// Default title for a marker added at <paramref name="t"/>: "Intro" at the very start when there's no 0:00 chapter
    /// yet, otherwise "Chapter n" counting the chapters after the intro.
    /// </summary>
    public static string NextDefaultTitle(Project p, TimeSpan t)
    {
        bool hasStart = HasStartMarker(p);
        if (!hasStart && t < IntroWindow) return IntroTitle;
        int afterIntro = Visible(p).Count(x => x.Time >= IntroWindow);
        return $"Chapter {afterIntro + 1}";
    }

    public static string NextDefaultTitle(Project p) => NextDefaultTitle(p, TimeSpan.MaxValue);

    /// <summary>
    /// Add a chapter marker the way the M key does: if there's no 0:00 chapter yet, an "Intro" marker is put at the
    /// start too (owner, 2026-12-06: users shouldn't have to add it themselves). One call = one undo step.
    /// </summary>
    public static Marker? AddChapter(Project p, TimeSpan t, string? title = null)
    {
        if (TimelineOps.Locate(p, t) is null) return null;
        if (t >= IntroWindow) EnsureIntro(p);
        return Add(p, t, string.IsNullOrWhiteSpace(title) ? NextDefaultTitle(p, t) : title);
    }

    /// <summary>Put an "Intro" marker at 0:00 unless one is already there. Returns it, or null if none was needed.</summary>
    public static Marker? EnsureIntro(Project p)
    {
        if (p.Timeline.Count == 0 || HasStartMarker(p)) return null;
        return Add(p, TimeSpan.Zero, IntroTitle);
    }

    public static void Rename(Project p, Guid markerId, string title)
    {
        if (p.FindMarker(markerId) is { } m && !string.IsNullOrWhiteSpace(title)) m.Title = title.Trim();
    }

    public static void Delete(Project p, Guid markerId) => p.Markers.RemoveAll(m => m.Id == markerId);
}
