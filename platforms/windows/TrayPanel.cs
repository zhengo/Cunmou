using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// NotifyIcon has no MouseLeave event. Arm only on real icon movement, then
// watch proximity until the pointer leaves. No polling while the tray is idle.
internal sealed partial class RecorderForm {
    const int IdleDwellMs=250, RecordingDwellMs=900, LeaveMs=500;
    readonly Timer hoverTimer=new Timer{Interval=50};
    readonly Timer idleTimer=new Timer{Interval=12000};
    Point anchor,iconPoint;
    int enteredAt,departedAt;
    bool departing;
    QuickPanel quick;

    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [DllImport("psapi.dll")] static extern bool EmptyWorkingSet(IntPtr process);
    bool CanHover {
        get{return !compressing && !stopping && (session==null || (session.Job!=null && !session.Job.IsCompleted)) && stay.Checked &&
                   !closingAfterSave && (menu==null || !menu.Visible);}
    }
    void SetupTrayTimers(){
        hoverTimer.Tick+=(s,e)=>CheckHover(Cursor.Position,Environment.TickCount);
        idleTimer.Tick+=(s,e)=>{
            idleTimer.Stop();
            if(Visible || quick!=null || session!=null || compressing || !stay.Checked || (menu!=null && menu.Visible))return;
            // A single hint after sustained idle. Unused pages may leave RAM; this
            // does not free committed memory. Never run a periodic trim loop.
            EmptyWorkingSet(GetCurrentProcess());
        };
    }
    void ScheduleIdle(){
        idleTimer.Stop();
        if(Visible || testFolder!=null || !stay.Checked || session!=null || compressing || closingAfterSave)return;
        BufferedGraphicsManager.Current.Invalidate();
        idleTimer.Start();
    }
    static bool Near(Point p,Point center,int distance){
        return Math.Abs(p.X-center.X)<=distance && Math.Abs(p.Y-center.Y)<=distance;
    }
    void OverIcon(Point p,int tick){
        if(!CanHover || (testFolder==null && Control.MouseButtons!=MouseButtons.None))return;
        iconPoint=p;
        if(quick!=null && quick.Visible){departing=false;return;}
        if(!hoverTimer.Enabled || !Near(anchor,p,Math.Max(5,Px(5)))){
            anchor=p;enteredAt=tick;hoverTimer.Start();
        }
    }
    void CheckHover(Point p,int tick){
        if(!CanHover){DismissPanel();return;}
        bool onIcon=Near(p,iconPoint,Math.Max(3,Px(3)));
        if(quick==null || !quick.Visible){
            if(!onIcon || (testFolder==null && Control.MouseButtons!=MouseButtons.None)){DismissPanel();return;}
            int dwell=session==null?IdleDwellMs:RecordingDwellMs;
            if(unchecked(tick-enteredAt)<dwell)return;
            idleTimer.Stop();
            quick=new QuickPanel(this,iconPoint);
            if(session!=null && !quick.Idle)quick.Sync(session.Elapsed,session.Paused);
            quick.Show();
            return;
        }
        if(onIcon || quick.Bounds.Contains(p)){
            departing=false;
            if(session!=null)quick.Sync(session.Elapsed,session.Paused);
        }else if(!departing){departing=true;departedAt=tick;}
        else if(unchecked(tick-departedAt)>=LeaveMs)DismissPanel();
    }
    void DismissPanel(){
        hoverTimer.Stop();departing=false;
        if(quick!=null){var panel=quick;quick=null;panel.Dispose();if(!Disposing && !IsDisposed)ScheduleIdle();}
    }
    sealed class QuickPanel:Form {
        readonly Label clock=Caption(""), state=Caption("");
        readonly ActionButton toggle=new ActionButton(ActionButton.Symbol.Pause);
        readonly Font clockFont,body;
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr m,int kind,out uint x,out uint y);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point p,uint flags);
        readonly int density;
        internal readonly bool Idle;
        int ScalePx(int n){return (n*density+48)/96;}
        void PlaceItem(Control c,int x,int y,int width,int height){
            c.SetBounds(ScalePx(x),ScalePx(y),ScalePx(width),ScalePx(height));
            Controls.Add(c);
        }
        internal QuickPanel(RecorderForm owner,Point point){
            density=owner.dpi;
            try{
                uint x,y;
                if(GetDpiForMonitor(MonitorFromPoint(point,2),0,out x,out y)==0 && x>0)density=(int)x;
            }catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
            AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.None;
            ShowInTaskbar=false;TopMost=true;StartPosition=FormStartPosition.Manual;
            Text="寸眸 · 托盘控制";
            Icon=owner.Icon;
            if(owner.testFolder!=null)Opacity=0;
            BackColor=Color.White;ForeColor=Ink;DoubleBuffered=true;
            Font=body=new Font("Microsoft YaHei UI",ScalePx(14),FontStyle.Regular,GraphicsUnit.Pixel);
            clock.Font=clockFont=new Font("Segoe UI Semibold",ScalePx(20),FontStyle.Regular,GraphicsUnit.Pixel);
            bool idle=Idle=owner.session==null;
            var finish=new ActionButton(idle?ActionButton.Symbol.Record:ActionButton.Symbol.Stop){
                Text=idle?"开始录制":"停止并保存",Enabled=idle?owner.start.Enabled:owner.stop.Enabled
            };
            var restore=new Button{Text="主窗口",FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,ForeColor=Muted};
            restore.FlatAppearance.BorderSize=0;
            restore.Click+=(s,e)=>owner.RestoreWindow();
            if(idle){
                clock.Text="寸眸";
                state.Text=(owner.monitors.SelectedIndex<0?"无屏幕":owner.screens[owner.monitors.SelectedIndex].Primary?"主屏":"屏幕 "+(owner.monitors.SelectedIndex+1))+"  ·  "+(owner.quality.SelectedIndex==1?"原始":owner.quality.SelectedIndex==2?"720p":"1080p");
                state.TextAlign=ContentAlignment.MiddleRight;state.ForeColor=Muted;state.AutoEllipsis=true;
                toggle.Text="打开软件";toggle.Glyph=ActionButton.Symbol.None;
                toggle.Click+=(s,e)=>owner.RestoreWindow();
                finish.Click+=(s,e)=>{
                    owner.DismissPanel();
                    if(owner.session==null && owner.start.Enabled)owner.StartRecording();
                };
            }else{
                toggle.Click+=(s,e)=>owner.PauseResume();
                finish.Click+=(s,e)=>owner.StopRecording();
            }
            ClientSize=new Size(ScalePx(278),ScalePx(106));
            PlaceItem(clock,13,9,94,34);
            if(idle){
                PlaceItem(state,105,10,160,32);
                restore.Dispose();
            }else{
                PlaceItem(state,109,10,76,32);
                PlaceItem(restore,190,10,76,32);
            }
            PlaceItem(toggle,14,52,105,40);
            PlaceItem(finish,129,52,135,40);
            var screen=Screen.FromPoint(point).WorkingArea;
            int left=Math.Max(screen.Left,Math.Min(point.X-Width/2,screen.Right-Width));
            int top=point.Y-Height-ScalePx(13);
            if(top<screen.Top)top=point.Y+ScalePx(13);
            Location=new Point(left,Math.Max(screen.Top,Math.Min(top,screen.Bottom-Height)));
        }
        internal void Sync(TimeSpan time,bool paused){
            clock.Text=time.ToString(@"hh\:mm\:ss");
            state.Text=paused?"已暂停":"录制中";
            state.ForeColor=paused?Color.DarkGoldenrod:ActionButton.Red;
            toggle.Glyph=paused?ActionButton.Symbol.Resume:ActionButton.Symbol.Pause;
            toggle.Text=paused?"继续":"暂停";
        }
        protected override bool ShowWithoutActivation{get{return true;}}
        protected override CreateParams CreateParams{
            get{var cp=base.CreateParams;cp.ExStyle|=0x08000080;return cp;} // NOACTIVATE | TOOLWINDOW
        }
        protected override void WndProc(ref Message m){
            if(m.Msg==0x21){m.Result=(IntPtr)3;return;} // MA_NOACTIVATE: still deliver clicks
            base.WndProc(ref m);
        }
        protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);Native.Exclude(Handle);}
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);
            ControlPaint.DrawBorder(e.Graphics,ClientRectangle,Color.FromArgb(193,202,213),ButtonBorderStyle.Solid);
        }
        protected override void Dispose(bool disposing){
            base.Dispose(disposing);
            if(disposing){clockFont.Dispose();body.Dispose();}
        }
    }
}
