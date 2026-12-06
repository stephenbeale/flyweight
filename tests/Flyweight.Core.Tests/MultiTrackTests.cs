using Flyweight.Core.Editing;
using Flyweight.Core.Export;
using Flyweight.Core.Media;
using Flyweight.Core.Model;

namespace Flyweight.Core.Tests;

/// <summary>Overlay tracks, separating a clip's audio, and inserting at the playhead.</summary>
public class MultiTrackTests
{
    static readonly double Landscape = Canvas.Aspect(CanvasShape.Landscape);
    static TimeSpan S(double s) => TimeSpan.FromSeconds(s);

    static SourceMedia Video(string name, double secs, int w = 1920, int h = 1080, bool audio = true) => new()
    {
        OriginalPath = name, Duration = S(secs), Fps = 30, Width = w, Height = h, HasAudio = audio,
    };

    // ---------------- Insert at playhead ----------------

    [Fact]
    public void InsertMediaAt_splits_the_clip_under_the_playhead_and_puts_the_file_between()
    {
        var p = new Project();
        var a = Video("a.mp4", 10);
        var b = Video("b.mp4", 4);
        TimelineOps.Append(p, a);

        var inserted = TimelineOps.InsertMediaAt(p, b, S(6));

        Assert.Equal([a.Id, b.Id, a.Id], p.Timeline.Select(c => c.SourceId));
        Assert.Equal(S(6), p.Timeline[0].Out);
        Assert.Equal(S(6), p.Timeline[2].In);
        Assert.Equal(S(6), TimelineOps.ClipStart(p, inserted.Id));
        Assert.Equal(S(14), TimelineOps.TotalDuration(p));
    }

    [Fact]
    public void InsertMediaAt_a_cut_does_not_split()
    {
        var p = new Project();
        TimelineOps.Append(p, Video("a.mp4", 5));
        TimelineOps.Append(p, Video("b.mp4", 5));

        var inserted = TimelineOps.InsertMediaAt(p, Video("c.mp4", 2), S(5));

        Assert.Equal(3, p.Timeline.Count);
        Assert.Equal(1, p.Timeline.IndexOf(inserted));
    }

    [Fact]
    public void InsertMediaAt_the_end_appends()
    {
        var p = new Project();
        TimelineOps.Append(p, Video("a.mp4", 5));
        var inserted = TimelineOps.InsertMediaAt(p, Video("b.mp4", 2), S(5));
        Assert.Equal(1, p.Timeline.IndexOf(inserted));
        Assert.Equal(2, p.Timeline.Count);
    }

    [Fact]
    public void InsertMediaAt_refuses_audio_files()
    {
        var p = new Project();
        TimelineOps.Append(p, Video("a.mp4", 5));
        var mp3 = new SourceMedia { OriginalPath = "x.mp3", Duration = S(3), HasAudio = true, IsAudioOnly = true };
        Assert.Throws<ArgumentException>(() => TimelineOps.InsertMediaAt(p, mp3, S(1)));
    }

    // ---------------- Separate audio ----------------

    [Fact]
    public void SeparateAudio_puts_the_clip_sound_on_the_audio_track_and_mutes_the_clip()
    {
        var p = new Project();
        TimelineOps.Append(p, Video("intro.mp4", 3));
        var a = Video("talk.mp4", 20);
        var clip = TimelineOps.Append(p, a);
        TimelineOps.TrimIn(p, clip.Id, S(2));
        TimelineOps.SetClipVolume(p, clip.Id, 0.7);

        var item = TimelineOps.SeparateAudio(p, clip.Id)!;

        Assert.Equal(a.Id, item.SourceId);
        Assert.Equal(S(3), item.Start);       // where the clip starts on the timeline
        Assert.Equal(S(2), item.In);          // the same footage
        Assert.Equal(S(20), item.Out);
        Assert.Equal(0.7, item.Volume, 3);
        Assert.True(clip.Muted);
        Assert.Contains(item, p.AudioTrack);

        // Deleting an earlier clip keeps it in sync with its video (it slides left with it)...
        TimelineOps.Delete(p, p.Timeline[0].Id);
        Assert.Equal(S(0), item.Start);
        // ...unless asked not to.
        TimelineOps.Append(p, Video("c.mp4", 5));
        TimelineOps.Delete(p, p.Timeline[0].Id, keepTracksInSync: false);
        Assert.Equal(S(0), item.Start);
    }

    // ---------------- Delete keeps the other tracks in sync ----------------

    static SourceMedia Song(double secs) => new() { OriginalPath = "song.mp3", Duration = S(secs), HasAudio = true, IsAudioOnly = true };

    [Fact]
    public void Deleting_a_clip_slides_later_overlays_and_audio_left_and_leaves_earlier_ones()
    {
        var p = new Project();
        TimelineOps.Append(p, Video("a.mp4", 10));                 // 0–10
        var mid = TimelineOps.Append(p, Video("b.mp4", 5));        // 10–15  ← deleted
        TimelineOps.Append(p, Video("c.mp4", 10));                 // 15–25
        var early = TimelineOps.AddOverlay(p, Video("cam.mp4", 30), S(2));
        early.Out = S(5);                                          // 2–7: before the cut
        var late = TimelineOps.AddOverlay(p, Video("cam2.mp4", 30), S(17));
        late.Out = S(4);                                           // 17–21: after it
        var music = TimelineOps.AddAudio(p, Song(3), S(20));       // 20–23: after it

        TimelineOps.Delete(p, mid.Id);

        Assert.Equal((S(2), S(5)), (early.Start, early.Duration));
        Assert.Equal((S(12), S(4)), (late.Start, late.Duration));
        Assert.Equal((S(15), S(3)), (music.Start, music.Duration));
    }

