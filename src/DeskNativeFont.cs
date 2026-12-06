using System;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// EDIT, LISTBOX and COMBOBOX use an HFONT even when WinForms paints their neighbours.
// They must keep the same physical character height as TextRenderer on the current screen.
internal sealed class DeskNativeFont : NativeWindow
{
    const int WmSetFont = 0x0030;
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    static readonly ConditionalWeakTable<Control, DeskNativeFont> bindings = new ConditionalWeakTable<Control, DeskNativeFont>();
    readonly Control owner;
    Font source;
    int lastSystemDpi;
    IntPtr native;

    internal static void Bind(Control control) { bindings.GetValue(control, c => new DeskNativeFont(c)); }

    DeskNativeFont(Control control)
    {
        owner = control;
        control.HandleCreated += delegate { Attach(); };
        control.HandleDestroyed += delegate {
            if (Handle != IntPtr.Zero) ReleaseHandle();
            if (native != IntPtr.Zero) { DeleteObject(native); native = IntPtr.Zero; }
            source = null;
        };
        control.FontChanged += delegate { Refresh(); };
        control.DpiChangedAfterParent += delegate { Refresh(); };
        if (control.IsHandleCreated) Attach();
    }

    void Attach()
    {
        AssignHandle(owner.Handle);
        Refresh();
    }

    void Refresh()
    {
        if (Handle == IntPtr.Zero || owner.Disposing || owner.IsDisposed) return;
        var message = Message.Create(Handle, WmSetFont, native, new IntPtr(1));
        WndProc(ref message);
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg != WmSetFont) { base.WndProc(ref message); return; }
        var current = owner.Font;
        int system = DeskTypography.SystemDpi;
        var previous = native;
        bool replace = native == IntPtr.Zero || !ReferenceEquals(current, source) || system != lastSystemDpi;
        if (replace) {
            using (var pixels = new Font(current.FontFamily, current.SizeInPoints * system / 72f,
                current.Style, GraphicsUnit.Pixel, current.GdiCharSet))
                native = pixels.ToHfont();
            source = current;
            lastSystemDpi = system;
        }
        message.WParam = native;
        try { base.WndProc(ref message); }
        finally { if (replace && previous != IntPtr.Zero) DeleteObject(previous); }
    }
}
