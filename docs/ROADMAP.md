# Roadmap & status

_Last updated: 2026-12-06 (session close: five untested feature PRs, one open playback bug)_

### 2026-12-06 session close: five draft PRs, NONE tested in the app yet
`main` is at d68d1c4 (includes #30 export size estimate). Everything below compiles and core tests pass (343 on the
combined branch), but the owner said "test next time": **nothing has been run in the real app.** All PRs are drafts and
unmerged. A local-only branch `test/combined-2026-12-06` merges all five so they can be built and tested together
(do NOT push or merge it).

| PR | Branch | What |
|----|--------|------|
| #33 | `feature/freeze-overlay-and-intro-chapter` | Freeze dialog: Insert, or "Overlay on this clip" (picture holds, clip audio keeps playing; `TimelineOps.AddFreezeOverlay`). First chapter (M) auto-adds an "Intro" marker at 0:00; `YouTubeChapters` moves a drifted Intro to 0:00. (D49, D50) |
| #34 | `feature/easier-chapter-titles` | STACKED on #33 (targets its branch; retarget to main before deleting the parent). Double-click / F2 renames a chapter flag inline; right-click Rename / Edit all / Delete; Chapters... dialog is an editable list. |
| #35 | `feature/enter-newline-in-text` | Enter = new line in on-preview text; Ctrl+Enter, Esc or click-away finishes; Esc now keeps the text. (D51) |
| #36 | `feature/bin-show-in-explorer` | "Show in File Explorer" in the bin's right-click menu. |
| #37 | `feature/relink-moved-media` | Missing media found relative to the project file's folder on open; bin shows "Missing" + "Locate file..." (relinks the whole old folder); `MediaLibrary.AdoptCache` moves proxies. New `MediaRelink`, `TimelineOps.RelinkMedia`. (D52) |

Merge note: #36 and #37 both edit `MediaBinControl.cs` near "Remove from project" (menu items, fields). Trivial
conflict; keep both sides in whichever merges second.

**Test checklist for next session** (build `test/combined-2026-12-06`, or `main` after merges):
1. F mid-clip, choose Overlay: the picture holds while the voice carries on.
2. M after 0:00 in a project with no chapters: an Intro flag appears at 0:00.
3. Double-click or F2 on a chapter flag renames it inline; right-click menu works; the Chapters... dialog is editable.
4. Enter = new line in a text box; Ctrl+Enter / Esc finishes (text kept).
5. Show in File Explorer from the bin.
6. Rename a project folder, reopen the project: files are found. Locate file... relinks a whole folder.

**OPEN BUG, next priority** (branch to use: `fix/speed-playback-resync-loop`, not started): sped-up clips (e.g. 1.5x)
sound garbled in the PREVIEW only. Export is fine (ffmpeg `atempo`). Cause, from `%LOCALAPPDATA%\Flyweight\playback.log`:
`PlaybackEngine.KeepVideoInStep` (`src/Flyweight.App/Playback/PlaybackEngine.cs`, ~line 439) loops on "drift resync"
every 0.5 s. Each resync seek stalls VLC about 250 ms of real time, which at 1.5x is about 375 ms of footage. That
exceeds `VideoDriftLimit` (250 ms), which is measured in SOURCE time and ignores speed, so the next check resyncs again.
Proposed fix: measure the limit in real time (divide by speed); and if a resync happened within the last ~2 s and the
drift is small, move the clock to the video instead of seeking again. Add a regression check if the logic can be
extracted from the VLC-bound code.