    [Fact]
    public void Deleting_a_clip_cuts_the_same_stretch_out_of_overlapping_items()
    {
        var p = new Project();
        TimelineOps.Append(p, Video("a.mp4", 10));                 // 0–10
        var mid = TimelineOps.Append(p, Video("b.mp4", 5));        // 10–15  ← deleted
        TimelineOps.Append(p, Video("c.mp4", 10));                 // 15–25
        var endsInside = TimelineOps.AddOverlay(p, Video("x.mp4", 30), S(8));   // 8–12
        endsInside.Out = S(4);
        var startsInside = TimelineOps.AddOverlay(p, Video("y.mp4", 30), S(13)); // 13–18
        startsInside.Out = S(5);
        var inside = TimelineOps.AddOverlay(p, Video("z.mp4", 30), S(11));       // 11–13
        inside.Out = S(2);
        TimelineOps.AddAudio(p, Song(60), S(5));                   // 5–65: spans the whole cut

        TimelineOps.Delete(p, mid.Id);

        Assert.Equal((S(8), S(0), S(2)), (endsInside.Start, endsInside.In, endsInside.Out));     // 8–10
        Assert.Equal((S(10), S(2), S(5)), (startsInside.Start, startsInside.In, startsInside.Out)); // 10–13, same footage after the cut
        Assert.DoesNotContain(inside, p.Overlays);

        // The music is cut in two: what played under the deleted clip is gone, the rest stays under its footage.
        Assert.Equal(2, p.AudioTrack.Count);
        var (left, right) = (p.AudioTrack[0], p.AudioTrack[1]);
        Assert.Equal((S(5), S(0), S(5)), (left.Start, left.In, left.Out));    // 5–10 plays song 0–5
        Assert.Equal((S(10), S(10), S(60)), (right.Start, right.In, right.Out)); // from 10 plays song 10–60
    }

    // ---------------- Trimming a clip edge keeps the other tracks in sync ----------------

    [Fact]
    public void Trimming_a_clip_end_shorter_cuts_that_stretch_from_the_tracks_and_slides_later_items()
    {
        var p = new Project();
        var a = TimelineOps.Append(p, Video("a.mp4", 10));         // 0–10
        TimelineOps.Append(p, Video("b.mp4", 10));                 // 10–20
        var over = TimelineOps.AddOverlay(p, Video("cam.mp4", 30), S(8)); // 8–12: across the cut
        over.Out = S(4);
        TimelineOps.AddAudio(p, Song(3), S(15));                   // 15–18

        var snap = TimelineOps.CaptureTracks(p, a.Id);
        TimelineOps.TrimOut(p, a.Id, S(7), snap);                  // a is now 0–7: its 7–10 is gone

        // The overlay lost the 8–10 part that sat over the removed footage; its 10–12 part now starts at 7.
        var o = Assert.Single(p.Overlays);
        Assert.Equal((S(7), S(2), S(4)), (o.Start, o.In, o.Out));
        Assert.Equal(S(12), p.AudioTrack[0].Start);                // slid left by 3

        // Dragging back to where it was restores everything exactly (from the snapshot, nothing lost).
        TimelineOps.TrimOut(p, a.Id, S(10), snap);
        o = Assert.Single(p.Overlays);
        Assert.Equal((over.Id, S(8), S(0), S(4)), (o.Id, o.Start, o.In, o.Out));
        Assert.Equal(S(15), p.AudioTrack[0].Start);
    }

    [Fact]
    public void Bringing_footage_back_at_a_clip_front_opens_a_gap_and_splits_items_across_the_edge()
    {
        var p = new Project();
        TimelineOps.Append(p, Video("x.mp4", 5));                  // 0–5
        var a = TimelineOps.Append(p, Video("a.mp4", 10));         // 5–12 after the trim below
        TimelineOps.TrimIn(p, a.Id, S(3));
        var over = TimelineOps.AddOverlay(p, Video("cam.mp4", 30), S(4)); // 4–8: across the start of a
        over.Out = S(4);

        TimelineOps.TrimIn(p, a.Id, S(1), TimelineOps.CaptureTracks(p, a.Id)); // 2s of a's footage back, at 5

        Assert.Equal(2, p.Overlays.Count);
        var (left, right) = (p.Overlays[0], p.Overlays[1]);
        Assert.Equal((S(4), S(0), S(1)), (left.Start, left.In, left.Out));   // 4–5, over x as before
        Assert.Equal((S(7), S(1), S(4)), (right.Start, right.In, right.Out)); // 7–10: still over a's footage 3–6
    }

    [Fact]
    public void Trimming_without_a_snapshot_leaves_the_tracks_alone()
    {
        var p = new Project();
        var a = TimelineOps.Append(p, Video("a.mp4", 10));
        var music = TimelineOps.AddAudio(p, Song(5), S(12));
        TimelineOps.TrimOut(p, a.Id, S(6));
        Assert.Equal(S(12), music.Start);
    }

    // ---------------- Overlay speed ----------------

    [Fact]
    public void Overlay_speed_changes_its_timeline_length_and_maps_timeline_to_footage()
    {
        var p = new Project();
        TimelineOps.Append(p, Video("main.mp4", 30));
        var o = TimelineOps.AddOverlay(p, Video("cam.mp4", 10), S(2)); // 2–12 at 1x
        TimelineOps.SetOverlaySpeed(p, o.Id, 2);

        Assert.Equal(S(5), o.Duration);              // 10 s of footage in 5 s
        Assert.Equal(S(7), o.End);
        Assert.Equal(S(4), o.SourceAt(S(2)));        // 2 s in plays footage 4 s
        TimelineOps.SetOverlaySpeed(p, o.Id, 9);
        Assert.Equal(TimelineOps.MaxSpeed, o.Speed); // clamped

        var still = TimelineOps.AddOverlay(p, new SourceMedia { OriginalPath = "pic.png", Duration = S(8), IsStill = true, Width = 100, Height = 100 }, S(0));
        TimelineOps.SetOverlaySpeed(p, still.Id, 2);
        Assert.Equal(1, still.Speed);                // stills have no speed
    }

