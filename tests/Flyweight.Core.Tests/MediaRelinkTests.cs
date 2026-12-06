using Flyweight.Core.Editing;
using Flyweight.Core.Media;
using Flyweight.Core.Model;

namespace Flyweight.Core.Tests;

public class MediaRelinkTests
{
    static Func<string, bool> Disk(params string[] files)
    {
        var set = files.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return set.Contains;
    }

    // ---------------- Found again near the project (folder renamed or moved) ----------------

    [Fact]
    public void Footage_in_a_renamed_project_folder_is_found()
    {
        var disk = Disk(@"D:\Videos\Washer review\Footage\a.mp4");
        Assert.Equal(@"D:\Videos\Washer review\Footage\a.mp4",
            MediaRelink.FindNear(@"D:\Videos\Washer\Footage\a.mp4", @"D:\Videos\Washer review", disk));
    }

    [Fact]
    public void Footage_beside_the_project_file_is_found_after_a_move_to_another_drive()
    {
        var disk = Disk(@"E:\Archive\Washer\a.mp4");
        Assert.Equal(@"E:\Archive\Washer\a.mp4", MediaRelink.FindNear(@"D:\Videos\Washer\a.mp4", @"E:\Archive\Washer", disk));
    }

    [Fact]
    public void The_most_specific_match_wins()
    {
        // Two a.mp4s: the one in the same subfolder as before is the right one.
        var disk = Disk(@"D:\New\a.mp4", @"D:\New\Footage\a.mp4");
        Assert.Equal(@"D:\New\Footage\a.mp4", MediaRelink.FindNear(@"D:\Old\Footage\a.mp4", @"D:\New", disk));
    }

    [Fact]
    public void Nothing_matching_gives_null()
    {
        Assert.Null(MediaRelink.FindNear(@"D:\Old\Footage\a.mp4", @"D:\New", Disk(@"D:\New\b.mp4")));
    }

    // ---------------- One file located by hand → the folder change for the rest ----------------

    [Fact]
    public void Folder_change_drops_the_shared_tail()
    {
        var change = MediaRelink.FolderChange(@"D:\Videos\Washer\Footage\a.mp4", @"E:\Archive\Washer 2\Footage\a.mp4");
        Assert.Equal((@"D:\Videos\Washer", @"E:\Archive\Washer 2"), change);
        Assert.Equal(@"E:\Archive\Washer 2\Footage\b.mp4", MediaRelink.Apply(change!.Value, @"D:\Videos\Washer\Footage\b.mp4"));
        Assert.Equal(@"E:\Archive\Washer 2\Music\song.mp3", MediaRelink.Apply(change.Value, @"D:\Videos\Washer\Music\song.mp3"));
    }

    [Fact]
    public void Files_outside_the_old_folder_are_left_alone()
    {
        var change = (@"D:\Videos\Washer", @"E:\Washer");
        Assert.Null(MediaRelink.Apply(change, @"D:\Videos\Other\a.mp4"));
        Assert.Null(MediaRelink.Apply(change, @"D:\Videos\Washer2\a.mp4")); // a prefix of the name isn't the folder
    }

    [Fact]
    public void A_renamed_file_maps_its_folder()
    {
        Assert.Equal((@"D:\Old", @"D:\New"), MediaRelink.FolderChange(@"D:\Old\take1.mp4", @"D:\New\final.mp4"));
    }

    [Fact]
    public void Whole_drive_letter_change_maps_the_roots()
    {
        var change = MediaRelink.FolderChange(@"D:\Videos\a.mp4", @"F:\Videos\a.mp4");
        Assert.Equal((@"D:\", @"F:\"), change);
        Assert.Equal(@"F:\Music\b.mp3", MediaRelink.Apply(change!.Value, @"D:\Music\b.mp3"));
    }

    // ---------------- The edit itself ----------------

    [Fact]
    public void Relink_updates_paths_and_clips_keep_their_media()
    {
        var p = new Project();
        var a = new SourceMedia { OriginalPath = @"D:\Old\a.mp4", Duration = TimeSpan.FromSeconds(10), Fps = 30 };
        var b = new SourceMedia { OriginalPath = @"D:\Old\b.mp4", Duration = TimeSpan.FromSeconds(10), Fps = 30 };
        p.Media.AddRange([a, b]);
        var clip = TimelineOps.Append(p, a);

        int n = TimelineOps.RelinkMedia(p, new Dictionary<Guid, string> { [a.Id] = @"D:\New\a.mp4", [Guid.NewGuid()] = @"X:\nope.mp4" });

        Assert.Equal(1, n);
        Assert.Equal(@"D:\New\a.mp4", a.OriginalPath);
        Assert.Equal(@"D:\Old\b.mp4", b.OriginalPath);
        Assert.Equal(a.Id, p.Timeline.Single().SourceId);
        Assert.Equal(clip.Id, p.Timeline.Single().Id);
    }
}
