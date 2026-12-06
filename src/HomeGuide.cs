using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

// The visible navigation buttons and the original tab pages share one selection.
internal sealed class HomePages : TabControl
{
    internal HomePages()
    {
        Appearance = TabAppearance.FlatButtons;
        SizeMode = TabSizeMode.Fixed;
        ItemSize = new Size(1, 1);
        TabStop = false;
    }

    public override Rectangle DisplayRectangle { get { return ClientRectangle; } }

    protected override void WndProc(ref Message message)
    {
        // The native tab header would otherwise reserve space above the active page.
        if (message.Msg == 0x1328 && message.WParam == IntPtr.Zero) { message.Result = IntPtr.Zero; return; }
        base.WndProc(ref message);
    }
}

internal static class HomeGuide
{
    internal enum Symbol { Charm, Jewel, Armor, Compass, ArmorDrawing, Seal }
    internal static readonly Color Rail = SystemInformation.HighContrast ? SystemColors.Window : Color.FromArgb(31, 61, 50);
    internal static readonly Color RailText = SystemInformation.HighContrast ? SystemColors.WindowText : Color.FromArgb(249, 246, 232);
    internal static readonly Color RailMuted = SystemInformation.HighContrast ? SystemColors.WindowText : Color.FromArgb(201, 216, 199);
    internal static readonly Color RailSelected = SystemInformation.HighContrast ? SystemColors.Highlight : Color.FromArgb(53, 85, 68);
    internal static readonly Color Brass = SystemInformation.HighContrast ? SystemColors.WindowText : Color.FromArgb(215, 190, 133);
    internal static readonly Font Heading = new Font("SimSun", 16.5f, FontStyle.Bold);
    internal static readonly Font Title = new Font("SimSun", 28f, FontStyle.Bold);
    internal static readonly Font Brand = new Font("Georgia", 19f, FontStyle.Bold);
    internal static readonly Font CompactBrand = new Font("Georgia", 14f, FontStyle.Bold);
    internal static readonly Font BrandSmall = new Font("Georgia", 9f, FontStyle.Bold);

    internal const TextFormatFlags Wrap = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak;

    internal static void TextLine(Graphics g, string text, Font font, Rectangle rect, Color color)
    {
        if (rect.Width <= 0 || rect.Height <= 0) return;
        TextRenderer.DrawText(g, text, font, rect, color, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
            TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }

    // Geometric emblems use a 100-unit square so their strokes and spacing scale together.
    internal static void Emblem(Graphics g, RectangleF bounds, Symbol kind, Color ink, Color detail)
    {
        if (bounds.Width <= 0) return;
        var state = g.Save();
        g.TranslateTransform(bounds.X, bounds.Y);
        g.ScaleTransform(bounds.Width / 100f, bounds.Height / 100f);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var pen = new Pen(ink, kind <= Symbol.Armor ? 5f : 2f))
        using (var fine = new Pen(detail, 1.8f))
        using (var fill = new SolidBrush(ink))
        {
            pen.LineJoin = LineJoin.Round;
            if (kind == Symbol.Charm) {
                g.DrawEllipse(pen, 40, 6, 24, 24);
                g.DrawPolygon(pen, new[] { new Point(36,29), new Point(64,25), new Point(77,44), new Point(68,83), new Point(44,93), new Point(25,79), new Point(25,46) });
                g.DrawLine(pen, 37, 46, 54, 40);
            } else if (kind == Symbol.Jewel) {
                g.DrawPolygon(pen, new[] { new Point(50,6), new Point(91,50), new Point(50,94), new Point(9,50) });
                g.DrawPolygon(pen, new[] { new Point(50,30), new Point(68,50), new Point(50,70), new Point(32,50) });
            } else if (kind == Symbol.Armor || kind == Symbol.ArmorDrawing) {
                if (kind == Symbol.ArmorDrawing) { g.DrawLine(fine, 0,50,100,50); g.DrawLine(fine,50,0,50,100); }
                Point[] plate = { new Point(23,15),new Point(38,15),new Point(43,25),new Point(57,25),new Point(62,15),
                    new Point(77,15),new Point(87,35),new Point(73,45),new Point(68,83),new Point(32,83),new Point(27,45),new Point(13,35) };
                if (kind == Symbol.ArmorDrawing) {
                    using (var wash = new SolidBrush(DeskTheme.GoldTint)) g.FillPolygon(wash, plate);
                    g.DrawLines(fine, new[] { new Point(29,31),new Point(50,45),new Point(71,31) });
                    g.DrawLines(fine, new[] { new Point(33,52),new Point(50,62),new Point(67,52) });
                    g.DrawLine(fine,50,45,50,77);
                }
                g.DrawPolygon(pen, plate);
            } else {
                g.DrawLine(fine, 1,50,99,50); g.DrawLine(fine,50,1,50,99);
                g.DrawEllipse(pen,14,14,72,72); g.DrawEllipse(fine,21,21,58,58);
                if (kind == Symbol.Seal) {
                    g.DrawPolygon(pen,new[] { new Point(50,17),new Point(79,50),new Point(50,83),new Point(21,50) });
                    g.FillPolygon(fill,new[] { new Point(50,40),new Point(58,50),new Point(50,60),new Point(42,50) });
                } else {
                    Point[] needle = { new Point(66,21),new Point(59,55),new Point(34,79),new Point(41,45) };
                    g.FillPolygon(fill, new[] { needle[0],needle[3],needle[2] }); g.DrawPolygon(pen,needle);
                    g.DrawEllipse(pen,47,47,6,6);
                }
            }
        }
        g.Restore(state);
    }
}

