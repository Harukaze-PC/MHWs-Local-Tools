using System;
using System.Drawing;
using System.Windows.Forms;

internal sealed class HomeArchiveDialog : AppForm
{
    readonly Label message = new Label();
    readonly ComboBox characters;
    readonly Button browse;
    Font customFont;

    internal HomeArchiveDialog(ComboBox saves, ComboBox characters, Button browse, Button read, SaveLocationGuide guide)
    {
        this.characters = characters;
        this.browse = browse;
        Name = "homeArchiveDialog"; Text = "存档与角色"; Font = DeskTheme.Body;
        BackColor = DeskTheme.Canvas; ForeColor = DeskTheme.Ink;
        StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false;
        MinimizeBox = false; MaximizeBox = false;
        ClientSize = new Size(510, 342); MinimumSize = new Size(335, 240);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(16) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(layout);
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = Padding.Empty };
        layout.Controls.Add(scroll,0,0);
        var fields = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, Margin = Padding.Empty };
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); scroll.Controls.Add(fields);

        var heading = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Dock = DockStyle.Top, Margin = new Padding(0,0,0,5) };
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); heading.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        heading.Controls.Add(new Label { Text="Steam 存档", Font=DeskTheme.Heading, AutoSize=true, Anchor=AnchorStyles.Left, Margin=Padding.Empty },0,0);
        var help = new LinkLabel { Name = "saveLocationHelp", Text = "在哪里找存档？", AccessibleName = "查看 Steam 存档位置说明",
            AutoSize = true, Anchor = AnchorStyles.Right, LinkColor = DeskTheme.Forest, VisitedLinkColor = DeskTheme.Forest,
            ActiveLinkColor = DeskTheme.Forest, Margin = Padding.Empty, LinkBehavior = LinkBehavior.AlwaysUnderline };
        help.LinkClicked += (s,e) => guide.ShowBy(help);
        guide.Closed += (s,e) => {
            if (Visible && (e.CloseReason == ToolStripDropDownCloseReason.Keyboard ||
                e.CloseReason == ToolStripDropDownCloseReason.CloseCalled)) help.Focus();
        };
        heading.Controls.Add(help,1,0);
        AddRow(fields,heading); AddRow(fields,saves);
        var actions = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Margin = new Padding(0,6,0,11), WrapContents = true };
        browse.Margin = new Padding(0,0,8,3); read.Margin = new Padding(0,0,0,3);
        actions.Controls.Add(browse); actions.Controls.Add(read); AddRow(fields,actions);
        AddRow(fields,new Label { Text = "角色清单", Font=DeskTheme.Heading, AutoSize = true, Margin = new Padding(0,0,0,5) });
        AddRow(fields,characters);
        message.AutoSize = true; message.Dock = DockStyle.Top; message.Margin = new Padding(0,8,0,0); message.UseMnemonic = false;
        message.ForeColor = DeskTheme.Muted; AddRow(fields,message);
        var close = new Button { Name="closeArchive", Text = "关闭", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Anchor = AnchorStyles.Right,
            Margin = new Padding(0,8,0,0), Padding = new Padding(12,3,12,3), DialogResult = DialogResult.Cancel };
        DeskTheme.StyleButton(close); layout.Controls.Add(close,0,1); CancelButton = close;
    }

    static void AddRow(TableLayoutPanel table, Control child)
    {
        int row = table.RowCount++;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.Controls.Add(child,0,row);
    }

    internal void SetStatus(string text)
    {
        message.Text = text;
        message.Visible = message.Text.Length > 0;
    }

    internal void MatchOwnerFont(Form owner)
    {
        // A hidden reusable dialog can still be at its last monitor's DPI when opened.
        // WinForms will scale its font again when it moves to its owner's screen.
        var source = owner.Font;
        float points = source.SizeInPoints * DeviceDpi / owner.DeviceDpi;
        if (Font.Name == source.Name && Font.Style == source.Style && Math.Abs(Font.SizeInPoints-points)<0.02f) return;
        var previous = customFont;
        customFont = new Font(source.FontFamily,points,source.Style,GraphicsUnit.Point);
        Font = customFont;
        if (previous != null) previous.Dispose();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && customFont != null) { customFont.Dispose(); customFont = null; }
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible && characters != null)
            ActiveControl = characters.Items.Count > 0 ? (Control)characters : browse;
    }
}