    [Fact]
    public void Splitting_or_trimming_a_sped_up_overlay_keeps_the_same_footage_on_screen()
    {
        var p = new Project();
        TimelineOps.Append(p, Video("main.mp4", 30));
        var o = TimelineOps.AddOverlay(p, Video("cam.mp4", 10), S(2));
        TimelineOps.SetOverlaySpeed(p, o.Id, 2);     // 2–7, footage 0–10

        var right = TimelineOps.SplitOverlayAt(p, o.Id, S(4))!; // 2 s in = footage 4 s
        Assert.Equal((S(0), S(4)), (o.In, o.Out));
        Assert.Equal((S(4), S(4), S(10), 2.0), (right.Start, right.In, right.Out, right.Speed));
        Assert.Equal(S(7), right.End);

        // Trimming the front keeps the end where it is on the timeline.
        TimelineOps.TrimOverlayIn(p, right.Id, S(6));
        Assert.Equal((S(5), S(7)), (right.Start, right.End));
    }

    [Fact]
    public void A_sped_up_overlay_is_exported_at_its_speed_and_refuses_separate_audio()
    {
        var p = new Project();
        TimelineOps.Append(p, Video("C:/v/main.mp4", 30));
        var o = TimelineOps.AddOverlay(p, Video("C:/v/cam.mp4", 10), S(2));
        TimelineOps.SetOverlaySpeed(p, o.Id, 1.5);
        var plan = ExportPlan.Build(p, new ExportSettings { UseHardwareEncoder = false }, new Dictionary<Guid, string>(), "out.mp4");

        int cam = plan.Arguments.ToList().IndexOf("C:/v/cam.mp4");
        Assert.Equal("10", plan.Arguments[cam - 2]);            // -t: all 10 s of footage are read...
        Assert.Contains("setpts=(PTS-STARTPTS)/1.5", plan.FilterGraph); // ...and played 1.5x faster
        Assert.Contains("atempo=1.5", plan.FilterGraph);        // its sound too, keeping pitch
        Assert.Null(TimelineOps.SeparateOverlayAudio(p, o.Id)); // audio-track items play at 1x
    }

    // ---------------- Split every track (Shift+S) ----------------

    [Fact]
    public void SplitAllAt_cuts_the_clip_and_every_overlay_and_audio_item_under_the_playhead()
    {
        var p = new Project();
        TimelineOps.Append(p, Video("main.mp4", 20));
        TimelineOps.AddOverlay(p, Video("cam.mp4", 30), S(2));           // 2–32: across 10
        var late = TimelineOps.AddOverlay(p, Video("cut.mp4", 3), S(15)); // 15–18: not at 10
        TimelineOps.AddAudio(p, Song(60), S(0));                          // across 10

        Assert.Equal(3, TimelineOps.SplitAllAt(p, S(10)));
        Assert.Equal(2, p.Timeline.Count);
        Assert.Equal(3, p.Overlays.Count);                                // cam in two, "late" untouched
        Assert.Equal(S(15), late.Start);
        Assert.Equal(2, p.AudioTrack.Count);
        Assert.All(p.Overlays.Where(x => x.SourceId == p.Overlays[0].SourceId), x => Assert.True(x.End <= S(10) || x.Start >= S(10)));

        Assert.Equal(0, TimelineOps.SplitAllAt(p, S(10)));               // already cut there: nothing to do
    }

    [Fact]
    public void Deleting_several_clips_keeps_tracks_in_sync_whatever_the_order()
    {
        var p = new Project();
        var c0 = TimelineOps.Append(p, Video("a.mp4", 4));   // 0–4   ← deleted
        TimelineOps.Append(p, Video("b.mp4", 6));            // 4–10
        var c2 = TimelineOps.Append(p, Video("c.mp4", 5));   // 10–15 ← deleted
        TimelineOps.Append(p, Video("d.mp4", 5));            // 15–20
        var o = TimelineOps.AddOverlay(p, Video("cam.mp4", 30), S(16)); // over d.mp4, 1s in
        o.Out = S(2);

        TimelineOps.Delete(p, c0.Id);
        TimelineOps.Delete(p, c2.Id);

        Assert.Equal(S(7), o.Start); // b (6s) then d: still 1s into d.mp4
    }

    [Fact]
    public void SeparateAudio_refuses_silent_stills_and_sped_up_clips()
    {
        var p = new Project();
        var silent = TimelineOps.Append(p, Video("silent.mp4", 5, audio: false));
        var fast = TimelineOps.Append(p, Video("fast.mp4", 5));
        TimelineOps.SetClipSpeed(p, fast.Id, 2);

        Assert.Null(TimelineOps.SeparateAudio(p, silent.Id));
        Assert.Null(TimelineOps.SeparateAudio(p, fast.Id));
        Assert.NotNull(TimelineOps.CannotSeparateAudio(p, fast.Id));
        Assert.Empty(p.AudioTrack);
        Assert.False(fast.Muted);
    }

    [Fact]
    public void Separated_audio_from_a_video_file_exports_from_that_file()
    {
        var p = new Project();
        var a = Video("C:/v/talk.mp4", 10);
        var clip = TimelineOps.Append(p, a);
        TimelineOps.SeparateAudio(p, clip.Id);

        var plan = ExportPlan.Build(p, new ExportSettings { UseHardwareEncoder = false }, new Dictionary<Guid, string>(), "out.mp4");

        Assert.Equal(2, plan.Arguments.Count(x => x == "C:/v/talk.mp4")); // the clip's picture, and its sound on the audio track
        Assert.Contains("anullsrc", plan.FilterGraph);                      // the muted clip itself is silent
        Assert.Contains("amix=inputs=2", plan.FilterGraph);
    }

