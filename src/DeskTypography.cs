using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal static class DeskTypography
{
    [DllImport("user32.dll")]
    static extern uint GetDpiForSystem();

    static readonly bool hasSystemDpi = Environment.OSVersion.Version >= new Version(10, 0, 14393);
    internal static int SystemDpi { get { return hasSystemDpi ? (int)GetDpiForSystem() : 96; } }

    static readonly Dictionary<Font, Dictionary<Size, Font>> scaled = new Dictionary<Font, Dictionary<Size, Font>>();
    static readonly ConditionalWeakTable<Font, Font> roles = new ConditionalWeakTable<Font, Font>();
    static readonly ConditionalWeakTable<Control, DeferredFont> deferred = new ConditionalWeakTable<Control, DeferredFont>();
    static readonly PropertyDescriptor fontProperty = TypeDescriptor.GetProperties(typeof(Control))["Font"];

    // WinForms' GDI text renderer constructs its font against the system display.
    // A cached font in design points must therefore be adapted once for its actual window.
    internal static Font ForDpi(int dpi, Font design)
    {
        design = roles.GetValue(design, font => font);
        int system = SystemDpi;
        if (system <= 0 || dpi <= 0 || dpi == system) return design;
        Dictionary<Size, Font> sizes;
        if (!scaled.TryGetValue(design, out sizes)) scaled.Add(design, sizes = new Dictionary<Size, Font>());
        var key = new Size(system, dpi);
        Font result;
        if (!sizes.TryGetValue(key, out result)) {
            result = new Font(design.FontFamily, design.SizeInPoints * dpi / system, design.Style,
                GraphicsUnit.Point, design.GdiCharSet, design.GdiVerticalFont);
            sizes.Add(key, result);
            roles.Add(result, design);
        }
        return result;
    }

    static Font Role(Font font)
    {
        if (ReferenceEquals(font, DeskTheme.Body) || ReferenceEquals(font, DeskTheme.Caption) ||
            ReferenceEquals(font, DeskTheme.Heading) || ReferenceEquals(font, DeskTheme.Title) ||
            ReferenceEquals(font, DeskTheme.Stat)) return font;
        Font role;
        return roles.TryGetValue(font, out role) ? role : null;
    }

    internal static void Capture(Control root, Dictionary<Control, Font> explicitFonts)
    {
        if (fontProperty.ShouldSerializeValue(root)) {
            Font role = Role(root.Font);
            if (role != null) explicitFonts[root] = role;
        }
        foreach (Control child in root.Controls) Capture(child, explicitFonts);
    }

    internal static void Apply(Dictionary<Control, Font> explicitFonts, int dpi)
    {
        foreach (var item in explicitFonts) {
            if (item.Key.IsDisposed) continue;
            SetFont(item.Key, item.Value, dpi);
            if (!(item.Key is Form))
                deferred.GetValue(item.Key, c => new DeferredFont(c)).Design = item.Value;
        }
    }

    static void SetFont(Control control, Font design, int dpi)
    {
        var target = ForDpi(dpi, design);
        control.Font = target;
        var live = control.Font;
        if (!ReferenceEquals(live, target) && Role(live) == null) roles.GetValue(live, ignored => design);
    }

    // Hidden tab pages can create their child windows later, after the form's DPI pass.
    // Allow that pass to finish before restoring their declared typography.
    sealed class DeferredFont
    {
        readonly Control control;
        internal Font Design;
        bool pending;

        internal DeferredFont(Control control)
        {
            this.control = control;
            control.HandleCreated += delegate { Schedule(); };
            control.VisibleChanged += delegate { Schedule(); };
        }

        void Schedule()
        {
            if (pending || !control.Visible || !control.IsHandleCreated || control.Disposing || control.IsDisposed) return;
            pending = true;
            control.BeginInvoke((Action)delegate {
                pending = false;
                if (control.IsDisposed || control.Disposing || !control.Visible || Design == null) return;
                Design = Role(control.Font) ?? Design;
                SetFont(control, Design, control.DeviceDpi);
            });
        }
    }
}
