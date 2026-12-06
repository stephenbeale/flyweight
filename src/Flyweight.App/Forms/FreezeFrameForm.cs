using Flyweight.Core.Editing;
using Flyweight.Core.Model;

namespace Flyweight.App.Forms;

/// <summary>"Freeze this frame": how long to hold it, and whether the sound stops too (insert) or carries on (overlay).</summary>
public sealed class FreezeFrameForm : Form
{
    readonly NumericUpDown _seconds = new()
    {
        Minimum = 0.5m,
        Maximum = (decimal)SourceMedia.StillMaxDuration.TotalSeconds,
        DecimalPlaces = 1,
        Increment = 0.5m,
        Value = (decimal)TimelineOps.DefaultFreezeLength.TotalSeconds,
        Width = 80,
    };

    readonly CheckBox _copyAnnotations = new()
    {
        Text = "Include the arrows, boxes and text on screen (for the whole hold)", Checked = true, AutoSize = true,
    };

    readonly RadioButton _insert = new()
    {
        Text = "Insert: pause the video and the sound, then carry on", AutoSize = true,
    };

    readonly RadioButton _overlay = new()
    {
        Text = "Overlay on this clip: the picture holds, the sound keeps playing", AutoSize = true,
    };

    /// <summary>The last choice, so someone who always keeps their voice-over isn't asked to switch every time.</summary>
    static bool s_lastWasOverlay;

    public TimeSpan Length => TimeSpan.FromSeconds((double)_seconds.Value);
    public bool CopyAnnotations => _copyAnnotations.Checked && !AsOverlay;
    public bool AsOverlay => _overlay.Checked;

    public FreezeFrameForm()
    {
        Text = "Freeze frame";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(14);

        var hint = new Label { AutoSize = true, ForeColor = Color.DimGray, MaximumSize = new Size(440, 0) };
        void Sync()
        {
            _copyAnnotations.Enabled = !AsOverlay;
            hint.Text = AsOverlay
                ? "The frame goes on an overlay track over the clip, so your voice-over carries on and nothing moves. " +
                  "The arrows, boxes and text keep playing on top as normal."
                : "Holds the frame at the playhead, then the clip carries on. Everything after it moves along to make room.";
        }
        (s_lastWasOverlay ? _overlay : _insert).Checked = true;
        _insert.CheckedChanged += (_, _) => Sync();
        Sync();
        var ok = new Button { Text = "Freeze", AutoSize = true, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };

        var layout = new TableLayoutPanel { ColumnCount = 3, AutoSize = true, Dock = DockStyle.Fill };
        layout.Controls.Add(new Label { Text = "Hold for", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        layout.Controls.Add(_seconds, 1, 0);
        layout.Controls.Add(new Label { Text = "seconds", AutoSize = true, Anchor = AnchorStyles.Left }, 2, 0);
        var mode = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, Margin = new Padding(0, 8, 0, 4) };
        mode.Controls.AddRange([_insert, _overlay]);
        layout.Controls.Add(mode, 0, 1);
        layout.SetColumnSpan(mode, 3);
        layout.Controls.Add(_copyAnnotations, 0, 2);
        layout.SetColumnSpan(_copyAnnotations, 3);
        layout.Controls.Add(hint, 0, 3);
        layout.SetColumnSpan(hint, 3);
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill };
        buttons.Controls.AddRange([cancel, ok]);
        layout.Controls.Add(buttons, 0, 4);
        layout.SetColumnSpan(buttons, 3);
        Controls.Add(layout);

        AcceptButton = ok;
        CancelButton = cancel;
        FormClosed += (_, _) => { if (DialogResult == DialogResult.OK) s_lastWasOverlay = AsOverlay; };
        Shown += (_, _) => { _seconds.Select(); _seconds.Select(0, _seconds.Text.Length); };
    }
}
