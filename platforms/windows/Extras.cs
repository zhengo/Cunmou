using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

internal sealed partial class RecorderForm {
    readonly CheckBox keys=new CheckBox{Text="快捷键提示"};
    readonly CheckBox stay=new CheckBox{Text="关闭到托盘",Checked=true};
    readonly ProgressBar bar=new ImmediateBar{Visible=false,AccessibleName="视频压缩进度"};
    readonly Label stage=Caption("正在压缩");
    readonly Label percent=Caption("0%");
    NotifyIcon tray;
    ContextMenuStrip menu;
    ToolStripMenuItem trayPause,trayStop;
    bool quitting,notified;
    int maxProgress;
    static readonly string setting=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LocalScreenRecorder","close-to-tray.txt");

    internal static void Launch() {
        bool first;
        using(var restore=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\LocalScreenRecorder.Native.Open.6AA7236B",out first)){
            if(!first){restore.Set();return;}
            using(var form=new RecorderForm()){
                var handle=form.Handle;
                var wait=ThreadPool.RegisterWaitForSingleObject(restore,delegate {
                    try{form.BeginInvoke(new Action(form.RestoreWindow));}catch(InvalidOperationException){}
                },null,Timeout.Infinite,false);
                try{Application.Run(form);}finally{wait.Unregister(null);}
            }
        }
    }
    void InitExtras(){
        Icon=Icon.ExtractAssociatedIcon(typeof(RecorderForm).Assembly.Location)??SystemIcons.Application;
        tips.SetToolTip(keys,"录制时左上角显示常用 Ctrl 组合、方向键和功能键。普通文字、数字和输入框不显示。");
        tips.SetToolTip(stay,"点 × 收到系统托盘。右键托盘图标可完全退出。");
        stage.BackColor=percent.BackColor=Footer;
        percent.TextAlign=ContentAlignment.MiddleRight;
        percent.ForeColor=Color.FromArgb(0,112,69);
        stage.Visible=percent.Visible=false;
        SetupTrayTimers();
        if(testFolder!=null)return;
        try{if(File.Exists(setting))stay.Checked=File.ReadAllText(setting)!="0";}catch(IOException){}catch(UnauthorizedAccessException){}
        tray=new NotifyIcon{Icon=Icon,Text="",Visible=stay.Checked};
        tray.MouseMove+=(s,e)=>OverIcon(Cursor.Position,Environment.TickCount);
        tray.MouseDown+=(s,e)=>{
            DismissPanel();
            if(e.Button==MouseButtons.Right && menu==null)CreateTrayMenu();
        };
        tray.MouseClick+=(s,e)=>{if(e.Button==MouseButtons.Left)RestoreWindow();};
        stay.CheckedChanged+=(s,e)=>{
            DismissPanel();
            tray.Visible=stay.Checked;
            try{Directory.CreateDirectory(Path.GetDirectoryName(setting));File.WriteAllText(setting,stay.Checked?"1":"0");}
            catch(IOException){SetStatus("仅本次生效");}catch(UnauthorizedAccessException){SetStatus("仅本次生效");}
        };
    }
    void CreateTrayMenu(){
        menu=new ContextMenuStrip();
        menu.Items.Add("打开本地录屏",null,(s,e)=>RestoreWindow());
        trayPause=new ToolStripMenuItem("暂停录制",null,(s,e)=>PauseResume());
        trayStop=new ToolStripMenuItem("停止并保存",null,(s,e)=>StopRecording());
        menu.Items.Add(trayPause);menu.Items.Add(trayStop);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("退出",null,(s,e)=>{quitting=true;Close();if(!IsDisposed)quitting=false;});
        tray.ContextMenuStrip=menu;
        UpdateTrayMenu();
    }
    void UpdateTrayMenu(){
        if(menu==null)return;
        trayPause.Enabled=pause.Enabled;
        trayPause.Text=pause.Text;
        trayStop.Enabled=stop.Enabled;
    }
    void RestoreWindow(){
        if(IsDisposed || Disposing)return;
        idleTimer.Stop();DismissPanel();
        Show();WindowState=FormWindowState.Normal;Activate();
    }
    void ClosingWindow(object sender,FormClosingEventArgs e){
        if(tray!=null && stay.Checked && !quitting && !closingAfterSave && e.CloseReason==CloseReason.UserClosing){
            e.Cancel=true; DismissPanel(); Hide(); ScheduleIdle();
            if(!notified || session!=null || compressing){
                tray.ShowBalloonTip(2500,"本地录屏",session!=null?"录制任务仍在进行，右键托盘图标可停止并保存。":
                    compressing?"正在后台压缩，点击图标查看进度。":"已收到托盘，点击图标恢复，右键可退出。",ToolTipIcon.Info);
                notified=true;
            }
            return;
        }
        if(compressing){e.Cancel=true;closingAfterSave=true;return;}
        if(session==null)return;
        e.Cancel=true;
        if(stopping){closingAfterSave=true;return;}
        RestoreWindow();
        if(MessageBox.Show(this,"先停止并保存当前录像，再退出？","正在录屏",MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes){
            closingAfterSave=true;StopRecording();
        }
    }
    void UpdateExtras(bool ready){
        keys.Enabled=ready;
        timer.Enabled=session!=null && !stopping && !session.Paused;
        bar.Visible=stage.Visible=percent.Visible=compressing;
        recent.Visible=fileLabel.Visible=open.Visible=compress.Visible=!compressing;
        if(!CanHover || session==null || (quick!=null && quick.Idle))DismissPanel();
        else if(quick!=null)quick.Sync(session.Elapsed,session.Paused);
        if(ready && IsHandleCreated)ScheduleIdle();else idleTimer.Stop();
        UpdateTrayMenu();
    }
    void UpdateProgress(int value,bool checking){
        if(!compressing)return;
        stage.Text=checking?"检查视频完整性":"正在压缩视频";
        if(value<0){
            bar.Style=ProgressBarStyle.Marquee;
            percent.Text="处理中…";
        }else{
            maxProgress=Math.Max(maxProgress,Math.Min(value,100));
            bar.Style=ProgressBarStyle.Continuous;
            bar.Value=maxProgress;
            percent.Text=maxProgress+"%";
        }
        bar.Invalidate();
        if(tray!=null)tray.Text="本地录屏 · "+stage.Text+" "+percent.Text;
    }
    void ReleaseExtras(){
        DismissPanel();hoverTimer.Dispose();idleTimer.Dispose();
        if(tray!=null){tray.Visible=false;tray.Dispose();tray=null;}
        if(menu!=null){menu.Dispose();menu=null;}
    }
}

internal sealed class ImmediateBar : ProgressBar {
    internal ImmediateBar(){
        SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint,true);
    }
    protected override void OnPaint(PaintEventArgs e){
        e.Graphics.Clear(Color.FromArgb(211,222,232));
        if(Style==ProgressBarStyle.Marquee){
            using(var fill=new System.Drawing.Drawing2D.HatchBrush(System.Drawing.Drawing2D.HatchStyle.WideDownwardDiagonal,
                Color.FromArgb(12,134,118),Color.FromArgb(85,185,169))) e.Graphics.FillRectangle(fill,ClientRectangle);
        }else{
            using(var fill=new SolidBrush(Color.FromArgb(0,142,117)))
                e.Graphics.FillRectangle(fill,0,0,ClientSize.Width*Value/Maximum,ClientSize.Height);
        }
    }
}