internal sealed class HomeRailButton : Button
{
    readonly int tool;
    internal bool Current;
    internal string Character;
    bool hover;
    internal HomeRailButton(int toolNumber, string caption)
    {
        tool = toolNumber; Text = caption; AccessibleName = caption;
        ResizeRedraw = true;
        BackColor = HomeGuide.Rail; ForeColor = HomeGuide.RailText;
        FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; Cursor = Cursors.Hand;
    }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; float scale = DeviceDpi / 96f;
        int w = ClientSize.Width, h = ClientSize.Height;
        Func<int,int> px = n => (int)Math.Round(n * scale);
        bool compact = w < px(135);
        Color background = Current || hover ? HomeGuide.RailSelected : HomeGuide.Rail;
        Color foreground = (Current || hover) && SystemInformation.HighContrast ? SystemColors.HighlightText : HomeGuide.RailText;
        if (!Enabled) foreground = SystemInformation.HighContrast ? SystemColors.GrayText : HomeGuide.RailMuted;
        g.Clear(background);
        if (tool < 3) {
            int icon = px(compact ? 15 : 20), x = px(compact ? 6 : 12);
            if (Current) using (var brush = new SolidBrush(SystemInformation.HighContrast ? foreground : HomeGuide.Brass))
                g.FillRectangle(brush, 0, 0, px(3), h);
            int titleWidth = TextRenderer.MeasureText(g,Text,Font,Size.Empty,TextFormatFlags.NoPadding).Width;
            bool showIcon = x + icon + px(7) + titleWidth + px(3) <= w;
            if (showIcon) {
                HomeGuide.Emblem(g,new RectangleF(x,(h-icon)/2f,icon,icon),(HomeGuide.Symbol)tool,Current ? foreground : HomeGuide.RailMuted,foreground);
                x += icon + px(compact ? 5 : 10);
            }
            bool arrow = Current && !compact && x + titleWidth + px(19) <= w;
            var titleRect = new Rectangle(x,0,Math.Max(1,w-x-px(arrow ? 16 : 2)),h);
            TextRenderer.DrawText(g,Text,Font,titleRect,foreground,HomeGuide.Wrap | TextFormatFlags.VerticalCenter);
            if (arrow) {
                using (var p = new Pen(SystemInformation.HighContrast ? foreground : HomeGuide.Brass, Math.Max(1f,scale)))
                    g.DrawLines(p,new[] { new Point(w-px(13),h/2-px(4)),new Point(w-px(9),h/2),new Point(w-px(13),h/2+px(4)) });
            }
        } else {
            int x = px(compact ? 6 : 10), top = px(12);
            Font caption = DeskTheme.FontFor(this,DeskTheme.Caption), heading = DeskTheme.FontFor(this,DeskTheme.Heading);
            using (var p = new Pen(HomeGuide.RailMuted)) g.DrawLine(p,x,0,w-x,0);
            string name = String.IsNullOrEmpty(Character) ? "选择角色" : Character;
            if (!compact) {
                int size = px(31);
                using (var p = new Pen(HomeGuide.Brass)) g.DrawRectangle(p,x,top+px(3),size,size);
                string mark = String.IsNullOrEmpty(Character) ? "◇" : StringInfo.GetNextTextElement(Character);
                TextRenderer.DrawText(g,mark,heading,new Rectangle(x,top+px(3),size,size),foreground,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                x += size + px(9);
            }
            HomeGuide.TextLine(g, "当前角色", caption, new Rectangle(x,top,w-x,px(18)), foreground);
            int arrowX = w-px(compact ? 10 : 13), arrowY = top+px(9);
            using (var pen = new Pen(foreground,Math.Max(1f,scale)))
                g.DrawLines(pen,new[] { new Point(arrowX-px(3),arrowY-px(2)), new Point(arrowX,arrowY+px(1)),
                    new Point(arrowX+px(3),arrowY-px(2)) });
            HomeGuide.TextLine(g, name, heading, new Rectangle(x,top+px(18),w-x,px(26)), foreground);
            string status = AccessibleDescription ?? "存档未读取";
            if (!compact) status = "Steam " + status;
            HomeGuide.TextLine(g, status, caption,new Rectangle(px(compact ? 6 : 10),h-px(29),w-px(10),px(22)),foreground);
        }
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-2,-2),foreground,background);
    }
}

