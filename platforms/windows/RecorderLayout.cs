using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed partial class RecorderForm {
    static readonly Color Ink = Color.FromArgb(27, 35, 48);
    static readonly Color Muted = Color.FromArgb(84, 97, 116);
    static readonly Color Footer = Color.FromArgb(245, 247, 250);
    readonly Label elapsed = Caption("00:00:00"), format = Caption("MP4  ·  不录音");
    readonly Label screenTitle = Caption("录制屏幕"), qualityTitle = Caption("清晰度");
    readonly Label location = Caption("保存位置"), recent = Caption("最近录像"), fileLabel = Caption("");
    readonly Panel dot = new Panel(), line = new Panel(), footer = new Panel();
    readonly ToolTip tips = new ToolTip();
    string savings;
    Font bodyFont, clockFont;
    int dpi;
    const int DesignWidth = 528, DesignHeight = 382;
    const int WmDpiChanged = 0x02E0;
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr window);

    static Label Caption(string text) {
        return new Label { Text=text, TextAlign=ContentAlignment.MiddleLeft, UseMnemonic=false };
    }
    void BuildInterface() {
        SuspendLayout();
        Text="寸眸 · Windows 原生版";
        StartPosition=FormStartPosition.CenterScreen;
        FormBorderStyle=FormBorderStyle.FixedSingle;
        MaximizeBox=false;
        AutoScaleMode=AutoScaleMode.None;
        AutoScroll=true;
        DoubleBuffered=true;
        BackColor=Color.White;
        ForeColor=Ink;
        format.TextAlign=ContentAlignment.MiddleRight;
        foreach(var label in new[]{format,screenTitle,qualityTitle,location,fileLabel}) label.ForeColor=Muted;
        foreach(var label in new[]{folderLabel,fileLabel,status,recent}) {
            label.TextAlign=ContentAlignment.MiddleLeft;
            label.AutoEllipsis=true;
            label.UseMnemonic=false;
        }
        footer.BackColor=recent.BackColor=fileLabel.BackColor=open.BackColor=compress.BackColor=Footer;
        line.BackColor=Color.FromArgb(226,231,238);
        dot.Paint+=(s,e)=>{
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using(var brush=new SolidBrush(dot.ForeColor))
                e.Graphics.FillEllipse(brush,0,0,dot.Width-1,dot.Height-1);
        };
        monitors.AccessibleName=screenTitle.Text;
        quality.AccessibleName=qualityTitle.Text;
        foreach(var list in new[]{monitors,quality}) {
            list.DropDownStyle=ComboBoxStyle.DropDownList;
            list.DrawMode=DrawMode.OwnerDrawFixed;
            list.DrawItem+=DrawChoice;
        }
        for(int i=0;i<screens.Length;i++)
            monitors.Items.Add((screens[i].Primary?"主屏  ":"屏幕 "+(i+1)+"  ")+screens[i].Bounds.Width+" × "+screens[i].Bounds.Height);
        monitors.SelectedIndex=Array.FindIndex(screens,s=>s.Primary);
        if(monitors.SelectedIndex<0 && screens.Length>0) monitors.SelectedIndex=0;
        quality.Items.AddRange(new object[]{"清晰  ·  1080p  30 帧","原始分辨率  ·  30 帧","较小  ·  720p  24 帧"});
        quality.SelectedIndex=0;
        pointer.Text="显示鼠标"; pointer.Checked=true;
        clicks.Text="点击光圈";
        pointer.CheckedChanged+=(s,e)=>{if(!pointer.Checked) clicks.Checked=false; clicks.Enabled=pointer.Checked && session==null && !compressing;};
        choose.Text="更改…"; choose.AccessibleName="更改保存位置";
        start.Text="开始录制"; stop.Text="停止并保存"; compress.Text="一键压缩";
        choose.Click+=(s,e)=>ChooseFolder();
        openFolder.Text="打开";openFolder.AccessibleName="打开保存文件夹";
        tips.SetToolTip(openFolder,"在文件资源管理器中打开保存位置");
        openFolder.Click+=(s,e)=>OpenFolder();
        start.Click+=(s,e)=>StartRecording();
        pause.Click+=(s,e)=>PauseResume();
        stop.Click+=(s,e)=>StopRecording();
        open.Click+=(s,e)=>OpenLatest();
        compress.Click+=(s,e)=>CompressRecording();
        Controls.AddRange(new Control[]{start,pause,stop,monitors,quality,pointer,clicks,keys,stay,choose,openFolder,open,compress,bar,stage,percent,
            elapsed,dot,status,format,screenTitle,qualityTitle,location,folderLabel,recent,fileLabel,line,footer});
        for(int i=0;i<Controls.Count;i++) Controls[i].TabIndex=i;
        SetStatus("就绪");
        using(var g=Graphics.FromHwnd(IntPtr.Zero)) FitLayout((int)g.DpiX,Screen.PrimaryScreen.WorkingArea);
        ResumeLayout(true);
    }
    void DrawChoice(object sender,DrawItemEventArgs e) {
        var list=(ComboBox)sender;
        if(e.Index<0)return;
        e.DrawBackground();
        var rect=Rectangle.Inflate(e.Bounds,-Px(6),0);
        TextRenderer.DrawText(e.Graphics,list.GetItemText(list.Items[e.Index]),list.Font,rect,
            list.Enabled?e.ForeColor:SystemColors.GrayText,
            TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
        e.DrawFocusRectangle();
    }
    protected override void OnLoad(EventArgs e) {
        base.OnLoad(e);
        try {
            int actual=(int)GetDpiForWindow(Handle);
            if(actual>0 && actual!=dpi) FitLayout(actual,Screen.FromHandle(Handle).WorkingArea);
            RefreshMarks(); SetTitleMark();
        } catch(EntryPointNotFoundException) {}
    }
    protected override void WndProc(ref Message m) {
        if(m.Msg==WmDpiChanged && dpi>0) {
            var target=new Point(Marshal.ReadInt32(m.LParam),Marshal.ReadInt32(m.LParam,4));
            var area=Screen.FromPoint(target).WorkingArea;
            FitLayout(m.WParam.ToInt32() & 0xffff,area);
            Location=new Point(Math.Max(area.Left,Math.Min(target.X,area.Right-Width)),
                Math.Max(area.Top,Math.Min(target.Y,area.Bottom-Height)));
            if(markState!=null)RefreshMarks();
            m.Result=IntPtr.Zero;
            return;
        }
        base.WndProc(ref m);
        if(m.Msg==0x007e && markState!=null && !IsDisposed && !Disposing)RefreshMarks();
    }
    int Px(int logical) {return (logical*dpi+48)/96;}
    void Place(Control c,int x,int y,int w,int h) {
        c.SetBounds(Px(x),Px(y),Px(x+w)-Px(x),Px(y+h)-Px(y));
    }
    // All dimensions, including fonts, use the same 96-DPI reference.
    void FitLayout(int newDpi,Rectangle area) {
        SuspendLayout();
        dpi=newDpi;
        AutoScrollPosition=Point.Empty;
        var oldBody=bodyFont; var oldClock=clockFont;
        Font=bodyFont=new Font("Microsoft YaHei UI",Px(14),FontStyle.Regular,GraphicsUnit.Pixel);
        elapsed.Font=clockFont=new Font("Segoe UI Semibold",Px(34),FontStyle.Regular,GraphicsUnit.Pixel);
        if(oldClock!=null) oldClock.Dispose();
        if(oldBody!=null) oldBody.Dispose();
        monitors.ItemHeight=quality.ItemHeight=Px(30);
        var content=new Size(Px(DesignWidth),Px(DesignHeight));
        var frame=SizeFromClientSize(content);
        int maxHeight=Math.Max(1,area.Height-(frame.Height-content.Height)-Px(12));
        int maxWidth=Math.Max(1,area.Width-(frame.Width-content.Width)-Px(12));
        int width=content.Width+(maxHeight<content.Height?SystemInformation.VerticalScrollBarWidth:0);
        ClientSize=new Size(Math.Min(width,maxWidth),Math.Min(content.Height,maxHeight));
        AutoScrollMinSize=content;
        Place(elapsed,20,10,157,50);
        Place(dot,186,32,9,9);
        Place(status,201,19,180,34);
        Place(format,382,19,124,34);
        Place(start,22,72,172,44);
        Place(pause,206,72,138,44);
        Place(stop,356,72,150,44);
        Place(line,22,136,484,1);
        Place(screenTitle,22,150,232,24);
        Place(qualityTitle,274,150,232,24);
        Place(monitors,22,179,232,36);
        Place(quality,274,179,232,36);
        Place(pointer,23,224,109,30);
        Place(clicks,137,224,109,30);
        Place(keys,250,224,122,30);
        Place(stay,378,224,128,30);
        Place(location,22,263,73,34);
        Place(folderLabel,99,263,245,34);
        Place(choose,354,263,76,34);
        Place(openFolder,438,263,68,34);
        Place(recent,22,320,266,25);
        Place(fileLabel,22,345,266,24);
        Place(open,298,325,100,38);
        Place(compress,408,325,98,38);
        Place(stage,22,318,335,26);
        Place(percent,370,318,136,26);
        Place(bar,22,350,484,20);
        Place(footer,0,312,DesignWidth,70);
        ResumeLayout(true);
        Invalidate(true);
    }
    void SetStatus(string text) {
        status.Text=text;
        if(tray!=null)tray.Text="寸眸 · "+text;
        dot.ForeColor=text.Contains("未完成")?ActionButton.Red:session!=null && !stopping ? (session.Paused?Color.FromArgb(175,117,27):Color.FromArgb(255,87,67))
            : text.StartsWith("正在")?Color.FromArgb(61,81,80):Color.FromArgb(32,61,64);
        dot.Invalidate();
    }
    void UpdateFiles() {
        folderLabel.Text=folder;
        tips.SetToolTip(folderLabel,folder);
        string file=compressed??latest;
        bool exists=File.Exists(file);
        recent.Text=exists && compressed!=null?"压缩版  ·  "+savings:exists?"最近录像":"暂无录像";
        fileLabel.Text=exists?Path.GetFileName(file):"可选择本地 MP4 进行压缩";
        tips.SetToolTip(fileLabel,exists?file:"");
        open.Text=exists && compressed!=null?"打开压缩版":"打开录像";
        tips.SetToolTip(compress,File.Exists(latest)?"压缩最近录像，保留原片":"选择本地 MP4 压缩，保留原片");
    }
    // Exercise geometry at common scale factors without changing the user's display.
    void VerifyLayout() {
        int original=dpi;
        var area=Screen.FromHandle(Handle).WorkingArea;
        var large=new Rectangle(0,0,4096,2160);
        foreach(int scale in new[]{96,120,144,168,192,216,240}) {
            FitLayout(scale,large);
            string context=scale+" DPI ";
            foreach(Control c in Controls) {
                if(c==footer || !c.Visible)continue;
                Check(ClientRectangle.Contains(c.Bounds),context+"outside window: "+c.GetType().Name);
                foreach(Control other in Controls) {
                    if(c==other || other==footer || !other.Visible)continue;
                    Check(!c.Bounds.IntersectsWith(other.Bounds),context+"overlap: "+c.GetType().Name+" / "+other.GetType().Name);
                }
                if(c==dot || c==line || c==folderLabel || c==fileLabel || c==recent)continue;
                var button=c as ActionButton;
                int padding=button!=null && button.Glyph!=ActionButton.Symbol.None?Px(29):
                    c is CheckBox || c is ComboBox?Px(32):0;
                var text=TextRenderer.MeasureText(c.Text,c.Font,Size.Empty,TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
                Check(text.Width+padding<=c.Width && text.Height<=c.Height,context+"clipped: "+c.GetType().Name+" "+c.Text);
            }
        }
        FitLayout(original,area);
    }
    protected override void Dispose(bool disposing) {
        if(disposing) {ReleaseExtras();timer.Dispose();tips.Dispose();}
        base.Dispose(disposing);
        if(disposing) {
            DisposeMarks();
            if(clockFont!=null)clockFont.Dispose();
            if(bodyFont!=null)bodyFont.Dispose();
        }
    }
}

// Keep native Button focus, keyboard navigation, accessibility and click handling.
internal sealed class ActionButton : Button {
    internal static readonly Color Red=Color.FromArgb(210,40,54);
    internal enum Symbol { None, Record, Pause, Resume, Stop }
    internal Symbol Glyph;
    bool hovered, pressed;
    internal ActionButton(Symbol glyph=Symbol.None) {
        Glyph=glyph;
        FlatStyle=FlatStyle.Flat;
        FlatAppearance.BorderSize=0;
        UseVisualStyleBackColor=false;
        DoubleBuffered=true;
        Cursor=Cursors.Hand;
    }
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e); hovered=true; Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e); hovered=false; Invalidate();}
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e); pressed=e.Button==MouseButtons.Left; Invalidate();}
    protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e); pressed=false; Invalidate();}
    protected override void OnPaint(PaintEventArgs e) {
        if(SystemInformation.HighContrast) {base.OnPaint(e);return;}
        bool accent=Enabled && (Glyph==Symbol.Record || Glyph==Symbol.Stop);
        Color fill=!Enabled?Color.FromArgb(242,244,247):accent?
            (Glyph==Symbol.Stop ? (pressed?Color.Firebrick:hovered?Color.FromArgb(184,53,43):Color.FromArgb(195,60,46)) :
             pressed?Color.FromArgb(26,47,49):hovered?Color.FromArgb(61,81,80):Color.FromArgb(32,61,64)):
            (pressed?Color.FromArgb(224,230,239):hovered?Color.FromArgb(239,243,249):Color.White);
        Color ink=!Enabled?Color.FromArgb(125,136,152):accent?Color.White:ForeColor;
        var g=e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        float u=Font.Size/14f, d=14*u, r=Width-u*1.5f-d, b=Height-u*1.5f-d;
        using(var p=new GraphicsPath())
        using(var brush=new SolidBrush(fill))
        using(var pen=new Pen(!Enabled||accent?fill:Color.FromArgb(197,205,216),u)) {
            p.AddArc(u,u,d,d,180,90); p.AddArc(r,u,d,d,270,90);
            p.AddArc(r,b,d,d,0,90); p.AddArc(u,b,d,d,90,90);
            p.CloseFigure();
            g.FillPath(brush,p); g.DrawPath(pen,p);
        }
        const TextFormatFlags flags=TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix;
        int tw=TextRenderer.MeasureText(g,Text,Font,Size.Empty,flags).Width;
        int gap=Glyph==Symbol.None?0:(int)(21*u);
        int x=(Width-tw-gap)/2;
        float y=Height/2f-6*u;
        using(var brush=new SolidBrush(ink)){
            switch(Glyph){
                case Symbol.Record:g.FillEllipse(brush,x,y,12*u,12*u);break;
                case Symbol.Stop:g.FillRectangle(brush,x,y,12*u,12*u);break;
                case Symbol.Pause:g.FillRectangle(brush,x,y,4*u,12*u);g.FillRectangle(brush,x+7*u,y,4*u,12*u);break;
                case Symbol.Resume:g.FillPolygon(brush,new[]{new PointF(x,y-u),new PointF(x+12*u,y+6*u),new PointF(x,y+13*u)});break;
            }
        }
        TextRenderer.DrawText(g,Text,Font,new Rectangle(x+gap,0,Width-x-gap,Height),ink,flags);
        if(Focused && ShowFocusCues)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-5,-5),ink,fill);
    }
}
