using Flyweight.Core.Editing;
using Flyweight.Core.Export;
using Flyweight.Core.Model;

namespace Flyweight.App.Forms;

/// <summary>
/// The YouTube chapter list built from the markers. Every title can be edited right here, one box per chapter
/// (Enter moves to the next), and the paste-ready text below updates as you go. YouTube's rules are checked, and
/// the list can be copied to the clipboard or saved as a .txt next to the project.
/// </summary>
public sealed class ChaptersForm : Form
{
    readonly Func<Project> _project;
    readonly Action<Guid, string> _rename;
    readonly Action<string> _addIntro;
    readonly string _defaultTxt;
    ChapterList _chapters;

    readonly TableLayoutPanel _rows = new() { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Top };
    readonly Panel _rowsScroll = new() { Width = 460, Height = 220, AutoScroll = true, BorderStyle = BorderStyle.FixedSingle };
    readonly TextBox _text = new()
    {
        Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Width = 460, Height = 110,
        Font = new Font("Consolas", 10f), BackColor = SystemColors.Control,
    };
    readonly Label _check = new() { AutoSize = true, MaximumSize = new Size(460, 0) };
    readonly Label _status = new() { AutoSize = true, ForeColor = Color.DimGray };
    readonly Button _copy = new() { Text = "Copy to clipboard", AutoSize = true };
    readonly Button _save = new() { Text = "Save .txt…", AutoSize = true };

    /// <param name="project">The live project (it is replaced on every edit, so read it fresh).</param>
    /// <param name="rename">Rename a marker (one undo step).</param>
    /// <param name="addIntro">Give the automatic 0:00 chapter a title: adds a real marker there with that title.</param>
    public ChaptersForm(Func<Project> project, string? projectFilePath, Action<Guid, string> rename, Action<string> addIntro)
    {
        _project = project;
        _rename = rename;
        _addIntro = addIntro;
        _defaultTxt = YouTubeChapters.DefaultTextPath(projectFilePath);
        _chapters = YouTubeChapters.Build(project());

        Text = "YouTube chapters";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(14);

        var intro = new Label
        {
            AutoSize = true, MaximumSize = new Size(460, 0),
            Text = "Click a title to change it (Enter moves to the next). Then copy the list into your YouTube description.",
        };
        _rows.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _rowsScroll.Controls.Add(_rows);

        var close = new Button { Text = "Close", AutoSize = true, DialogResult = DialogResult.Cancel };
        _copy.Click += (_, _) => { Clipboard.SetText(_chapters.Text); _status.Text = "Copied. Paste it into your YouTube description."; };
        _save.Click += (_, _) => SaveTxt();
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill };
        buttons.Controls.AddRange([close, _save, _copy]);

