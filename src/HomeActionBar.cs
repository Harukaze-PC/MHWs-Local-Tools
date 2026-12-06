using System;
using System.Drawing;
using System.Windows.Forms;

internal sealed class HomeActionBar : Panel
{
    readonly Button[][] groups;
    bool arranging;

    internal HomeActionBar(Button[] export, Button[] view)
    {
        groups = new[] { export, view };
        Dock = DockStyle.Top; Margin = new Padding(0,7,0,0);
        foreach (var group in groups) foreach (var button in group) {
            button.AutoSize = false;
            button.FontChanged += (s,e) => PerformLayout();
            Controls.Add(button);
        }
        DpiChangedAfterParent += (s,e) => PerformLayout();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (arranging || !IsHandleCreated || groups == null || ClientSize.Width <= 0) return;
        arranging = true;
        try {
            int gap = DeskTheme.Pixels(this,6), width = ClientSize.Width;
            var sizes = new Size[2];
            using (var graphics=CreateGraphics()) {
                for (int i=0; i<groups.Length; i++) foreach (var button in groups[i]) {
                    var label = TextRenderer.MeasureText(graphics,button.Text,button.Font,Size.Empty,
                        TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
                    var preferred = button.GetPreferredSize(Size.Empty);
                    int idealWidth = Math.Min(width,Math.Max(preferred.Width,label.Width+button.Padding.Horizontal+gap));
                    var wrapped = TextRenderer.MeasureText(graphics,button.Text,button.Font,
                        new Size(Math.Max(1,idealWidth-button.Padding.Horizontal-gap),Int32.MaxValue),TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix);
                    sizes[i] = new Size(Math.Max(sizes[i].Width,idealWidth),
                        Math.Max(sizes[i].Height,Math.Max(preferred.Height,wrapped.Height+button.Padding.Vertical+gap)));
                }
            }
            bool stacked = sizes[0].Width+gap+sizes[1].Width > width;
            int rowHeight = Math.Max(sizes[0].Height,sizes[1].Height);
            int needed = stacked ? sizes[0].Height+gap+sizes[1].Height : rowHeight;
            for (int i=0; i<groups.Length; i++) {
                int x = stacked ? 0 : i == 0 ? width-sizes[0].Width-gap-sizes[1].Width : width-sizes[1].Width;
                int y = stacked && i == 1 ? sizes[0].Height+gap : 0;
                foreach (var button in groups[i]) button.SetBounds(x,y,stacked ? width : sizes[i].Width,stacked ? sizes[i].Height : rowHeight);
            }
            if (Height!=needed) { Height=needed; if (Parent!=null) Parent.PerformLayout(this,"PreferredSize"); }
        }
        finally { arranging=false; }
    }
}
