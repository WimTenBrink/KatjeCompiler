namespace Desktop.WinForms;

public static class WinFormsDocumentStyler
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TabControl, object> StyledTabs = new();
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DataGridView, object> StyledGrids = new();

    public static void Apply(Control root)
    {
        ArgumentNullException.ThrowIfNull(root);
        foreach (Control control in EnumerateControls(root))
        {
            if (control is TabControl tabs)
                StyleTabs(tabs);
            else if (control is DataGridView grid)
                StyleGrid(grid);
        }
    }

    private static IEnumerable<Control> EnumerateControls(Control root)
    {
        foreach (Control child in root.Controls)
        {
            yield return child;
            foreach (Control descendant in EnumerateControls(child))
                yield return descendant;
        }
    }

    private static void StyleTabs(TabControl tabs)
    {
        if (StyledTabs.TryGetValue(tabs, out _)) return;
        bool vertical = tabs.Alignment is TabAlignment.Left or TabAlignment.Right;
        tabs.Appearance = vertical ? TabAppearance.Normal : TabAppearance.Buttons;
        tabs.DrawMode = TabDrawMode.OwnerDrawFixed;
        tabs.SizeMode = TabSizeMode.Fixed;
        tabs.Multiline = !vertical;
        tabs.ItemSize = vertical ? new Size(120, 32) : new Size(150, 32);
        tabs.Padding = vertical ? new Point(4, 4) : new Point(10, 4);
        tabs.DrawItem += DrawTab;
        StyledTabs.Add(tabs, new object());
    }

    private static void DrawTab(object? sender, DrawItemEventArgs args)
    {
        if (sender is not TabControl tabs || args.Index < 0 || args.Index >= tabs.TabPages.Count)
            return;

        TabPage page = tabs.TabPages[args.Index];
        bool selected = (args.State & DrawItemState.Selected) == DrawItemState.Selected;
        Color backColor = selected ? page.BackColor : Color.FromArgb(244, 246, 249);
        Color borderColor = selected ? Color.FromArgb(42, 105, 165) : Color.FromArgb(185, 193, 203);
        Color textColor = selected ? Color.FromArgb(20, 55, 90) : Color.FromArgb(50, 57, 66);
        using var background = new SolidBrush(backColor);
        using var border = new Pen(borderColor, selected ? 1.6F : 1F);
        args.Graphics.FillRectangle(background, args.Bounds);
        args.Graphics.DrawRectangle(border, args.Bounds.X, args.Bounds.Y, args.Bounds.Width - 1, args.Bounds.Height - 1);

        if (tabs.Alignment is TabAlignment.Left or TabAlignment.Right)
        {
            GraphicsState state = args.Graphics.Save();
            args.Graphics.TranslateTransform(args.Bounds.Left + args.Bounds.Width / 2F,
                args.Bounds.Top + args.Bounds.Height / 2F);
            args.Graphics.RotateTransform(-90F);
            using var verticalText = new SolidBrush(textColor);
            using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center,
                Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
            args.Graphics.DrawString(page.Text, tabs.Font, verticalText,
                new RectangleF(-args.Bounds.Height / 2F, -args.Bounds.Width / 2F, args.Bounds.Height, args.Bounds.Width), format);
            args.Graphics.Restore(state);
        }
        else
        {
            Rectangle textBounds = args.Bounds;
            if (tabs.ImageList is { } images && page.ImageIndex >= 0 && page.ImageIndex < images.Images.Count)
            {
                int imageY = args.Bounds.Y + (args.Bounds.Height - images.ImageSize.Height) / 2;
                images.Draw(args.Graphics, args.Bounds.X + 8, imageY, page.ImageIndex);
                textBounds.X += images.ImageSize.Width + 12;
                textBounds.Width -= images.ImageSize.Width + 14;
            }
            else
            {
                textBounds.X += 8;
                textBounds.Width -= 16;
            }

            TextRenderer.DrawText(args.Graphics, page.Text, tabs.Font, textBounds, textColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
        if ((args.State & DrawItemState.Focus) == DrawItemState.Focus)
            ControlPaint.DrawFocusRectangle(args.Graphics, Rectangle.Inflate(args.Bounds, -4, -4), textColor, backColor);
    }

    private static void StyleGrid(DataGridView grid)
    {
        if (StyledGrids.TryGetValue(grid, out _)) return;
        grid.ColumnHeadersVisible = true;
        grid.EnableHeadersVisualStyles = false;
        grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(224, 232, 241);
        grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.FromArgb(30, 42, 56);
        grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
        StyledGrids.Add(grid, new object());
    }
}