internal sealed class HomeRail : Panel
{
    readonly HomeRailButton[] items = new HomeRailButton[3];
    readonly HomeRailButton profile = new HomeRailButton(3,"存档与角色");
    internal HomeRail(TabControl pages, Action openSaves)
    {
        DoubleBuffered = true; ResizeRedraw = true; Dock = DockStyle.Fill; Margin = Padding.Empty; BackColor = HomeGuide.Rail;
        AccessibleName = "工具导航";
        for (int i=0; i<items.Length; i++) {
            int number = i;
            var button = items[i] = new HomeRailButton(i,pages.TabPages[i].Text);
            button.Name = new[] { "homeNavCharms", "homeNavDecorations", "homeNavPlanner" }[i]; button.TabIndex = i;
            button.Click += (s,e) => pages.SelectedIndex = number;
            button.KeyDown += (s,e) => {
                if (e.KeyCode != Keys.Up && e.KeyCode != Keys.Down) return;
                int next = (number + (e.KeyCode == Keys.Down ? 1 : 2)) % items.Length;
                items[next].Focus(); pages.SelectedIndex = next; e.Handled = e.SuppressKeyPress = true;
            };
            Controls.Add(button);
        }
        profile.Name = "homeSaveProfile"; profile.TabIndex = 3;
        profile.Click += (s,e) => openSaves(); Controls.Add(profile);
        MarkPage(pages.SelectedIndex);
    }
    internal void MarkPage(int index)
    {
        for (int i=0; i<items.Length; i++) {
            items[i].Current = i == index;
            items[i].AccessibleDescription = i == index ? "当前页面" : null;
            items[i].Invalidate();
        }
    }
    internal void UpdateCharacter(Inventory inventory)
    {
        string name = inventory == null ? null : inventory.DisplayName;
        profile.Character = name;
        profile.AccessibleName = String.IsNullOrEmpty(name) ? "存档与角色，选择角色" : "存档与角色，当前角色 " + name;
        profile.AccessibleDescription = inventory == null ? "存档未读取" :
            inventory.HasDecorationInventory ? "存档已读取" : "存档部分读取";
        profile.Invalidate();
    }
    internal void FocusProfile() { profile.Focus(); }
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (!IsHandleCreated || profile == null || items[2] == null) return;
        float scale = DeviceDpi / 96f;
        Func<int,int> px = n => (int)Math.Round(n*scale);
        bool compact = Width < px(145);
        int pad = px(compact ? 4 : 12), width = Math.Max(1,Width - pad*2);
        int labelWidth = Math.Max(1,width-px(compact ? 8 : 14));
        int itemHeight = Math.Max(px(44),TextRenderer.MeasureText("装饰珠仓库",Font,new Size(labelWidth,Int32.MaxValue),HomeGuide.Wrap).Height+px(6));
        int profileHeight = Math.Max(px(92),DeskTheme.FontFor(this,DeskTheme.Caption).Height*2+DeskTheme.FontFor(this,DeskTheme.Heading).Height+px(19));
        int start = Math.Max(px(80), Math.Min(px(114), Height-profileHeight-3*(itemHeight+px(4))-px(12)));
        for (int i=0; i<items.Length; i++) items[i].SetBounds(pad,start+i*(itemHeight+px(4)),width,itemHeight);
        profile.SetBounds(pad,Math.Max(start+3*(itemHeight+px(4)),Height-profileHeight-px(6)),width,profileHeight);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics; float scale = DeviceDpi / 96f;
        Func<int,int> px = n => (int)Math.Round(n*scale);
        bool compact = Width < px(145);
        int x = px(compact ? 9 : 18);
        if (!compact) {
            HomeGuide.Emblem(g,new RectangleF(x,px(33),px(38),px(38)),HomeGuide.Symbol.Seal,HomeGuide.Brass,HomeGuide.Brass);
            x += px(44);
        }
        HomeGuide.TextLine(g,"MHWs",DeskTheme.FontFor(this,compact ? HomeGuide.CompactBrand : HomeGuide.Brand),new Rectangle(x,px(26),Width-x,px(38)),HomeGuide.RailText);
        HomeGuide.TextLine(g,"Local Tools",DeskTheme.FontFor(this,HomeGuide.BrandSmall),new Rectangle(x,px(63),Width-x,px(18)),HomeGuide.Brass);
    }
}

