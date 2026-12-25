using System.ComponentModel;
using System.Globalization;
using HassAmp.Classic;
using HassAmp.HomeAssistant;

namespace HassAmp;

internal sealed class JumpForm : PreferencesWindow
{
    private sealed record Track(int Number, MediaBrowseItem Song)
    {
        public string Caption { get; } = $"{Number}. {Song.Title}" + (Song.CanPlay ? "" : " [unavailable]");
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public MediaBrowseItem? SelectedTrack { get; private set; }

    public JumpForm(IReadOnlyList<MediaBrowseItem> songs, string? currentItemId)
        : base(370, 224)
    {
        Text = "Jump to File";
        var filter = new TextBox
        {
            Name = "Filter", AccessibleName = "Find a track", Bounds = Box(10, 30, 350, 20),
            MaxLength = 256, TabIndex = 0
        };
        var list = new ListBox
        {
            Name = "Tracks", AccessibleName = "Queue", Bounds = Box(10, 56, 350, 128),
            DisplayMember = nameof(Track.Caption), HorizontalScrollbar = true, TabIndex = 1
        };
        var status = new Label
        {
            Name = "Status", TextAlign = ContentAlignment.MiddleLeft, Bounds = Box(10, 191, 180, 23)
        };
        var jump = new Button { Name = "Jump", Text = "&Jump to file", Bounds = Box(197, 191, 84, 23), TabIndex = 2 };
        var cancel = new Button
        {
            Name = "Cancel", Text = "Cancel", Bounds = Box(287, 191, 73, 23),
            DialogResult = DialogResult.Cancel, TabIndex = 3
        };
        Controls.AddRange([filter, list, status, jump, cancel]);
        AcceptButton = jump;
        CancelButton = cancel;
        ActiveControl = filter;

        // Keep the queue position and identity, even if two rows have the same title.
        var tracks = songs.Select((song, i) => new Track(i + 1, song)).ToArray();
        var selected = currentItemId is null ? null : tracks.FirstOrDefault(t => t.Song.QueueItemId == currentItemId);
        Filter();
        filter.TextChanged += (_, _) => Filter();
        filter.KeyDown += (_, e) =>
        {
            int page = Math.Max(1, list.ClientSize.Height / list.ItemHeight);
            var step = e.KeyData switch
            {
                Keys.Up => -1, Keys.Down => 1, Keys.PageUp => -page, Keys.PageDown => page, _ => 0
            };
            if (step == 0 || list.Items.Count == 0) return;
            list.SelectedIndex = Math.Clamp(list.SelectedIndex + step, 0, list.Items.Count - 1);
            e.SuppressKeyPress = true;
        };
        list.SelectedIndexChanged += (_, _) => UpdateSelection();
        list.MouseDoubleClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left && list.IndexFromPoint(e.Location) >= 0) Jump();
        };
        jump.Click += (_, _) => Jump();

        void Filter()
        {
            var words = filter.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var compare = CultureInfo.CurrentCulture.CompareInfo;
            const CompareOptions options = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
            var matches = words.Length == 0 ? tracks : tracks.Where(t =>
                words.All(word => compare.IndexOf(t.Caption, word, options) >= 0)).ToArray();

            list.BeginUpdate();
            list.Items.Clear();
            list.Items.AddRange(matches);
            if (matches.Length > 0)
            {
                var index = selected == null ? -1 : Array.IndexOf(matches, selected);
                if (index < 0) index = Array.FindIndex(matches, t => t.Song.CanPlay);
                list.SelectedIndex = Math.Max(0, index);
                list.TopIndex = Math.Max(0, list.SelectedIndex - list.ClientSize.Height / list.ItemHeight / 2);
            }
            list.EndUpdate();
            UpdateSelection();
        }

        void UpdateSelection()
        {
            if (list.SelectedItem is Track row) selected = row;
            jump.Enabled = list.SelectedItem is Track { Song.CanPlay: true };
            status.Text = list.Items.Count switch
            {
                0 => tracks.Length == 0 ? "Queue is empty" : "No matching tracks",
                _ when !jump.Enabled => "Track unavailable",
                _ when list.Items.Count != tracks.Length => $"{list.Items.Count} of {tracks.Length} tracks",
                1 => "1 track",
                _ => $"{tracks.Length} tracks"
            };
        }

        void Jump()
        {
            if (list.SelectedItem is not Track { Song.CanPlay: true } track) return;
            SelectedTrack = track.Song;
            DialogResult = DialogResult.OK;
        }
    }
}
