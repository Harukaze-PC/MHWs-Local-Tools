using System;
using System.Drawing;
using System.Windows.Forms;

internal static class ListHeader
{
    // A zero width leaves the column its share of the remaining space. Short attributes get
    // an explicit width so that score, status and slot labels do not grow with a wide window.
    internal static void FitColumns(DataGridView grid, int[] narrow, int[] regular)
    {
        grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
        grid.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        Action fit = delegate {
            int dpi = grid.DeviceDpi;
            double room = Math.Min(1, Math.Max(0, (grid.ClientSize.Width * 96d / dpi - 560) / 440));
            for (int i = 0; i < regular.Length; i++) {
                var column = grid.Columns[i];
                if (regular[i] == 0) continue;
                int width = (int)Math.Round((narrow[i] + (regular[i] - narrow[i]) * room) * dpi / 96d);
                if (column.Width != width) column.Width = width;
            }
        };
        for (int i = 0; i < regular.Length; i++)
            grid.Columns[i].AutoSizeMode = regular[i] == 0 ? DataGridViewAutoSizeColumnMode.Fill : DataGridViewAutoSizeColumnMode.None;
        grid.ClientSizeChanged += delegate { fit(); };
        grid.DpiChangedAfterParent += delegate { fit(); };
        grid.HandleCreated += delegate { fit(); SizeVisibleRows(grid); };
        fit();
    }

    internal static void SizeVisibleRows(DataGridView grid)
    {
        if (grid.IsHandleCreated && grid.RowCount > 0)
            grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.DisplayedCellsExceptHeaders;
    }

    internal static Control Create(string title, string context, string prompt, TextBox search, Label count)
    {
        var header = new TableLayoutPanel {
            Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1,
            Margin = new Padding(0, 0, 0, 8)
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var heading = new TableLayoutPanel {
            Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, BackColor = DeskTheme.Tint,
            Padding = new Padding(12, 5, 12, 5), Margin = Padding.Empty
        };
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        heading.Controls.Add(new Label {
            Text = title, Font = DeskTheme.Title, ForeColor = DeskTheme.Forest, AutoSize = true,
            Anchor = AnchorStyles.Left, Margin = Padding.Empty
        }, 0, 0);
        heading.Controls.Add(new Label {
            Text = context, AccessibleName = context, UseMnemonic = false, AutoSize = true, AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleRight, ForeColor = DeskTheme.Muted,
            Dock = DockStyle.Fill, Margin = new Padding(12, 0, 0, 0)
        }, 1, 0);
        header.Controls.Add(heading, 0, 0);
        if (search == null) return header;

        var filter = new TableLayoutPanel {
            AutoSize = true, Dock = DockStyle.Top, ColumnCount = 3, Margin = new Padding(0, 8, 0, 0)
        };
        filter.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        filter.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        filter.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        filter.Controls.Add(new Label {
            Text = prompt, AutoSize = true, ForeColor = DeskTheme.Muted, Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 0, 8, 0)
        }, 0, 0);
        search.AccessibleName = prompt; search.Dock = DockStyle.Fill;
        search.Margin = new Padding(0, 2, 0, 2);
        filter.Controls.Add(search, 1, 0);
        count.AutoSize = true; count.Anchor = AnchorStyles.Right; count.ForeColor = DeskTheme.Forest;
        count.Margin = new Padding(10, 0, 0, 0);
        filter.Controls.Add(count, 2, 0);
        header.Controls.Add(filter, 0, 1);
        return header;
    }
}