    // ---------------- Overlays ----------------

    [Fact]
    public void AddOverlay_places_a_picture_in_picture_bottom_right_inside_the_frame()
    {
        var p = new Project();
        TimelineOps.Append(p, Video("main.mp4", 30));
        var cam = Video("cam.mp4", 10);

        var o = TimelineOps.AddOverlay(p, cam, S(4));

        Assert.Contains(o, p.Overlays);
        Assert.Contains(cam, p.Media);
        Assert.Equal((S(4), S(0), S(10), 1), (o.Start, o.In, o.Out, o.Track));
        var (x, y, w, h) = OverlayLayout.Rect(o, cam, Landscape);
        Assert.Equal(TimelineOps.DefaultOverlayScale, w, 3);
        Assert.Equal(w, h, 3); // 16:9 footage on a 16:9 canvas: same fraction both ways
        Assert.InRange(x + w, 0.95, 0.98);
        Assert.InRange(y + h, 0.93, 0.96);
        Assert.True(x > 0.5 && y > 0.5);
    }

    [Fact]
    public void Overlay_keeps_its_shape_for_vertical_footage()
    {
        var phone = Video("phone.mp4", 5, 1080, 1920);
        var o = new OverlayClip { Scale = 0.2, X = 0.5, Y = 0.5 };
        var (_, _, w, h) = OverlayLayout.Rect(o, phone, Landscape);
        // 0.2 of 1920 px wide = 384 px; 9:16 → 682.7 px tall = 0.632 of 1080.
        Assert.Equal(0.2, w, 3);
        Assert.Equal(384.0 * 16 / 9 / 1080, h, 3);

        var (px, py, pw, ph) = OverlayLayout.PixelRect(o, phone, 1920, 1080);
        Assert.Equal(0, pw % 2);
        Assert.Equal(0, ph % 2);
        Assert.Equal(384, pw);
        Assert.InRange(ph, 682, 684);
        Assert.Equal(960 - pw / 2, px);
        Assert.Equal(540 - ph / 2, py);
    }

    [Fact]
    public void FullFrame_placement_fills_the_canvas_and_corners_go_back_to_picture_in_picture()
    {
        var p = new Project();
        TimelineOps.Append(p, Video("main.mp4", 30));
        var o = TimelineOps.AddOverlay(p, Video("broll.mp4", 5), S(0));

        TimelineOps.PlaceOverlay(p, o.Id, OverlayPosition.FullFrame);
        Assert.Equal((0.5, 0.5, 1.0), (o.X, o.Y, o.Scale));
        Assert.Equal((0, 0, 1920, 1080), OverlayLayout.PixelRect(o, p.FindMedia(o.SourceId), 1920, 1080));

        TimelineOps.PlaceOverlay(p, o.Id, OverlayPosition.TopLeft);
        Assert.Equal(TimelineOps.DefaultOverlayScale, o.Scale, 3);
        Assert.True(o.X < 0.5 && o.Y < 0.5);
    }

    [Fact]
    public void Overlay_layout_and_tracks_are_clamped()
    {
        var p = new Project();
        var o = TimelineOps.AddOverlay(p, Video("cam.mp4", 10), S(-5), track: 9);
        Assert.Equal(TimeSpan.Zero, o.Start);
        Assert.Equal(TimelineOps.MaxOverlayTracks, o.Track);

        TimelineOps.SetOverlayLayout(p, o.Id, 2, -1, 5);
        Assert.Equal((1.0, 0.0, OverlayLayout.MaxScale), (o.X, o.Y, o.Scale));
        TimelineOps.SetOverlayLayout(p, o.Id, null, null, 0.01);
        Assert.Equal(OverlayLayout.MinScale, o.Scale);

        TimelineOps.MoveOverlay(p, o.Id, S(3), 0);
        Assert.Equal((S(3), 1), (o.Start, o.Track));
    }

    [Fact]
    public void Trimming_an_overlay_front_keeps_its_end_in_place()
    {
        var p = new Project();
        var o = TimelineOps.AddOverlay(p, Video("cam.mp4", 10), S(5));
        TimelineOps.TrimOverlayIn(p, o.Id, S(2));
        Assert.Equal((S(7), S(2), S(15)), (o.Start, o.In, o.End));

        TimelineOps.TrimOverlayOut(p, o.Id, S(99));
        Assert.Equal(S(10), o.Out); // not past the end of the file
    }

    [Fact]
    public void OverlaysAt_lists_the_overlays_showing_bottom_track_first()
    {
        var p = new Project();
        var top = TimelineOps.AddOverlay(p, Video("a.mp4", 10), S(0), track: 2);
        var bottom = TimelineOps.AddOverlay(p, Video("b.mp4", 10), S(2), track: 1);
        TimelineOps.AddOverlay(p, Video("c.mp4", 1), S(20));

        Assert.Equal(new[] { top }, TimelineOps.OverlaysAt(p, S(1)));
        Assert.Equal(new[] { bottom, top }, TimelineOps.OverlaysAt(p, S(5)));
        Assert.Empty(TimelineOps.OverlaysAt(p, S(15)));
    }

    [Fact]
    public void FreeOverlayTrack_picks_the_lowest_track_with_room()
    {
        var p = new Project();
        TimelineOps.AddOverlay(p, Video("a.mp4", 10), S(0), track: 1);
        Assert.Equal(2, TimelineOps.FreeOverlayTrack(p, S(5), S(3)));
        Assert.Equal(1, TimelineOps.FreeOverlayTrack(p, S(10), S(3))); // starts as the other ends
    }

