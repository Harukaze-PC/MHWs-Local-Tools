using System;
using System.Drawing;
using System.Windows.Forms;

// WinForms paints labels and grids with GDI, while the native EDIT window
// receives its own HFONT. Keep their character heights equal on either monitor.
internal sealed class DeskTextBox : TextBox
{
    internal DeskTextBox() { AutoSize = false; DeskNativeFont.Bind(this); }

    int LineHeight
    {
        get { return (int)Math.Ceiling(Font.GetHeight(DeskTypography.SystemDpi)); }
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var size = base.GetPreferredSize(proposedSize);
        if (!Multiline) size.Height = LineHeight + DeskTheme.Pixels(this, BorderStyle == BorderStyle.None ? 3 : 8);
        return size;
    }

    void FitLine()
    {
        if (!Multiline && IsHandleCreated && !Disposing) Height = GetPreferredSize(Size.Empty).Height;
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); FitLine(); }
    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); FitLine(); }
    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); FitLine(); }
}
