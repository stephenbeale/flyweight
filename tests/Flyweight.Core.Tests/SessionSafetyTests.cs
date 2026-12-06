using Flyweight.Core.Editing;
using Flyweight.Core.Model;

namespace Flyweight.Core.Tests;

/// <summary>Every change to the project must be undoable and mark it dirty (so autosave and the save prompt see it).</summary>
public class SessionSafetyTests
{
    static TimeSpan S(double s) => TimeSpan.FromSeconds(s);

    static (ProjectSession s, Guid clipId) OneClip()
    {
        var s = new ProjectSession();
        var m = new SourceMedia { OriginalPath = "a.mp4", Duration = S(10), Fps = 30 };
        s.Execute(p => { p.Media.Add(m); TimelineOps.Append(p, m); });
        return (s, s.Project.Timeline[0].Id);
    }

    [Fact]
    public void Undo_in_the_middle_of_a_drag_leaves_the_rest_of_the_drag_undoable()
    {
        var (s, id) = OneClip();
        s.BeginEdit();
        s.Preview(p => TimelineOps.TrimIn(p, id, S(2)));

        s.Undo(); // Ctrl+Z while the mouse is still down: the drag so far becomes a step and is undone
        Assert.Equal(TimeSpan.Zero, s.Project.Timeline[0].In);

        // The mouse keeps moving, then is released.
        s.Preview(p => TimelineOps.TrimIn(p, id, S(3)));
        s.CommitEdit();
        Assert.Equal(S(3), s.Project.Timeline[0].In);
        Assert.True(s.IsDirty);

        s.Undo(); // undoes the rest of the drag, not the clip that was there before it
        Assert.Single(s.Project.Timeline);
        Assert.Equal(TimeSpan.Zero, s.Project.Timeline[0].In);
    }

    [Fact]
    public void A_preview_without_BeginEdit_still_becomes_one_undo_step_and_marks_the_project_dirty()
    {
        var (s, id) = OneClip();
        s.Load(s.Project, null); // fresh: clean, no history
        Assert.False(s.IsDirty);

        s.Preview(p => TimelineOps.TrimIn(p, id, S(1)));
        s.Preview(p => TimelineOps.TrimIn(p, id, S(2)));
        s.CommitEdit();

        Assert.True(s.IsDirty);
        Assert.True(s.CanUndo);
        s.Undo();
        Assert.Equal(TimeSpan.Zero, s.Project.Timeline[0].In);
        Assert.False(s.CanUndo);
    }

    [Fact]
    public void An_edit_that_throws_is_rolled_back_and_adds_no_undo_step()
    {
        var (s, _) = OneClip();
        var before = ProjectSerializer.Serialize(s.Project);
        int changed = 0;
        s.Changed += (_, _) => changed++;

        Assert.Throws<InvalidOperationException>(() => s.Execute(p =>
        {
            p.Timeline.Clear(); // half-applied when it fails
            throw new InvalidOperationException("boom");
        }));

        Assert.Equal(before, ProjectSerializer.Serialize(s.Project));
        Assert.Equal(1, changed); // the UI is told to redraw the restored project
        s.Undo();
        Assert.Empty(s.Project.Timeline); // the one undo step left is the original append
        Assert.False(s.CanUndo);
    }

    [Fact]
    public void SaveCopy_writes_the_project_elsewhere_and_keeps_working_on_the_open_file()
    {
        var dir = Directory.CreateTempSubdirectory("flyweight-copy-").FullName;
        try
        {
            var (s, id) = OneClip();
            var original = Path.Combine(dir, "My video.flyweight");
            s.Save(original);
            s.Execute(p => TimelineOps.TrimIn(p, id, S(2))); // an unsaved change

            var copy = Path.Combine(dir, "Backup", "My video copy.flyweight");
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            s.SaveCopy(copy);

            Assert.Equal(original, s.FilePath);      // still working on the original
            Assert.True(s.IsDirty);                  // and its change is still unsaved
            Assert.True(s.CanUndo);
            Assert.Equal(S(2), ProjectSerializer.Load(copy).Timeline[0].In); // the copy has the change
            Assert.Equal(TimeSpan.Zero, ProjectSerializer.Load(original).Timeline[0].In); // the original file doesn't
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void SaveCopy_onto_the_open_file_is_a_normal_save()
    {
        var dir = Directory.CreateTempSubdirectory("flyweight-copy-").FullName;
        try
        {
            var (s, id) = OneClip();
            var original = Path.Combine(dir, "My video.flyweight");
            s.Save(original);
            s.Execute(p => TimelineOps.TrimIn(p, id, S(3)));

            s.SaveCopy(Path.Combine(dir, "MY VIDEO.flyweight")); // same file, different case

            Assert.False(s.IsDirty);
            Assert.Equal(S(3), ProjectSerializer.Load(original).Timeline[0].In);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void SaveCopy_of_an_untitled_project_leaves_it_untitled()
    {
        var dir = Directory.CreateTempSubdirectory("flyweight-copy-").FullName;
        try
        {
            var (s, _) = OneClip();
            var copy = Path.Combine(dir, "Untitled copy.flyweight");
            s.SaveCopy(copy);
            Assert.Null(s.FilePath);
            Assert.True(s.IsDirty);
            Assert.True(File.Exists(copy));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }
}