    [Fact]
    public void Removing_media_removes_its_overlays_and_counts_them_first()
    {
        var p = new Project();
        TimelineOps.Append(p, Video("main.mp4", 30));
        var cam = Video("cam.mp4", 10);
        TimelineOps.AddOverlay(p, cam, S(1));
        TimelineOps.AddOverlay(p, cam, S(15));

        Assert.Equal(2, TimelineOps.UsageCount(p, cam.Id));
        TimelineOps.RemoveMedia(p, cam.Id);
        Assert.Empty(p.Overlays);
    }

    [Fact]
    public void SeparateOverlayAudio_moves_its_sound_to_the_audio_track()
    {
        var p = new Project();
        var o = TimelineOps.AddOverlay(p, Video("cam.mp4", 10), S(4));
        TimelineOps.TrimOverlayIn(p, o.Id, S(1));

        var item = TimelineOps.SeparateOverlayAudio(p, o.Id)!;

        Assert.Equal((S(5), S(1), S(10)), (item.Start, item.In, item.Out));
        Assert.True(o.Muted);
    }

    [Fact]
    public void Overlays_survive_save_and_old_files_load_without_any()
    {
        var p = new Project();
        TimelineOps.Append(p, Video("main.mp4", 30));
        var o = TimelineOps.AddOverlay(p, Video("cam.mp4", 10), S(4), track: 2);
        TimelineOps.SetOverlayLayout(p, o.Id, 0.25, 0.3, 0.5);
        o.Muted = true;

        var back = ProjectSerializer.Deserialize(ProjectSerializer.Serialize(p)).Overlays.Single();
        Assert.Equal((o.Id, o.SourceId, 2, S(4), 0.25, 0.3, 0.5, true),
            (back.Id, back.SourceId, back.Track, back.Start, back.X, back.Y, back.Scale, back.Muted));

        var json = ProjectSerializer.Serialize(new Project()).Replace("\"Overlays\": [],", "").Replace("\"Overlays\":[],", "");
        Assert.DoesNotContain("Overlays", json);
        Assert.Empty(ProjectSerializer.Deserialize(json).Overlays);
    }

    [Fact]
    public void Export_scales_and_places_overlays_over_the_main_track_under_the_annotations()
    {
        var p = new Project();
        TimelineOps.Append(p, Video("C:/v/main.mp4", 20));
        var o = TimelineOps.AddOverlay(p, Video("C:/v/cam.mp4", 10), S(4));
        TimelineOps.SetOverlayLayout(p, o.Id, 0.5, 0.5, 0.5);
        TimelineOps.AddOverlay(p, Video("C:/v/late.mp4", 5), S(25)); // after the video ends: left out
        var box = TimelineOps.CreateAnnotation(p, S(5), AnnotationKind.Box, 0, 0, .5f, .5f)!;

        var plan = ExportPlan.Build(p, new ExportSettings { UseHardwareEncoder = false },
            new Dictionary<Guid, string> { [box.Id] = "box.png" }, "out.mp4");
        var g = plan.FilterGraph;

        Assert.Contains("C:/v/cam.mp4", plan.Arguments);
        Assert.DoesNotContain("C:/v/late.mp4", plan.Arguments);
        Assert.Contains("scale=960:540", g);
        Assert.Contains("setpts=PTS+4/TB", g);
        Assert.Contains("[vcat][ov0]overlay=480:270:eof_action=pass:enable='between(t,4,14)'[vo0]", g);
        Assert.Contains("[vo0][", g); // the annotation PNG goes on top of the overlay
        Assert.Contains("amix=inputs=2", g); // the overlay's own sound is mixed in
    }

    [Fact]
    public void Overlay_zoom_crops_the_source_and_keeps_the_box()
    {
        var p = new Project();
        var o = TimelineOps.AddOverlay(p, Video("cam.mp4", 10), S(0));
        var box = OverlayLayout.Rect(o, p.FindMedia(o.SourceId), Landscape);
        Assert.Equal((0.0, 0.0, 1.0, 1.0), OverlayLayout.CropRect(o));
        Assert.Equal("", OverlayLayout.CropFilter(o));

        TimelineOps.SetOverlayZoom(p, o.Id, 2);
        Assert.Equal((0.25, 0.25, 0.5, 0.5), OverlayLayout.CropRect(o)); // centred: the middle half each way
        TimelineOps.SetOverlayPan(p, o.Id, 1, 0);
        Assert.Equal((0.5, 0.0, 0.5, 0.5), OverlayLayout.CropRect(o));   // top-right quarter
        Assert.Equal(box, OverlayLayout.Rect(o, p.FindMedia(o.SourceId), Landscape)); // same box on screen

        TimelineOps.SetOverlayZoom(p, o.Id, 99);
        Assert.Equal(OverlayLayout.MaxZoom, o.Zoom);
        TimelineOps.SetOverlayZoom(p, o.Id, 0.2);
        Assert.Equal(1, o.Zoom);
    }

    [Fact]
    public void Zoomed_overlay_is_cropped_before_scaling_in_the_export()
    {
        var p = new Project();
        TimelineOps.Append(p, Video("main.mp4", 20));
        var o = TimelineOps.AddOverlay(p, Video("cam.mp4", 10), S(1));
        TimelineOps.SetOverlayZoom(p, o.Id, 2);

        var g = ExportPlan.Build(p, new ExportSettings { UseHardwareEncoder = false }, new Dictionary<Guid, string>(), "out.mp4").FilterGraph;

        Assert.Contains("crop=w='2*trunc(iw*0.5/2)':h='2*trunc(ih*0.5/2)':x='2*trunc(iw*0.25/2)':y='2*trunc(ih*0.25/2)',scale=", g);
    }