internal sealed class HomeHero : Control
{
    readonly Image plate;
    internal HomeHero()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
        BackColor = DeskTheme.Canvas;
        AccessibleRole = AccessibleRole.StaticText; AccessibleName = "配装器";
        AccessibleDescription = "用当前角色持有的护石与装饰珠搭配装备。";
        using (var stream = typeof(HomeHero).Assembly.GetManifestResourceStream("fieldGuidePlate"))
        {
            if (stream != null) using (var original = Image.FromStream(stream)) plate = new Bitmap(original);
        }
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing && plate != null) plate.Dispose();
        base.Dispose(disposing);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;
        Func<int,int> px = n => DeskTheme.Pixels(this,n);
        int w=ClientSize.Width, h=ClientSize.Height, textWidth=w, pad=px(3);
        if (plate != null && !SystemInformation.HighContrast && w >= px(520)) {
            int imageWidth = Math.Min(plate.Width,Math.Min(w / 2, Math.Max(1,h - px(8)) * plate.Width / plate.Height));
            int imageHeight = imageWidth * plate.Height / plate.Width;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(plate,new Rectangle(w-imageWidth,(h-imageHeight)/2,imageWidth,imageHeight),0,0,plate.Width,plate.Height,GraphicsUnit.Pixel);
            textWidth -= imageWidth;
        }
        var title = DeskTheme.FontFor(this,HomeGuide.Title);
        int titleHeight = TextRenderer.MeasureText(g,AccessibleName,title,Size.Empty,TextFormatFlags.NoPadding).Height;
        int bodyHeight = TextRenderer.MeasureText(g,AccessibleDescription,Font,new Size(Math.Max(1,textWidth-pad),Int32.MaxValue),HomeGuide.Wrap).Height;
        int top = Math.Max(0,(h-titleHeight-px(8)-bodyHeight)/2);
        HomeGuide.TextLine(g,AccessibleName,title,new Rectangle(pad,top,textWidth-pad,titleHeight),DeskTheme.Forest);
        TextRenderer.DrawText(g,AccessibleDescription,Font,new Rectangle(pad,top+titleHeight+px(8),textWidth-pad,bodyHeight),DeskTheme.Muted,HomeGuide.Wrap);
        using (var pen=new Pen(DeskTheme.Border)) g.DrawLine(pen,0,h-1,w,h-1);
    }
    public override Size GetPreferredSize(Size proposedSize)
    {
        int width = Math.Max(1,proposedSize.Width);
        bool hasPlate = plate != null && !SystemInformation.HighContrast && width >= DeskTheme.Pixels(this,520);
        int textWidth = Math.Max(1,(hasPlate ? width/2 : width)-DeskTheme.Pixels(this,3));
        using (var g = CreateGraphics()) {
            int bodyHeight = TextRenderer.MeasureText(g,AccessibleDescription,Font,new Size(textWidth,Int32.MaxValue),HomeGuide.Wrap).Height;
            int titleHeight = TextRenderer.MeasureText(g,AccessibleName,DeskTheme.FontFor(this,HomeGuide.Title),Size.Empty,TextFormatFlags.NoPadding).Height;
            return new Size(width,titleHeight+bodyHeight+DeskTheme.Pixels(this,28));
        }
    }
}