        var layout = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Dock = DockStyle.Fill };
        var pasteLabel = new Label { AutoSize = true, Text = "For your YouTube description:", Margin = new Padding(3, 10, 3, 2) };
        foreach (var c in new Control[] { intro, _rowsScroll, pasteLabel, _text, _check, _status, buttons }) layout.Controls.Add(c);
        Controls.Add(layout);
        CancelButton = close; // no AcceptButton: Enter in a title box moves to the next one

        BuildRows();
        UpdateList();
        Shown += (_, _) => { if (_rows.Controls.OfType<TextBox>().FirstOrDefault() is { } first) { first.Focus(); first.SelectAll(); } };
    }

    /// <summary>One row per chapter: its time, and its title in a box. Includes the automatic 0:00 one if there's no marker there.</summary>
    void BuildRows()
    {
        _rows.SuspendLayout();
        foreach (Control c in _rows.Controls) c.Dispose();
        _rows.Controls.Clear();
        _rows.RowStyles.Clear();

        var p = _project();
        var markers = MarkerOps.Visible(p);
        bool hours = TimelineOps.TotalDuration(p) >= TimeSpan.FromHours(1);
        if (markers.Count == 0)
        {
            var none = new Label { AutoSize = true, ForeColor = Color.DimGray, Margin = new Padding(6), Text = "No chapters yet. Press M on the timeline at each new section." };
            _rows.Controls.Add(none, 0, 0);
            _rows.SetColumnSpan(none, 2);
        }
        else
        {
            if (!MarkerOps.HasStartMarker(p) && !string.Equals(markers[0].Marker.Title, MarkerOps.IntroTitle, StringComparison.OrdinalIgnoreCase))
                AddRow(YouTubeChapters.Format(TimeSpan.Zero, hours), MarkerOps.IntroTitle, null, "Added automatically: YouTube chapters must start at 0:00");
            foreach (var (m, t) in markers)
                AddRow(YouTubeChapters.Format(TimeSpan.FromSeconds(Math.Floor(t.TotalSeconds)), hours), m.Title, m.Id, null);
        }
        _rows.ResumeLayout();
    }

    void AddRow(string time, string title, Guid? markerId, string? tip)
    {
        var timeLabel = new Label
        {
            Text = time, AutoSize = true, Anchor = AnchorStyles.Left, Font = new Font("Consolas", 10f),
            ForeColor = Color.DimGray, Margin = new Padding(6, 6, 8, 6),
        };
        var box = new TextBox { Text = title, Dock = DockStyle.Fill, Margin = new Padding(3, 4, 6, 4), Tag = markerId };
        if (tip is not null) new ToolTip().SetToolTip(box, tip);
        box.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            SelectNextControl(box, forward: true, tabStopOnly: true, nested: true, wrap: false); // Leave commits it
        };
        box.Leave += (_, _) => Commit(box);
        int row = _rows.RowCount++;
        _rows.Controls.Add(timeLabel, 0, row);
        _rows.Controls.Add(box, 1, row);
    }

    void Commit(TextBox box)
    {
        var markerId = box.Tag as Guid?; // null = the automatic 0:00 chapter (until it's given a title)
        var title = box.Text.Trim();
        if (title.Length == 0) { box.Text = markerId is { } id0 && _project().FindMarker(id0) is { } m0 ? m0.Title : MarkerOps.IntroTitle; return; }
        if (markerId is { } id)
        {
            if (_project().FindMarker(id) is not { } m || m.Title == title) return;
            _rename(id, title);
            UpdateList();
        }
        else if (title != MarkerOps.IntroTitle)
        {
            _addIntro(title); // the automatic 0:00 chapter becomes a real marker with this title
            box.Tag = MarkerOps.Visible(_project()).FirstOrDefault().Marker?.Id;
            UpdateList();
        }
    }

    void UpdateList()
    {
        _chapters = YouTubeChapters.Build(_project());
        _text.Text = _chapters.Text;
        _copy.Enabled = _save.Enabled = _chapters.Text.Length > 0;
        if (_chapters.Chapters.Count == 0) { _check.Text = ""; return; }
        if (_chapters.YouTubeWillShowChapters)
        {
            _check.Text = "✔ Meets YouTube's chapter rules.";
            _check.ForeColor = Color.ForestGreen;
        }
        else
        {
            _check.Text = "⚠ YouTube won't show these as chapters yet:\n• " + string.Join("\n• ", _chapters.Warnings);
            _check.ForeColor = Color.DarkOrange;
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Closing with Esc or the X while a box still has focus: keep what was typed (Leave doesn't fire then).
        if (ActiveControl is TextBox { Parent: var parent } box && parent == _rows) Commit(box);
        base.OnFormClosing(e);
    }

    void SaveTxt()
    {
        using var dlg = new SaveFileDialog
        {
            Filter = "Text file|*.txt",
            InitialDirectory = Path.GetDirectoryName(_defaultTxt),
            FileName = Path.GetFileName(_defaultTxt),
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            File.WriteAllText(dlg.FileName, _chapters.Text + Environment.NewLine);
            _status.Text = $"Saved {Path.GetFileName(dlg.FileName)}.";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Couldn't save", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