**Next steps (in order):**
1. Owner tests the checklist above; fix findings on the relevant PR branch, then mark ready and merge (#33 before #34).
2. Fix the speed-playback resync loop (above).
3. Items from 2026-12-05 below still apply (export size / Cancel verification, partial-file decision).

### 2026-12-05: export size estimate + reliable Cancel (D47, D48), branch `feature/export-size-estimate`
Done (PR open, not yet verified in the UI):
- Export dialog shows a "File size" row: "About X GB (m:ss at N Mbit/s)", warns in orange if the target drive has
  less than 110% of the estimate free.
- Cancel / window X ask "Stop the export?" (Stop export / Keep exporting); stopping is immediate in the UI.
- Annotation PNG rendering no longer freezes the UI (progress "Rendering annotations... N%", cancellable).
- 334/334 tests passed (incl. ffmpeg integration). App builds.

**Open items for next session**
1. Owner to verify in the real app with a real project: size row updates on 1080p/4K switch; Cancel during
   "Rendering annotations"; Stop/Keep prompt; X mid-export closes after stopping; no leftover `.exporting.mp4`.
2. Owner has not chosen how cancelled-export partial files are handled. Today the `.exporting.mp4` is auto-deleted
   (a killed MP4 has no moov atom, so it won't play). Options: (1, recommended) keep auto-delete, but warn +
   "Show in Explorer" if the delete fails, and offer to clean stale `.exporting.mp4` files at the next export;
   (2) a "Delete partial file" checkbox in the stop prompt; (3) fragmented MP4 so partials play (touches rule 9,
   needs owner approval).
3. Older docs PR #29 (`docs/session-close-2026-11-28`, 2026-11-28 notes, adds D46) has merged into `main` (615270f);
   this branch has `main` merged in.

### 2026-11-28 session close: PR #25 merged (277f1a9), v0.4.0-preview released, #27 and #28 open
`main` is at 277f1a9. #27 and #28 are open for the owner to merge (verified to merge together without conflicts).
- **#25 "Polish timeline navigation, clip thumbnails and import" (merged):** thicker clip outlines; scrubbing
  auto-scrolls within 40 px of either timeline edge (works maximised) and so do clip/trim/marker/overlay/audio/annotation
  drags; the playhead line is grabbable anywhere below the ruler (clip trim handles win); Ctrl+Left/Right and
  PageUp/PageDown jump 10 s; Ctrl+wheel timeline zoom anchors on the playhead. Main-track clips show one thumbnail of
  their own first frame (`MediaLibrary.FrameThumbnailAsync` from the all-intra proxy, cached in the proxy dir `frames\`).
  Speed/mute/volume icon badges on clips (Segoe MDL2 glyphs) and a clip hover tooltip. Properties follows the playhead
  when one clip is selected (only when the playhead crosses into another clip: not gaps, not mid-drag). Split refused
  within `MinClipLength` (100 ms) now explains why; owner chose to KEEP the 100 ms floor. Importing into a project that
  already has clips goes to Media only (an empty project still fills the timeline). The export-done dialog has one
  "Show file and open YouTube Studio" button. New projects get their own folder `<Name>\<Name>.flyweight` with
  `Thumbnails\` and `Freeze frames\` (Core `ProjectFolders` + tests); YouTube thumbnails and freeze frames save there
  (D46). Import is a split button with "Find free sound effects..." (`SoundEffectsForm`: Pixabay, Freesound CC0 tip,
  YouTube Audio Library, Mixkit, Sonniss, ZapSplat; BBC excluded for its non-commercial licence; links only, no network code).
- **Release v0.4.0-preview** (tag at 277f1a9, Latest, not pre-release) with versioned and version-free Setup.exe and zip;
  the stable link was verified to redirect to 0.4.0. The packaged exe was smoke-tested from `artifacts\` (not the
  installer). **Owner's installed copy is still 0.3.1: owner to run the installer.**
- **GitHub ruleset "Main"** (id 28291104) on the default branch: no deletion, no force push, PR required (0 approvals),
  required checks "App build (Windows)" and "Core tests (Ubuntu + ffmpeg)", admin bypass "pull requests only". Direct
  pushes to `main` are rejected, so docs updates go via a PR too.
- **#27 `feature/sticky-tools` (open):** Arrow/Box/Text tools stay selected after drawing (V/Esc for Select); clicking an
  existing annotation with a drawing tool still selects/moves it; clicking away from a text box being typed finishes it;
  arrow keys nudge the selected annotation 1 px of 1080p output (Shift 10 px) via new `TimelineOps.NudgeAnnotation`
  (tests). Unexplained: one playhead jump to 0:20 during the first scripted burst of arrow presses; not reproduced in 113
  more presses.
- **#28 `fix/overlay-edge-and-preview-zoom` (open):** preview zoom-out (magnifier in the preview's top-right corner,
  Ctrl+scroll 40-100%) shows overlay outlines/grips outside the frame so big overlays can be resized; exported video
  defaults into the project folder for saved projects.
- **Unresolved: overlay "sliver".** Owner reports an overlaid image leaves a sliver of the video visible on the left even
  when bigger than the frame. NOT reproduced (red 1920x1080 image overlay at 120%, centred and with its left edge on the
  frame edge, covered edge-to-edge). Waiting on owner: preview or export? image or video, what size? cropped/zoomed? The
  crop/zoom path in `OverlayLanePlayer.Draw` (`Rectangle.Round` + `TileFlipXY`) is the likely suspect.

**Next steps (in order):**
1. Merge #27 and #28, then release 0.4.1-preview (`package-preview.ps1`, smoke-test the `artifacts\` exe, release with
   versioned + version-free assets).
2. Owner installs 0.4.x (installed is 0.3.1).
3. Investigate the overlay sliver once the owner's details arrive (see above).
4. Owner to check on screen what has not been seen yet: clip hover tooltip, New project dialog, export-done dialog.
5. Stability items: LibVLC shutdown race; long-form export command length; proxy robustness; `Project.Version` check
   (details in the 2026-11-27 list below, items 2-5).
6. Small follow-ups: a `Frames` folder for exported PNG stills; "Save as..." on an untitled project creating a project
   folder; single first-frame thumbnail for overlay clips; consider coalescing repeated nudge undo steps.

### 2026-11-27 session close: PRs #20-#23 merged to `main` (11bf22f)
All CI green. 327 core tests pass; build 0 warnings. Nothing open on `main`.
- **#20** vertical 9:16 canvas, timeline layout, crackle fix. **#21** delete vs ripple delete, gaps, link/unlink audio,
  drag-select, bin multi-select + lint.
- **Lint:** root `.editorconfig` encodes house style (compact initializers, case blocks, labels, `end_of_line=lf`);
  `dotnet format --verify-no-changes` passes. Collection expressions applied across the codebase; dead
  `ApplySeek(force)` param removed.
- **#22 data-loss fixes:** `ProjectSession.Preview` opens the edit itself (undo mid-drag no longer leaves un-undoable,
  non-dirty edits); `Execute` rolls back if the edit throws; crash recovery is offered BEFORE a double-clicked project
  loads (prompt names the file). Verified in the app with a planted stale lock.
- **#23 vertical fill (D45):** in vertical projects wide clips fill the 9:16 frame with a full-height slice
  (`Clip.FrameX`); drag empty picture to reframe (whole video shown, frame over it, outside dimmed); clip right-click
  "Fit whole picture (bars)" (`Clip.FitWhole`) keeps blur/black bars. `ClipLook.FrameFilter` is shared by export and
  Save frame; real-ffmpeg pixel test. Code-critic must-fixes in d3b8968. Verified in the app with a labelled test video.
- **Installed copy** updated 0.2.1 -> 0.3.1-preview so `.flyweight` file icons show the yellow fly (the installed exe
  is what the file association uses).
- **Whole-codebase code-critic review:** architecture 8, CLAUDE.md consistency 8, readability 7, tests 7,
  robustness 6, SOLID 5, long-timeline performance 5.

**Next steps (in order):**
1. ~~Release 0.4.0-preview~~ DONE 2026-11-28 (released; installing it is still the owner's step).
2. LibVLC shutdown race: thread-pool player calls can run after Dispose (`PlaybackEngine.cs` ~149-153,
   `OverlayLanePlayer` ~217, `AudioLanePlayer` ~133); act on callback flags on the UI thread and drain before dispose.
3. Long-form export: one `ffmpeg -i` per clip and per annotation PNG can hit the command-length limit (~a few hundred
   items, untested estimate) and decodes all at once; `OverlayRenderer.RenderAll` runs on the UI thread. Chunked
   export + concat; render off the UI thread (make `AnnotationRenderer`'s static `MeasureGraphics` thread-local first).
4. Proxy robustness: status can stick at Queued on exceptions before the try; duplicate imports race on
   `thumb.partial.jpg`; orphaned ffmpeg on exit (Job Object).
5. `Project.Version` not checked: older builds silently drop unknown fields on save; refuse or open read-only for newer
   versions.
6. Preview look at cuts may flicker for a few hundred ms (look taken from playhead clip while previous frame still
   shows); unconfirmed.
7. Vertical-fill nice-to-haves: draw annotations/overlays inside the reframe window while dragging; let cropped clips
   fill too (mask before Upright in the preview); decide whether Reset look resets `FrameX`/`FitWhole`; anamorphic
   (non-square SAR) sources not handled (inherited from D41).
8. Refactors: `MainForm` (1,694 lines; add `ProjectSession.Apply(edit, phase)` to replace 5 copied switch blocks),
   split `TimelineOps` into Clip/Overlay/Audio/AnnotationOps, `TimelineControl` drag gestures.
9. Housekeeping: worktree `flyweight-audio-only` (`feature/add-audio-only`) and `origin/feature/annotation-fades` still
   exist; check whether they are done.
10. Still open: one `drift resync` blip when resuming from pause (`playback.log`).

### 2026-11-26: delete vs ripple delete, gaps, link/unlink, drag-select, bin multi-select (D44)
Branch `feature/independent-delete-and-still-length` (PR #21, merged 2026-11-27). 316 core tests pass (incl. a
real-ffmpeg gap export pixel test); build 0 warnings. Owner has dev build 22:25 open.
- **Delete vs ripple delete:** Del leaves a gap on the main track, Shift+Del ripple deletes; toolbar Delete + Ripple
  delete. Gaps export as black + silence, play as black, Save frame gives black; trimmable, length in Properties.
- **Link / Unlink audio** per clip (right-click on clip and audio item); label "sound unlinked".
- **Drag-select (marquee)** on empty timeline space: clips, gaps, overlays, audio, annotations; Del/Shift+Del act on the
  whole selection in one undo step. Ruler still scrubs.
- **Backspace no longer deletes** (owner's clip vanished, probably a stray Backspace).
- **New-project prompts** (ConfirmDiscard / SaveProject) now name the current project and what happens next.
- **Media bin multi-select** (Ctrl/Shift+click): add, insert at playhead (I), before/after, overlay (O), remove; one undo step.
- **Drag a main clip past the end** of the timeline: leaves a gap behind, gap before the new spot, ghost preview.
- **Narrow items draggable:** trim handles capped at 1/4 of the item width (freeze frames zoomed out).
- **Timeline zoom lag fix:** only on-screen thumbnail tiles drawn; clip starts cached per paint.
- Also on the branch from earlier: still-image Length box (pushes all tracks), audio-item edge snapping
  (`AudioSnapTests`), squeezed annotation lanes, AudioLanePlayer changes.
- Claude verified in the dev build (posted-message scripts + screenshots): marquee select, Del on a mixed selection,
  Del closing a gap.

**Owner to test by hand:**
1. Shift+Del (ripple; tracks stay in sync) vs Del (gap).
2. Right-click Link / Unlink audio on a clip, and "Link back to its clip" on the audio item.
3. Play across a gap with music under it (black, music continues).
4. Media bin multi-select: Ctrl/Shift+click, then I, O, before/after, remove.
5. Drag a clip past the end of the timeline (ghost, gap left behind).
6. Drag freeze frames when zoomed out.
7. Zoom in/out on the project with many freeze frames: lag gone?
8. New project with unsaved changes: do the prompts read clearly?

**Next steps:**
1. Owner runs the checklist above; fix anything found.
2. ~~Merge the PR into `main`~~ done 2026-11-27 (#21).
3. ~~Merge PR #20~~ done 2026-11-27; 0.4.0-preview release is next (see 2026-11-27 entry).

### 2026-11-25 session close (b): annotation length, timeline layout, post-cut crackle (D42, D43), PR #20 open
Branch `feature/vertical-canvas` (PR #20 into `main`, **open, not merged**); sub-PR #19 merged into it (97e6571).
295 core tests pass, build 0 warnings / 0 errors. Dev build 18:43 is what the owner has open.
- **Annotation length (D42):** new annotations always get the full 3 s default; near a cut they continue onto the next
  clip as a linked run (before, they were clamped to the clip end). Default looks live in Core `CreateAnnotation`.
- **Timeline layout (D42):** annotation lanes on top (stacking upward), overlay tracks below, main video + audio pinned
  at the bottom. Scroll region with vertical scrollbar + Shift+wheel; panel auto-grows to half the window (never below
  the user's dragged height). Selecting an annotation in the preview reveals its bar.
- **Crackle after a cut (D43):** `PlaybackEngine._ignoreVlcTimeBelowMs` was only moved by Load, so a cut onto earlier
  footage of the same file ignored every VLC time and resynced every ~1 s. Seek-in-place and drift resync now move the
  floor and set a ceiling. Verified in `%LOCALAPPDATA%\Flyweight\playback.log` (no resyncs across the cut).
- code-critic review done; must-fix and most nice-to-have items addressed in 32893c2.

**Next steps:**
1. Owner checks build 18:43: a box drawn just before a cut stays yellow; a text box added with 5+ overlapping lanes
   opens its editor correctly. Then merge PR #20 into `main`.
2. After that, delete the merged branch `fix/annotation-length-and-lanes` (local + remote).
3. Investigate: one `drift resync` (possible small audio blip) when resuming from pause; pre-existing, seen in
   playback.log right after `play from`.
4. Idea only (owner said to ignore for now): no one-step way to add a video file's sound to the audio track. Workaround:
   Add as overlay (O), right-click the overlay, Separate audio, delete the overlay.
5. Code-critic nice-to-haves not done: replace `goto Scrub` in `TimelineControl.OnMouseDown` with a guard; the 2 px
   band between the ruler and the scroll region draws bars that can't be clicked.

### 2026-11-25: blurred bars behind portrait clips (D40), branch `feature/blur-fill`
Preview, export, Save frame and the YouTube thumbnail all fill the bars around non-16:9 clips with a dimmed blur of
the clip (new projects; toggle in the clip right-click menu). 271 core tests pass, incl. a real-ffmpeg pixel test.
Claude checked a dev-build screenshot against an ffmpeg render of the export filter; **owner still to try it in-app.**
Installed copy check: on 2026-11-25 `%LocalAppData%\Programs\Flyweight\Flyweight.exe` still reported 0.2.1 and there
was no Start-menu "Flyweight" entry (only "Flyweight (dev)"), so the 0.3.1 install may not have happened yet.
PR #18 merged (d29b47e).

### 2026-11-25: vertical 9:16 projects for Shorts (D41), branch `feature/vertical-canvas`
Owner approved: shape chosen at New project, changeable later from the preview right-click menu "Frame shape" (with a
warning if there are annotations/overlays; one undo step); YouTube thumbnail preset hidden in vertical projects.
Export sizes 1080×1920 / 1440×2560 / 2160×3840; bitrate by the short side; Shorts hint in Export when over 3:00.
280 core tests pass (incl. a real 1080×1920 export pixel test). Dev-build screenshot matches an ffmpeg render of the
export. **Owner still to try it in-app.**

**Next steps:**
1. Owner tries vertical in-app (dev build 07:20): New → Vertical 9:16; portrait fills, landscape gets blurred top/bottom
   bars; annotations/overlay; preview right-click → Frame shape (warning + Ctrl+Z); export + Save frame are tall. Then
   push `feature/vertical-canvas` and open the PR.
2. Owner's installed copy still reported 0.2.1 on 2026-11-25 (no Start-menu "Flyweight" entry, only "Flyweight (dev)"):
   re-run the installer from the stable link and verify the version.
3. Consider a release (0.4.0-preview) once vertical is merged: blur fill + vertical.
4. Housekeeping: add `.gitattributes` (git keeps warning LF→CRLF on many files). Stale branches cleaned up
   2026-11-25 (`feature/frame-export`, `feature/youtube-chapters` deleted; their features are in `main`).
5. **Annotation fade in / fade out**: kept on remote `feature/annotation-fades` (one unmerged commit `f206dd1`,
   2026-11-24, ~260 lines, never in `main`). Owner chose to keep it: rebase onto `main` (expect conflicts with
   D35–D41, e.g. AnnotationRenderer's short-side scale), finish, test in-app, PR.

## Where things stand

### 2026-11-24 session close: PRs #13-#16 merged to `main` (c5365d3); release 0.3.1-preview is Latest
**Merged today:** #13 overlay zoom/crop (D35, D36), #14 ui-polish (D37, D38: crop grips, collapsible Properties cards,
Media bin cards, tracks kept in sync on delete/trim, typed speed box, new icon, export-done dialog), #15 overlay speed +
Shift+S splits every track (D39), #16 coffee button without an amount. 262 core tests pass.
**Releases:** `v0.3.0-preview` (e168f3e; it reused the never-published 0.2.2 draft, so there is no 0.2.2) and
`v0.3.1-preview` (tag at c5365d3, **Latest**). Stable link:
`https://github.com/stephenbeale/flyweight/releases/latest/download/Flyweight-Setup.exe`.
**Owner verified in-app:** overlay crop grips (edges crop, corners resize, the picture stays still when zoomed), trim
keeps tracks in sync, typed speed, collapsible Properties groups, overlay speed, Shift+S. (This also settles the old
"in-place crop" question from 2026-11-23.)
**Smoke-tested by Claude:** the packaged 0.3.1 exe from `artifacts\` (demo project, overlay speed box, grips, export-done
dialog). The **installer itself was NOT run**: it shares its AppId with the owner's installed 0.2.1 in
`%LocalAppData%\Programs\Flyweight`. The owner's installed copy, desktop "Flyweight" shortcut and `.flyweight` file icons
are therefore still 0.2.1 (the old gloved icon) until they install 0.3.1.
**Icon cache gotcha:** the taskbar kept showing the old icon because Windows cached the "Flyweight (dev)" shortcut icon.
Both dev shortcuts were re-saved and `ie4uinit -show` was run; relaunch from the shortcut, or sign out and in if it persists.

**Next steps:**
1. Owner installs 0.3.1 from the stable link as the final installer check (it also switches the installed app and
   `.flyweight` file icons to the new fly).
2. Send the friends email (drafted in chat; it uses the stable link).
3. Next feature ideas: resize/crop grips for main clips in the preview; ~~speed changes keeping tracks in sync~~ ✅ (2026-11-25, also insert/freeze/paste); an option
   to turn track sync off; re-check the audio crackle (may already be fixed by the playback-timer work); add a
   `.gitattributes` for line endings (git keeps warning LF to CRLF).
4. Delete the stale local branches `feature/ui-polish` and `feature/overlay-zoom` (merged; `git branch -d`).
   Remote branches `feature/annotation-fades`, `feature/frame-export`, `feature/youtube-chapters` also still exist.

**Dev notes: driving and capturing the GUI without real input** (scripts in `tools/ui-testing/`):
- `printwin.ps1 -ProcessId <pid> -Out <png>`: PrintWindow capture of the app window; needs no focus.
- `postclick.ps1` (click or drag, window-relative pixel coords), `postkey.ps1` (key press / hover), `posttype.ps1`
  (click into a box and type): post window messages to the control under the point. They never move the real cursor or
  take focus. Limitation: posted messages cannot hold modifier keys, so Ctrl/Shift shortcuts (Shift+S, Ctrl+A) can't be
  exercised this way; test those by hand or via a unit test.
- A second instance shares `%LocalAppData%\Flyweight` (`recent.json`, `ui-state.json`, autosave). Back them up before a
  test run and restore them afterwards. Smoke-test the exe from `artifacts\`, never the installer.

### 2026-11-23: PR #12 merged to `main` (6bcfa79)
D34 overlay video tracks V2-V5 (Place / Size / Across / Down / Volume / Mute, exported and in Save frame), Separate audio,
Insert at playhead. Playback fixes after the owner's report ("laggy on play/pause with several videos"): one repaint per
timer tick, play/pause enforced every tick on overlay players, PlayerClock drift estimate, no re-seek on resume
(measured: playhead 6.00 s in 6.03 s, was 1.78 s in 4.04 s). This may also have fixed the old **audio crackle**: owner to
re-check. PR #13 (overlay zoom D35, crop for all videos D36, S splits the selected overlay/audio item) was verified by
the owner and merged on 2026-11-24.
Known limits: the main track sets the length; audio items have no speed (so Separate audio needs 1x); speed changes on
main clips do not yet keep overlay/audio tracks in sync.
Ideas still open: speed/brightness for overlays (speed done, D39); Properties labels truncated at some display scalings
(label column in `ClipPropertiesPanel` is a fixed 92 px; D37 made the side panels DPI-aware, so re-check).

### 2026-11-22 session close: PRs #5-#10 merged to `main` (e839f98)
**Shipped today:** #5 clip zoom + brightness/contrast (D25), proxy fixes (D26), Remove from project, named New project
(D27); #6 clip speed (D28), Quick Sync export + YouTube bitrate cap + safe overwrite + "Your video is ready" step (D29),
multi-select / Ctrl+A, typed slider values, recent projects, Save as, dark rounded UI (D30); #7 chapter markers (M; C still works),
YouTube details + `<video> - YouTube.txt` (D31), Ctrl+C / Ctrl+V clips, packaging script; #8 per-user Inno Setup
installer, single-file folder, only the first window owns the session lock/autosave (D32); #9 stable download link;
#10 Save frame as image (D33).
**Releases:** `v0.2.0-preview` (pre-release, zip) and `v0.2.1-preview` (Latest: Setup.exe + zip + version-free
`Flyweight-Setup.exe` / `Flyweight-win-x64.zip`). Stable link:
`https://github.com/stephenbeale/flyweight/releases/latest/download/Flyweight-Setup.exe`.
Save frame (PR #10) shipped in 0.3.0-preview.
**Owner verified in-app:** brightness (preview + export), file-clash export prompt, clip speed, Ctrl+A select-all,
Save frame matched the preview, the installer ran.

**Still open:**
1. **Audio crackle during playback:** undiagnosed; proxy audio verified clean. Debug builds write
   `%LocalAppData%\Flyweight\playback.log` (about 40 KB of real playback captured). Next step: read it.
2. **Not yet verified by the owner in-app:** chapter markers (M), YouTube details / `.txt`, Ctrl+C / Ctrl+V, typed
   slider values, the lag-when-maximised fix, zoom.
3. ~~Release 0.2.2 to ship Save frame~~ done: shipped as 0.3.0-preview and 0.3.1-preview (2026-11-24). To release again:
   `pwsh packaging\package-preview.ps1 -Version X.Y.Z-preview`, publish as a normal (non-pre) release with BOTH
   versioned and version-free assets (`Flyweight-Setup.exe`, `Flyweight-win-x64.zip`) so the stable link updates.
4. **Ideas queued:** dark themed dialogs (Export, New project, Freeze, Chapters); delete the remote branches
   `feature/youtube-chapters` and `feature/frame-export` (now in `main`); ~~default video exports / freeze frames next to the
   footage~~ ✅ (2026-11-23); ~~long filter graphs hitting the Windows command-line limit~~ ✅ (2026-11-23).
**Testing tip:** a second instance shares `%LocalAppData%\Flyweight`; test installs into a scratch `/DIR` and avoid
launching while the owner's instance is open.

**v0.1 MVP: smoke-tested on Windows and merged to `main` (PR #3, `da4cf87`). The owner has exported a real video.**
`feature/audio` (clip volume/mute D22, audio track D23, real-time playback clock D24) is merged to `main` via PR.
**Next session: start a new branch and FIRST finish the audio-track tests below** (session ended 2026-11-20 mid-test),
then ducking/fades or clip speed.

### Audio track: owner testing status (2026-11-20, build 21:21)
Passed:
- Import MP3; waveform; drag; trim; stays put when video is trimmed.
- Music plays straight through cuts (after the D24 clock fix).
- Shift+M / Ctrl+M mute (M is now chapter marker: see the shortcut note in DECISIONS); volume per clip and per item; 150% boost; normal playback sound (after the D23 DirectSound fix).
- Waveform-only look with a hover tooltip.

Still to test (test files are in `C:\Users\sjbeale\Music\Flyweight test audio\`):
1. Overlap: import `test-beeps-mono.wav` inside the music. It should go on a second row, both should play, and the
   beeps should be as loud as the music (mono at full level). Last time the owner "couldn't open the file" from the
   hidden temp folder, so it was copied to Music; if it still fails, it's an import bug.
2. Right-click menu: Move to playhead, Jump to its start, Mute (ticked), Remove.
3. Del removes the item; the file stays in the bin.
4. Bin double-click on audio puts it on the audio track at the playhead.
5. Undo/redo of a drag, trim, volume, mute and delete (one step each).
6. Save and reopen keeps the items, trims, volumes and mute.
7. Export: music starts at the same moment and loudness as the preview; muted items are silent; music stops at
   the video's end.

| Area | State |
|---|---|
| Core model, timeline ops, undo/redo, save/load | ✅ Done, unit-tested (97 core tests incl. real-ffmpeg integration tests) |
| Probe, proxy generation + cache, thumbnails | ✅ Done, integration-tested with real ffmpeg |
| Export (concat, trim, fit/pad 16:9, audio, timed overlays) | ✅ Done, integration-tested down to output pixels; real export verified by the owner |
| WinForms UI (preview, timeline, bin, style panel, export dialog) | ✅ Runs on Windows; smoke-tested |
| LibVLC playback engine | ✅ Runs on Windows; smoke-tested (polish still possible, see Known risks) |
| CI (GitHub Actions: Ubuntu tests + ffmpeg, Windows app build) | ✅ Done (`.github/workflows/ci.yml`) |
| Output size chosen at New project (`Project.OutputResolution`) | ✅ Done; export dialog defaults to it |

## Open questions for next session

**Agreed order (unchanged):** first fix any bugs the owner hits during the real editing session, then
`feature/audio` (clip volume/mute, narration + music track, ducking), then clip speed. Reverse is parked.
Royalty-free media search is parked. Details under "v0.2 candidates" below.

### 1. Sharing with friends (undecided)
Not shareable yet:
- No release build.
- ffmpeg isn't bundled (the owner's PC has it via Chocolatey).
- The exe is unsigned, so friends hit SmartScreen and must choose "Run anyway".
- Only tested on the owner's PC.

Plan: a "v0.1 preview" zip on a GitHub Release:
- Self-contained win-x64 publish (.NET + LibVLC included).
- Bundled ffmpeg/ffprobe, with their licence notices (LGPL/GPL obligations).
- A short README.
- A feedback route (GitHub Issues).

Options offered for timing:
1. After the owner's own real-editing session and fixes (recommended).
2. First thing next session, before audio.
3. Later, as v0.2 after audio + speed.

### 2. App name (undecided, deferred to next time)
The owner thinks "Flyweight" is too common. It is also the name of a well-known software design pattern, which
hurts search. They want something that says lean / light / fast / nimble.
- **Rejected so far:** Kestrel and Dart (already taken), Cutman (gendered), Jab and Bantam (fun but not relevant to
  editing), Featherweight (likely crowded).
- **Current shortlist:** Whittle (shave long footage down; favourite), Nib (pen point: light + annotations),
  Featherframe (light + video frame).
- **Other ideas:** Pare, Kerf, Quill (likely taken: Quill.js), Callout, Markcut.
- **Next step:** check availability (existing apps, domains, trademarks, Microsoft Store) for the shortlist before
  choosing.
- Renaming is easiest before sharing with friends; it could ship with the preview zip.
- The icon is a boxing glove in a film frame (D16). It may need revisiting if the name drops the boxing theme.
- **Owner's logo idea for Whittle:** a flaming jet engine (Sir Frank Whittle invented the jet engine), so the name
  reads as both "whittle footage down" and "jet-fast". Possible twist: a film frame in the intake. Check the name
  isn't tied up by companies/trademarks using the surname before committing.

## Next steps (in order)

0. ~~Add GitHub Actions CI~~ ✅ (D14). CI sets `FLYWEIGHT_REQUIRE_FFMPEG=1` so integration tests fail rather than skip.
1. ~~Output size chosen at project creation~~ ✅ (D15). Old project files load as 1080p.
2. ~~First run on Windows~~ ✅ Smoke test complete (2026-11-19), checklist below.
3. **Playback polish.** Smooth playhead, clip-boundary transitions, scrubbing feel (`PlaybackEngine`).
   Since D24 the playhead runs on a real-time clock and the video catches up after each cut by skipping a few
   frames. Truly seamless cuts would need the next clip preloaded in a second player.
4. **Layout/DPI polish.** Splitter sizes, dark theme consistency (ToolStrip, PropertyGrid), high-DPI scaling.
5. **Success test:** 10 real phone clips (incl. 4K HEVC + a portrait clip), add 5 annotations, export a ~2 min
   1080p video in under 15 min total, with the export matching the preview exactly. No freezes, no crashes.

### Smoke-test checklist (first Windows run)
- [x] App launches; LibVLC initialises (no missing native DLL errors)
- [x] Import 2–3 clips (drag-drop and Import…); bin shows "Optimising n%" then thumbnails
- [x] Preview shows frames; Space plays across clip boundaries with audio; ←/→ step frames
- [x] Timeline: click/drag to scrub, drag to reorder, drag edges to trim, S splits, Del deletes
  (edge trim ripples: later clips close the gap. Owner is fine with that for now.)
- [x] Draw arrow / box / text; move and resize; edit text inline; change style in Properties
  (follow-ups done: opacity shown as % with slider, picking a fill colour ticks Filled, resize cursor on handles)
- [x] Drag an annotation bar to retime; trim its clip and confirm the annotation stays on the footage
  (now also: runs across cuts as one linked bar, D21)
- [x] Undo/redo everything above
- [x] Save, close, reopen (proxies come from cache instantly)
- [x] Kill the process mid-edit and relaunch: recovery prompt restores work
- [x] New project: output-size dialog appears
- [x] Export progress bar moves and Cancel stops cleanly (no half-written file)
- **Smoke test complete (2026-11-19).** Next: `feature/audio`, then clip speed (see v0.2 "NEXT").
- [x] Export 1080p: output plays, and annotations match the preview (owner, 2026-11-19, build 20:46)
- [ ] Chapters (D31): C adds a named marker flag; drag, double-click and Del work; Ctrl+Shift+C pastes "0:00 Intro…";
      export writes "<name> - YouTube.txt" (title, description + chapters, tags) beside the MP4

### First Windows run: historical note (2026-11-19, PR #3 `fix/first-windows-run`, merged as `da4cf87`)
- The first Windows run and full smoke test were done on 2026-11-19 and the fixes merged to `main`. CI was green
  (App build (Windows) + Core tests). The remote `fix/first-windows-run` branch has not been deleted.
- Biggest finds: `Flyweight.App` was missing from `Flyweight.sln`, so builds and CI never built the app and the exe
  was stale (fixed, D20). Images imported as 0-length videos (fixed via `SourceMedia.IsStill`, D17).
- Features/fixes from that day: custom style panel replacing the PropertyGrid (D18); thumbnails first in their own
  queue + preview stand-in while optimising (D19); old image entries auto-upgraded on load (D17); insert before/after
  from the timeline and bin right-click menus; linked annotations across cuts shown as one bar with fixed-length
  moves (D21); freeze frame (F key / toolbar) that can copy on-screen annotations (tickbox, default on); hover summary
  on annotation bars; prev/next clip buttons and Up/Down; timeline follows the playhead; no re-seek on annotation
  edits (lag fix); shortcuts suppressed only while typing; stills decoded at 1 fps on export; debug build time in the
  window title; timecode label auto-sizes.
- Freeze-frame PNGs live in `%LocalAppData%\Flyweight\frames`, not next to the project file (D17).
- **Process note:** the Bash tool on this machine collapses `\\` to `\` (so `\n`/`\f` become control characters), which
  corrupted a C# string and doc paths once. Write/edit files only with the Write/Edit tools, write commit messages to a
  file and use `git commit -F`, and check docs for stray control characters afterwards.
- **Dev notes:**
  - Start menu and desktop shortcuts "Flyweight (dev)" point at `src\Flyweight.App\bin\Debug\net8.0-windows\Flyweight.exe`,
    i.e. always the latest dev build. **Close the app before rebuilding Debug.**
  - To launch from a Claude session, start the GUI outside the tool sandbox (`Start-Process` on that exe).
  - Repo `nuget.config` pins nuget.org because the machine-wide config has a private feed (wf-lmx) that 401s.
  - Export speed options not applied yet (hwaccel auto for decode; x264 preset fast): only if the owner reports slow exports.
  - The owner will do real editing with the app next; note any bugs or friction and feed them back.

## Known risks / likely first bugs
- `PlaybackEngine`: VLC `Time` granularity, the pause-on-first-frame trick, `:start-time` on load, and Ended-state handling.
- GDI+ text metrics may differ slightly between preview size and 4K export (same code, different hinting).
- Long timelines with many annotations → very long `-filter_complex` (Windows command line limit ~32k chars).
  Fix: write the graph to a file (`-filter_complex_script`, or `-/filter_complex` on ffmpeg 7.1+).
- Thumbnails/bitmaps: watch for GDI handle leaks over long sessions.

## v0.2 candidates (owner to prioritise)
- ~~Annotation fade in/out~~ ✅ (2026-11-24, merged 2026-11-25)
- Blur/redact box; numbered callouts; freehand pen
- ~~**Chapter markers** → YouTube description timestamps~~ ✅ (D20): M to add, Ctrl+Shift+C to copy, .txt beside exports
- ~~Thumbnail export (current frame + annotations at 1280×720)~~ ✅ YouTube thumbnail preset (2026-11-24)
- **NEXT after the smoke test (owner's order, 2026-11-19):**
  1. `feature/audio`:
     - ✅ Clip volume/mute (0–200%): Properties panel slider + tickbox, M key, clip right-click menu (D22).
     - ✅ Audio track (D23): import MP3/WAV/M4A/AAC/FLAC/OGG/Opus/WMA. Each item is placed at the playhead at a
       fixed timeline time; drag to move, drag ends to trim; per-item volume/mute. Overlapping items stack into
       rows. Mixed over the clip audio in preview and export. Final owner tests are still pending (see top).
       Possible later: a per-item "Lock to video" so narration follows its clip (the owner chose fixed time first).
     - Optional ducking of clip audio under narration; audio fades. Mic recording later.
  - Idea: "Export selection" (export only the selected clips) for quick checks.
  2. Clip speed (e.g. 0.25×–4×; setpts/atempo; timeline/annotation maths must respect speed).
  3. Reverse: parked (ffmpeg `reverse` buffers the whole clip; would be short clips only).
- Audio fades
- ~~Blurred-background fill for portrait clips~~ ✅ (D40, `feature/blur-fill`, 2026-11-25): project-level, new projects
  default to blur, old ones keep black bars; toggle in the clip right-click menu.
- ~~YouTube thumbnail preset~~ ✅ (2026-11-24): right-click preview → 1280×720 JPG under 2 MB
- Title cards
- Captions (.srt) export
- **Royalty-free media search** (owner request, 2026-11-19, parked until after the smoke test): an in-app "Find
  media" panel searching Pexels/Pixabay (photos, video, Pixabay music) and Freesound (sound effects); preview,
  then Add downloads into the project + bin. Keep credit details per item (author, source, licence, URL) and a
  "Copy credits" button for the YouTube description. Needs free API keys (entered once in settings). Audio depends
  on the background-music track above.

## Later (v0.3+)
- Preview quality setting (540p / 720p proxies)
- Opt-in "save disk space" mode: keep an output-size copy instead of 4K originals (D15)
- Export from a high-quality mid-size copy if export speed becomes a pain point (D15)
- Zoom/crop (Ken Burns, zoom into a screen region) that uses 4K headroom
- Cross-project media library / proxy-cache manager → SQLite + Dapper (DECISIONS D13)

## Explicitly not planned (for now)
Real-time GPU effects · AI features · transitions library (vertical 9:16 is now supported, D41)

## Platform & distribution (owner asked 2026-11-24)

**Portable / no-admin use: already supported.** Every release ships `Flyweight-win-x64.zip` (self-contained: .NET,
LibVLC and ffmpeg inside): unzip anywhere and run, no install, no admin. The Inno Setup installer is per-user, so it
shouldn't need admin either. The README now links the zip. Remaining gap: some managed PCs block *any* unsigned exe
(AppLocker / Smart App Control). Only **code signing** fixes that (paid certificate, or Azure Trusted Signing);
it also removes the "Windows protected your PC" warning. Cost/benefit to decide later.

**Linux (Ubuntu / Mint): later, as a UI port.** `Flyweight.Core` is already cross-platform (CI runs all tests on
Ubuntu). What's Windows-only: the WinForms UI and System.Drawing (GDI+) in the annotation renderer and preview.
Plan, in an order that's useful even before Linux ships:
1. Move `AnnotationRenderer` / `FrameRenderer` / preview drawing from System.Drawing to **SkiaSharp** (works on
   Windows and Linux). WinForms stays; the user sees no change. Lets the renderer be unit-tested on Linux CI too.
2. New **Avalonia** UI project (cross-platform, close to WPF) that reuses Core + the Skia renderer: preview canvas,
   timeline, media bin, properties, dialogs. LibVLCSharp and ffmpeg both work on Linux.
3. Package for Linux: AppImage (portable, no root) and/or a .deb; ffmpeg from the distro or bundled.
4. Decide whether WinForms is retired (one UI for both) or kept for Windows.
Rough size: several weeks of evenings, mostly step 2. Don't start until the Windows version is settled.