    [Fact]
    public void SplitOverlayAt_cuts_it_into_two_independent_halves()
    {
        var p = new Project();
        var o = TimelineOps.AddOverlay(p, Video("cam.mp4", 10), S(4), track: 2);
        TimelineOps.SetOverlayZoom(p, o.Id, 2);
        TimelineOps.SetOverlayLayout(p, o.Id, 0.3, 0.4, 0.5);

        var right = TimelineOps.SplitOverlayAt(p, o.Id, S(7))!;

        Assert.Equal((S(4), S(0), S(3)), (o.Start, o.In, o.Out));
        Assert.Equal((S(7), S(3), S(10), S(14)), (right.Start, right.In, right.Out, right.End));
        Assert.Equal((2, 0.3, 0.4, 0.5, 2.0), (right.Track, right.X, right.Y, right.Scale, right.Zoom));
        Assert.NotEqual(o.Id, right.Id);
        Assert.Equal(p.Overlays.IndexOf(o) + 1, p.Overlays.IndexOf(right));

        // Each half is its own now.
        TimelineOps.SetOverlayZoom(p, right.Id, 1);
        Assert.Equal(2, o.Zoom);
    }

    [Theory]
    [InlineData(4.0)]   // at its start
    [InlineData(14.0)]  // at its end
    [InlineData(20.0)]  // not on it
    public void SplitOverlayAt_refuses_cuts_at_or_outside_its_ends(double t)
    {
        var p = new Project();
        var o = TimelineOps.AddOverlay(p, Video("cam.mp4", 10), S(4));
        Assert.Null(TimelineOps.SplitOverlayAt(p, o.Id, S(t)));
        Assert.Single(p.Overlays);
    }

    [Fact]
    public void SplitAudioAt_cuts_an_audio_item_in_two()
    {
        var p = new Project();
        var clip = TimelineOps.Append(p, Video("talk.mp4", 10));
        var a = TimelineOps.SeparateAudio(p, clip.Id)!;
        TimelineOps.SetAudioVolume(p, a.Id, 0.5);

        var right = TimelineOps.SplitAudioAt(p, a.Id, S(6))!;

        Assert.Equal((S(0), S(6)), (a.In, a.Out));
        Assert.Equal((S(6), S(6), S(10), 0.5), (right.Start, right.In, right.Out, right.Volume));
        Assert.Equal(2, p.AudioTrack.Count);
    }

    [Fact]
    public void Cropping_an_overlay_moves_only_that_edge_and_the_picture_stays_put()
    {
        var p = new Project();
        var cam = Video("cam.mp4", 10);
        var o = TimelineOps.AddOverlay(p, cam, S(0));
        TimelineOps.SetOverlayLayout(p, o.Id, 0.5, 0.5, 0.4);
        var (x0, y0, w0, h0) = OverlayLayout.Rect(o, cam, Landscape); // 0.3–0.7 across

        TimelineOps.SetOverlayCrop(p, o.Id, CropSide.Left, 0.25);
        var (x, y, w, h) = OverlayLayout.Rect(o, cam, Landscape);
        Assert.Equal(x0 + 0.1, x, 6);       // the left edge moved in by a quarter of the picture
        Assert.Equal(x0 + w0, x + w, 6);    // the right edge stayed
        Assert.Equal((y0, h0), (y, h));     // height untouched

        // The source pixel at a given screen point is the same before and after: nothing slid.
        double screenX = 0.55;
        double before = (screenX - x0) / w0;                       // fraction across the uncropped picture
        var (sx, _, sw, _) = OverlayLayout.CropRect(o);
        double after = sx + (screenX - x) / w * sw;
        Assert.Equal(before, after, 6);

        TimelineOps.SetOverlayCrop(p, o.Id, CropSide.Right, 0.25);
        (x, _, w, _) = OverlayLayout.Rect(o, cam, Landscape);
        Assert.Equal((0.4, 0.6), (Math.Round(x, 6), Math.Round(x + w, 6)));
        Assert.Equal((0.25, 0.0, 0.5, 1.0), OverlayLayout.CropRect(o));

        // Zoom then works inside what's left.
        TimelineOps.SetOverlayZoom(p, o.Id, 2);
        var (cx, cy, cw, ch) = OverlayLayout.CropRect(o);
        Assert.Equal((0.375, 0.25, 0.25, 0.5), (Math.Round(cx, 6), Math.Round(cy, 6), Math.Round(cw, 6), Math.Round(ch, 6)));
    }

    /// <summary>Where a source point (fractions of the source) appears on the canvas, or null if it's outside the box.</summary>
    static (double X, double Y)? ScreenOf(OverlayClip o, SourceMedia m, double u, double v)
    {
        var (bx, by, bw, bh) = OverlayLayout.Rect(o, m, Landscape);
        var (vx, vy, vw, vh) = OverlayLayout.CropRect(o);
        if (u < vx - 1e-9 || u > vx + vw + 1e-9 || v < vy - 1e-9 || v > vy + vh + 1e-9) return null;
        return (bx + (u - vx) / vw * bw, by + (v - vy) / vh * bh);
    }

