namespace HassAmp.Classic;

internal sealed class ClassicMenu : ContextMenuStrip
{
    private readonly Font _font;

    public ClassicMenu(int zoom)
    {
        Text = "HassAmp Menu";
        _font = new Font("Tahoma", Math.Max(12, 8 * zoom), FontStyle.Regular, GraphicsUnit.Pixel);
        Font = _font;
        BackColor = Color.FromArgb(212, 208, 200);
        ForeColor = Color.Black;
        ShowImageMargin = false;
        ShowCheckMargin = true;
        DropShadowEnabled = false;
        Renderer = new ClassicRenderer();
        Closed += (_, _) => BeginInvoke(Dispose);
    }

    public void Add(string title, Action action, bool selected = false, bool enabled = true)
    {
        var parts = title.Split('\t', 2);
        var item = new ToolStripMenuItem(parts[0].Replace("&", "&&"))
        {
            Checked = selected, Enabled = enabled, ShortcutKeyDisplayString = parts.ElementAtOrDefault(1)
        };
        item.Click += (_, _) => action();
        Items.Add(item);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _font.Dispose();
        base.Dispose(disposing);
    }

    private sealed class ClassicRenderer : ToolStripSystemRenderer
    {
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) =>
            ControlPaint.DrawBorder3D(e.Graphics, e.ToolStrip.ClientRectangle, Border3DStyle.Raised);

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (e.Item.Selected) e.Graphics.FillRectangle(Brushes.Navy, new Rectangle(Point.Empty, e.Item.Size));
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var box = e.ImageRectangle;
            var scale = Math.Clamp(Math.Min(box.Width, box.Height) / 8, 1, 2);
            var x = box.Left + (box.Width - 7 * scale) / 2;
            var y = box.Top + (box.Height - 7 * scale) / 2;
            for (var i = 0; i < 7; i++)
            {
                var row = i < 3 ? i + 2 : 6 - i;
                e.Graphics.FillRectangle(e.Item.Selected ? Brushes.White : Brushes.Black,
                    x + i * scale, y + row * scale, scale, 3 * scale);
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = !e.Item.Enabled ? Color.Gray : e.Item.Selected ? Color.White : Color.Black;
            base.OnRenderItemText(e);
        }
    }
}
