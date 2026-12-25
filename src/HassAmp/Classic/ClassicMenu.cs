namespace HassAmp.Classic;

internal sealed class ClassicMenu : ContextMenuStrip
{
    private readonly Font _font;

    public ClassicMenu(int zoom)
    {
        Text = "HassAmp Menu";
        _font = new Font("Tahoma", Math.Clamp(9 * zoom, 12, 24), FontStyle.Regular, GraphicsUnit.Pixel);
        Style(this);
        Closed += (_, _) => BeginInvoke(Dispose);
    }

    private void Style(ToolStripDropDownMenu menu)
    {
        menu.Font = _font;
        menu.BackColor = Color.FromArgb(212, 208, 200);
        menu.ForeColor = Color.Black;
        menu.ShowImageMargin = false;
        menu.ShowCheckMargin = true;
        var margin = _font.Height + 3;
        menu.ImageScalingSize = new Size(margin, margin);
        menu.MinimumSize = new Size(7 * _font.Height, 0);
        menu.DropShadowEnabled = false;
        menu.Renderer = new ClassicRenderer();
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

    public void AddChoices(string title, string[] names, int selected, Action<int> choose)
    {
        var group = new ToolStripMenuItem(title);
        Items.Add(group);
        var choices = (ToolStripDropDownMenu)group.DropDown;
        Style(choices);
        for (var i = 0; i < names.Length; i++)
        {
            var index = i;
            var item = new ToolStripMenuItem(names[i]) { Checked = i == selected };
            item.Click += (_, _) => choose(index);
            choices.Items.Add(item);
        }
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
            if (e.Item.Enabled && e.Item.Selected)
                e.Graphics.FillRectangle(Brushes.Navy, new Rectangle(Point.Empty, e.Item.Size));
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var box = e.ImageRectangle;
            var size = Math.Max(7, (e.Item.Font.Height + 1) / 2);
            var x = box.Left + (box.Width - size) / 2;
            var y = box.Top + (box.Height - size) / 2;
            var bend = size / 3;
            var ink = !e.Item.Enabled ? Brushes.DimGray : e.Item.Selected ? Brushes.White : Brushes.Black;
            for (var i = 0; i < size; i++)
            {
                var row = size - 1 - bend - Math.Abs(i - bend);
                e.Graphics.FillRectangle(ink, x + i, y + row, 1, bend + 1);
            }
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = e.Item?.Selected == true ? Color.White : Color.Black;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            if (e.Item.Enabled)
            {
                e.TextColor = e.Item.Selected ? Color.White : Color.Black;
                base.OnRenderItemText(e);
                return;
            }

            var shadow = e.TextRectangle;
            shadow.Offset(1, 1);
            TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, shadow, Color.White, e.TextFormat);
            TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, e.TextRectangle, Color.FromArgb(88, 88, 88), e.TextFormat);
        }
    }
}