internal sealed class HomeEntryButton : Button
{
    readonly bool manual;
    bool hover, pressed;
    internal HomeEntryButton(bool isManual) { manual = isManual; Cursor = Cursors.Hand; ResizeRedraw = true; }
    int TextWidth(int width, bool compact, out int emblem, out int left, out int textLeft, out int radius, out int arrowX)
    {
        Func<int,int> px = n => DeskTheme.Pixels(this,n);
        emblem = width >= px(285) ? px(compact ? 43 : 70) : 0;
        left = px(compact ? 12 : 27);
        textLeft = left + emblem + (emblem == 0 ? 0 : px(compact ? 12 : 24));
        radius = px(compact ? 13 : 18);
        arrowX = width-px(compact ? 14 : 25)-radius;
        return Math.Max(1,arrowX-radius-px(10)-textLeft);
    }
    public override Size GetPreferredSize(Size proposedSize)
    {
        if (proposedSize.Width <= 0 || String.IsNullOrEmpty(AccessibleDescription)) return base.GetPreferredSize(proposedSize);
        int width = Math.Max(1,proposedSize.Width);
        bool compact = width < DeskTheme.Pixels(this,510);
        int emblem,left,textLeft,radius,arrowX;
        int remaining=TextWidth(width,compact,out emblem,out left,out textLeft,out radius,out arrowX);
        using (var g=CreateGraphics()) {
            var maximum = new Size(remaining,Int32.MaxValue);
            int title=TextRenderer.MeasureText(g,Text,DeskTheme.FontFor(this,compact ? DeskTheme.Title : HomeGuide.Heading),maximum,HomeGuide.Wrap).Height;
            int body=TextRenderer.MeasureText(g,AccessibleDescription,Font,maximum,HomeGuide.Wrap).Height;
            return new Size(width,Math.Max(emblem,title+body+DeskTheme.Pixels(this,4))+DeskTheme.Pixels(this,20));
        }
    }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover=true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover=false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { pressed=true; Invalidate(); } }
    protected override void OnMouseUp(MouseEventArgs e) { pressed=false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnMouseCaptureChanged(EventArgs e)
    { base.OnMouseCaptureChanged(e); if (!Capture) { pressed=false; Invalidate(); } }
    protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Space) { pressed=true; Invalidate(); } base.OnKeyDown(e); }
    protected override void OnKeyUp(KeyEventArgs e) { pressed=false; Invalidate(); base.OnKeyUp(e); }
    protected override void OnLostFocus(EventArgs e) { pressed=false; Invalidate(); base.OnLostFocus(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;
        Func<int,int> px = n => DeskTheme.Pixels(this,n);
        int w=ClientSize.Width,h=ClientSize.Height;
        bool compact=w < px(510), highContrast=SystemInformation.HighContrast;
        Color paper = (hover || pressed) && !highContrast ? DeskTheme.Tint : manual ? DeskTheme.GoldTint : DeskTheme.Surface;
        Color accent = !Enabled ? DeskTheme.Muted : manual ? DeskTheme.Gold : DeskTheme.Accent;
        g.Clear(paper);
        using (var border=new Pen(DeskTheme.Border)) g.DrawRectangle(border,0,0,w-1,h-1);
        using (var marker=new SolidBrush(accent)) g.FillRectangle(marker,0,0,px(4),h);
        int size,left,x,radius,arrowX;
        int remaining=TextWidth(w,compact,out size,out left,out x,out radius,out arrowX);
        HomeGuide.Emblem(g,new RectangleF(left,(h-size)/2f,size,size),manual ? HomeGuide.Symbol.ArmorDrawing : HomeGuide.Symbol.Compass,accent,DeskTheme.TabBorder);
        Font heading = DeskTheme.FontFor(this,compact ? DeskTheme.Title : HomeGuide.Heading);
        var maximum = new Size(remaining,Int32.MaxValue);
        int headHeight=TextRenderer.MeasureText(g,Text,heading,maximum,HomeGuide.Wrap).Height;
        int bodyHeight=TextRenderer.MeasureText(g,AccessibleDescription,Font,maximum,HomeGuide.Wrap).Height;
        int firstY = (h - headHeight - px(4) - bodyHeight)/2;
        TextRenderer.DrawText(g,Text,heading,new Rectangle(x,firstY,remaining,headHeight),Enabled ? DeskTheme.Ink : DeskTheme.Muted,HomeGuide.Wrap);
        TextRenderer.DrawText(g,AccessibleDescription,Font,new Rectangle(x,firstY+headHeight+px(4),remaining,bodyHeight),DeskTheme.Muted,HomeGuide.Wrap);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        var circle = new Rectangle(arrowX-radius,h/2-radius,radius*2,radius*2);
        Color arrowInk = manual && !pressed ? accent : DeskTheme.OnAccent;
        if (manual && !pressed) {
            using (var outline = new Pen(accent, Math.Max(1,px(1)))) g.DrawEllipse(outline,circle);
        } else {
            Color buttonColor = !Enabled ? DeskTheme.Muted : highContrast ? SystemColors.Highlight : manual ? DeskTheme.Gold : pressed ? DeskTheme.Forest : BackColor;
            using (var brush = new SolidBrush(buttonColor)) g.FillEllipse(brush,circle);
        }
        using (var pen=new Pen(arrowInk,Math.Max(1,px(1)))) {
            int half=px(compact ? 5 : 7);
            g.DrawLine(pen,arrowX-half,h/2,arrowX+half,h/2);
            g.DrawLines(pen,new[] { new Point(arrowX+1,h/2-half),new Point(arrowX+half,h/2),new Point(arrowX+1,h/2+half) });
        }
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-4,-4),DeskTheme.Ink,paper);
    }
}