    [Theory]
    [InlineData(CropSide.Left, 0.66)]
    [InlineData(CropSide.Right, 0.80)]
    [InlineData(CropSide.Top, 0.33)]
    [InlineData(CropSide.Bottom, 0.50)]
    [InlineData(CropSide.Right, 0.95)] // uncropping back out
    public void Dragging_an_edge_of_a_zoomed_cropped_overlay_moves_only_that_edge_and_nothing_slides(CropSide side, double edge)
    {
        // Like the owner's: zoomed 311% inside an existing crop.
        var p = new Project();
        var cam = Video("cam.mp4", 10);
        var o = TimelineOps.AddOverlay(p, cam, S(0));
        TimelineOps.SetOverlayLayout(p, o.Id, 0.77, 0.43, 0.48);
        o.CropLeft = 0.13; o.CropTop = 0.16; o.CropRight = 0.35; o.CropBottom = 0.27;
        TimelineOps.SetOverlayZoom(p, o.Id, 3.11);
        var (x0, y0, w0, h0) = OverlayLayout.Rect(o, cam, Landscape);
        var (vx, vy, vw, vh) = OverlayLayout.CropRect(o);
        double zoom = o.Zoom, scale = o.Scale;
        // A source point that stays visible (inside the box after the trim too) before the drag.
        var probe = (u: vx + vw * 0.2, v: vy + vh * 0.2);
        if (side is CropSide.Left) probe.u = vx + vw * 0.9;
        if (side is CropSide.Top) probe.v = vy + vh * 0.9;
        var before = ScreenOf(o, cam, probe.u, probe.v)!.Value;

        TimelineOps.TrimOverlayEdge(p, o.Id, side, edge);

        var (x, y, w, h) = OverlayLayout.Rect(o, cam, Landscape);
        switch (side)
        {
            case CropSide.Left: Assert.Equal(edge, x, 6); Assert.Equal(x0 + w0, x + w, 6); Assert.Equal((y0, h0), (y, h)); break;
            case CropSide.Right: Assert.Equal(edge, x + w, 6); Assert.Equal(x0, x, 6); Assert.Equal((y0, h0), (y, h)); break;
            case CropSide.Top: Assert.Equal(edge, y, 6); Assert.Equal(y0 + h0, y + h, 6); Assert.Equal((x0, w0), (x, w)); break;
            default: Assert.Equal(edge, y + h, 6); Assert.Equal(y0, y, 6); Assert.Equal((x0, w0), (x, w)); break;
        }
        var after = ScreenOf(o, cam, probe.u, probe.v)!.Value;
        Assert.Equal(before.X, after.X, 6); // the picture didn't slide or grow
        Assert.Equal(before.Y, after.Y, 6);
        Assert.Equal((zoom, scale), (o.Zoom, o.Scale));
    }

    [Fact]
    public void Dragging_an_edge_past_the_limit_stops_at_the_tightest_crop()
    {
        var p = new Project();
        var cam = Video("cam.mp4", 10);
        var o = TimelineOps.AddOverlay(p, cam, S(0));
        TimelineOps.SetOverlayLayout(p, o.Id, 0.5, 0.5, 0.4); // 0.3–0.7 across
        TimelineOps.TrimOverlayEdge(p, o.Id, CropSide.Right, 0.0); // way past the left edge
        var (x, _, w, _) = OverlayLayout.Rect(o, cam, Landscape);
        Assert.Equal(0.3, x, 6);                                   // left edge untouched
        Assert.Equal(0.4 * (1 - ClipLook.MaxCropEach), w, 6);      // one side can take at most 45%
        Assert.Equal(ClipLook.MaxCropEach, o.CropRight, 6);
        Assert.Equal(0, o.CropLeft, 6);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(2.0)]
    public void PictureRect_is_the_whole_source_lined_up_with_the_box(double zoom)
    {
        var p = new Project();
        var cam = Video("cam.mp4", 10);
        var o = TimelineOps.AddOverlay(p, cam, S(0));
        TimelineOps.SetOverlayLayout(p, o.Id, 0.5, 0.5, 0.4);
        TimelineOps.SetOverlayZoom(p, o.Id, zoom);
        TimelineOps.TrimOverlayEdge(p, o.Id, CropSide.Left, 0.4);
        TimelineOps.TrimOverlayEdge(p, o.Id, CropSide.Bottom, 0.55);

        var (px, py, pw, ph) = OverlayLayout.PictureRect(o, cam, Landscape);
        // Every source point the box shows lands where the whole picture's rectangle says it does.
        foreach (var (u, v) in new[] { (0.5, 0.5), (0.45, 0.4), (0.6, 0.3) })
            if (ScreenOf(o, cam, u, v) is { } s)
            {
                Assert.Equal(px + u * pw, s.X, 6);
                Assert.Equal(py + v * ph, s.Y, 6);
            }
        Assert.Equal(0.4 * zoom, pw, 6); // the uncropped width, magnified by the zoom
        Assert.Equal(16.0 / 9 / Landscape, pw / ph, 6); // keeps the source's shape (16:9 source on a 16:9 canvas)
    }

    [Fact]
    public void PictureRect_of_an_uncropped_unzoomed_overlay_is_its_box()
    {
        var p = new Project();
        var cam = Video("cam.mp4", 10, 1080, 1920);
        var o = TimelineOps.AddOverlay(p, cam, S(0));
        var box = OverlayLayout.Rect(o, cam, Landscape);
        var pic = OverlayLayout.PictureRect(o, cam, Landscape);
        Assert.Equal(box.X, pic.X, 9);
        Assert.Equal(box.Y, pic.Y, 9);
        Assert.Equal(box.W, pic.W, 9);
        Assert.Equal(box.H, pic.H, 9);
    }

    [Fact]
    public void SlideOverlayCrop_moves_the_picture_under_a_box_that_stays_put()
    {
        var p = new Project();
        var cam = Video("cam.mp4", 10);
        var o = TimelineOps.AddOverlay(p, cam, S(0));
        TimelineOps.SetOverlayLayout(p, o.Id, 0.5, 0.5, 0.4);
        TimelineOps.TrimOverlayEdge(p, o.Id, CropSide.Left, 0.4);  // crop 25% off the left
        TimelineOps.TrimOverlayEdge(p, o.Id, CropSide.Top, 0.45);
        var box = OverlayLayout.Rect(o, cam, Landscape);
        var pic = OverlayLayout.PictureRect(o, cam, Landscape);

        TimelineOps.SlideOverlayCrop(p, o.Id, -0.1, -0.05); // show more of the left and of the top

        Assert.Equal(box, OverlayLayout.Rect(o, cam, Landscape));
        var moved = OverlayLayout.PictureRect(o, cam, Landscape);
        Assert.Equal(pic.X + 0.1 * pic.W, moved.X, 6); // the picture slid right under the box
        Assert.Equal(pic.Y + 0.05 * pic.H, moved.Y, 6); // and down
        Assert.Equal(0.15, o.CropLeft, 6);
        Assert.Equal(0.10, o.CropRight, 6);
    }

