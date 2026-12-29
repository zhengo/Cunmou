using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed partial class RecorderForm {
    // Keep the notification icon at shell DPI, independent of the window monitor.
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern IntPtr FindWindow(string className,string title);
    [DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr hwnd,int msg,IntPtr w,IntPtr l);
    const int WM_SETICON=0x80;
    Icon titleMark,taskMark,trayMark;
    string markState;
    // Let the user see Stop even when the encoder finalizes immediately.
    // This one-shot UI timer never delays saving or the next recording.
    System.Windows.Forms.Timer stoppedPulse;
    void ConfirmStop(){
        if(tray==null || !tray.Visible)return;
        if(stoppedPulse==null){
            stoppedPulse=new System.Windows.Forms.Timer{Interval=1200};
            stoppedPulse.Tick+=(s,e)=>{stoppedPulse.Stop();RefreshMarks();};
        }
        stoppedPulse.Stop();
        stoppedPulse.Start();
    }
    int markDpi,shellDpi;

    int ShellDpi(){
        try{
            IntPtr shell=FindWindow("Shell_TrayWnd",null);
            if(shell!=IntPtr.Zero){
                int scale=(int)GetDpiForWindow(shell);
                if(scale>0)return scale;
            }
        }catch(EntryPointNotFoundException){}
        return dpi>0?dpi:96;
    }
    static Icon ReadMark(string state,int size){
        using(var data=typeof(RecorderForm).Assembly.GetManifestResourceStream(state+".ico")){
            if(data==null)throw new InvalidDataException("缺少寸眸图标资源。");
            return new Icon(data,size,size);
        }
    }
    void SetTitleMark(){
        if(IsHandleCreated && titleMark!=null)
            SendMessage(Handle,WM_SETICON,IntPtr.Zero,titleMark.Handle);
    }
    void RefreshMarks(){
        string state=session==null || stopping?"idle":session.Paused?"paused":"recording";
        if(stoppedPulse!=null && (compressing || (session!=null && !stopping)))stoppedPulse.Stop();
        bool stopped=stopping || (stoppedPulse!=null && stoppedPulse.Enabled);
        string trayState=stopped?"stopped":state;
        int shell=ShellDpi();
        if(trayState==markState && markDpi==dpi && shellDpi==shell)return;
        var oldTitle=titleMark;var oldTask=taskMark;var oldTray=trayMark;
        titleMark=ReadMark(state,Px(16));
        taskMark=ReadMark(state,Px(32));
        int pixels=(16*shell+48)/96;
        trayMark=ReadMark("tray-"+trayState,pixels);
        markState=trayState;markDpi=dpi;shellDpi=shell;
        Icon=taskMark;
        SetTitleMark();
        if(tray!=null)tray.Icon=trayMark;
        if(oldTitle!=null)oldTitle.Dispose();
        if(oldTask!=null)oldTask.Dispose();
        if(oldTray!=null)oldTray.Dispose();
    }
    void DisposeMarks(){
        if(stoppedPulse!=null){stoppedPulse.Dispose();stoppedPulse=null;}
        if(titleMark!=null){titleMark.Dispose();titleMark=null;}
        if(taskMark!=null){taskMark.Dispose();taskMark=null;}
        if(trayMark!=null){trayMark.Dispose();trayMark=null;}
    }
}