internal sealed class HomeLanding : Panel
{
    readonly HomeHero hero = new HomeHero();
    readonly Panel[] cards = { new Panel(), new Panel() };
    readonly Panel content = new Panel { Dock = DockStyle.Top, Margin = Padding.Empty };
    bool arranging;
    internal HomeLanding(Button automatic, Button manual)
    {
        Dock=DockStyle.Fill; BackColor=DeskTheme.Canvas; AutoScroll=true; Margin=Padding.Empty;
        Controls.Add(content); content.Controls.Add(hero);
        var buttons = new[] { automatic,manual };
        for (int i=0;i<buttons.Length;i++) {
            buttons[i].AutoSize=false; buttons[i].Dock=DockStyle.Fill; buttons[i].TabIndex=0;
            cards[i].TabIndex=i+1; cards[i].Controls.Add(buttons[i]); content.Controls.Add(cards[i]);
        }
        FontChanged += (s,e) => PerformLayout();
        DpiChangedAfterParent += (s,e) => PerformLayout();
    }
    internal void SetInventoryHint(string text)
    {
        if (hero.AccessibleDescription == text) return;
        hero.AccessibleDescription = text;
        hero.Invalidate();
        foreach (var card in cards) card.Controls[0].Invalidate();
        PerformLayout();
    }
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (arranging || !IsHandleCreated || cards == null || cards[1].Parent != content) return;
        arranging=true;
        try {
            Func<int,int> px = n => DeskTheme.Pixels(this,n);
            var scrollMargin = new Size(0,px(8));
            if (AutoScrollMargin != scrollMargin) AutoScrollMargin = scrollMargin;
            int width=content.ClientSize.Width, height=ClientSize.Height;
            if (width <= 0 || height <= 0) return;
            bool compact=width<px(525);
            int heroHeight=Math.Min(px(compact ? 150 : 238),Math.Max(px(compact ? 112 : 145),height*36/100));
            int cardHeight=Math.Min(px(compact ? 115 : 143),Math.Max(px(compact ? 96 : 104),height*21/100));
            var proposed = new Size(width,0);
            heroHeight=Math.Max(heroHeight,hero.GetPreferredSize(proposed).Height);
            int top=heroHeight+px(compact ? 15 : 23);
            hero.SetBounds(0,0,width,heroHeight);
            foreach (var card in cards) {
                int required=Math.Max(cardHeight,card.Controls[0].GetPreferredSize(proposed).Height);
                card.SetBounds(0,top,width,required); top+=required+px(12);
            }
            content.Height=top;
        }
        finally { arranging=false; }
    }
}