    [Fact]
    public void SlideOverlayCrop_stops_at_the_edge_of_the_picture_and_the_crop_limit()
    {
        var p = new Project();
        var cam = Video("cam.mp4", 10);
        var o = TimelineOps.AddOverlay(p, cam, S(0));
        TimelineOps.SetOverlayCrop(p, o.Id, CropSide.Left, 0.2);
        TimelineOps.SetOverlayCrop(p, o.Id, CropSide.Top, 0.4);
        TimelineOps.SetOverlayCrop(p, o.Id, CropSide.Bottom, 0.1);

        TimelineOps.SlideOverlayCrop(p, o.Id, -5, 5);   // can't show past the source's left edge or bottom limit
        Assert.Equal((0.0, 0.2), (o.CropLeft, o.CropRight));
        Assert.Equal(0.45, o.CropTop, 9);               // top crop can't pass 45%
        Assert.Equal(0.05, o.CropBottom, 9);

        var before = (o.CropLeft, o.CropTop, o.CropRight, o.CropBottom);
        var q = new Project();
        var plain = TimelineOps.AddOverlay(q, cam, S(0));
        TimelineOps.SlideOverlayCrop(q, plain.Id, 0.3, -0.3); // nothing cropped: nothing to slide
        Assert.Equal((0.0, 0.0, 0.0, 0.0), (plain.CropLeft, plain.CropTop, plain.CropRight, plain.CropBottom));
        Assert.Equal(before, (o.CropLeft, o.CropTop, o.CropRight, o.CropBottom));
    }

    [Fact]
    public void Crop_is_clamped_and_full_frame_fills_with_the_cropped_picture()
    {
        var p = new Project();
        var cam = Video("cam.mp4", 10);
        var o = TimelineOps.AddOverlay(p, cam, S(0));
        TimelineOps.SetOverlayCrop(p, o.Id, CropSide.Top, 0.9);
        Assert.Equal(ClipLook.MaxCropEach, o.CropTop);
        TimelineOps.SetOverlayCrop(p, o.Id, CropSide.Top, -1);
        Assert.Equal(0, o.CropTop);

        // Cut the sides to a square-ish 8:9 picture: full frame makes it as tall as the frame.
        TimelineOps.SetOverlayCrop(p, o.Id, CropSide.Left, 0.25);
        TimelineOps.SetOverlayCrop(p, o.Id, CropSide.Right, 0.25);
        TimelineOps.PlaceOverlay(p, o.Id, OverlayPosition.FullFrame);
        var (x, y, w, h) = OverlayLayout.Rect(o, cam, Landscape);
        Assert.Equal((0.25, 0.0, 0.5, 1.0), (Math.Round(x, 6), Math.Round(y, 6), Math.Round(w, 6), Math.Round(h, 6)));
    }

    [Fact]
    public void Clip_crop_is_applied_before_the_fit_in_export_and_kept_by_split_and_reset_clears_it()
    {
        var p = new Project();
        var clip = TimelineOps.Append(p, Video("C:/v/main.mp4", 20));
        TimelineOps.SetClipCrop(p, clip.Id, CropSide.Bottom, 0.2);
        Assert.True(ClipLook.IsCropped(clip));
        Assert.False(ClipLook.IsDefault(clip));
        Assert.Equal(16.0 / 9 / 0.8, ClipLook.CroppedAspect(16.0 / 9, 0, 0, 0, 0.2), 6);

        var g = ExportPlan.Build(p, new ExportSettings { UseHardwareEncoder = false }, new Dictionary<Guid, string>(), "out.mp4").FilterGraph;
        // Blacked out in place on the original, before the fit: the picture doesn't move or rescale.
        Assert.Contains("drawbox=x=0:y=ih*0.8:w=iw:h=ih*0.2+1:color=black:t=fill,scale=1920:1080", g);
        Assert.DoesNotContain("crop=", g);

        var right = TimelineOps.SplitAt(p, S(10))!;
        Assert.Equal(0.2, right.CropBottom);

        TimelineOps.ResetClipLook(p, clip.Id);
        Assert.Equal(0, clip.CropBottom);
    }

    [Fact]
    public void Old_files_load_overlays_unzoomed()
    {
        var p = new Project();
        TimelineOps.AddOverlay(p, Video("cam.mp4", 10), S(0));
        var json = ProjectSerializer.Serialize(p).Replace("\"Zoom\": 1,", "").Replace("\"PanX\": 0.5,", "").Replace("\"PanY\": 0.5,", "");
        Assert.DoesNotContain("PanX", json);
        var o = ProjectSerializer.Deserialize(json).Overlays.Single();
        Assert.Equal((1.0, 0.5, 0.5), (o.Zoom, o.PanX, o.PanY));
    }

    [Fact]
    public void Muted_overlay_is_not_heard_in_the_export()
    {
        var p = new Project();
        TimelineOps.Append(p, Video("main.mp4", 20));
        var o = TimelineOps.AddOverlay(p, Video("cam.mp4", 10), S(4));
        TimelineOps.SetOverlayMuted(p, o.Id, true);

        var plan = ExportPlan.Build(p, new ExportSettings { UseHardwareEncoder = false }, new Dictionary<Guid, string>(), "out.mp4");

        Assert.DoesNotContain("amix", plan.FilterGraph);
    }
}
