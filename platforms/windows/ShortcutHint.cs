using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Forms;

// Only fixed command names are eligible. No key hook, character conversion, clipboard or history.
internal sealed class ShortcutHint : IDisposable {
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint id,ref GuiInfo info);
    [StructLayout(LayoutKind.Sequential)] struct GuiInfo {
        public int size,flags;
        public IntPtr active,focus,capture,menu,move,caret;
        public int left,top,right,bottom;
    }
    static bool Down(Keys k){return GetAsyncKeyState((int)k)<0;}
    static readonly Keys[] controls={Keys.S,Keys.Z,Keys.Y,Keys.C,Keys.V,Keys.X,Keys.A,Keys.F,Keys.O,Keys.N,Keys.P,Keys.R,Keys.G,Keys.W,Keys.T};
    static readonly Keys[] actions={Keys.Escape,Keys.Up,Keys.Down,Keys.Left,Keys.Right,Keys.Home,Keys.End,Keys.PageUp,Keys.PageDown,Keys.Delete,
        Keys.F1,Keys.F2,Keys.F3,Keys.F4,Keys.F5,Keys.F6,Keys.F7,Keys.F8,Keys.F9,Keys.F10,Keys.F11,Keys.F12};
    static readonly Func<Keys,bool> State=Down;
    internal static string Command(Func<Keys,bool> down) {
        if(down(Keys.Menu)||down(Keys.LWin)||down(Keys.RWin))return null;
        bool ctrl=down(Keys.ControlKey);
        string prefix=(ctrl?"Ctrl + ":"")+(down(Keys.ShiftKey)?"Shift + ":"");
        if(ctrl)foreach(var key in controls)if(down(key))return prefix+key;
        foreach(var key in actions)if(down(key)) {
            string name=key==Keys.Escape?"Esc":key==Keys.PageUp?"PgUp":key==Keys.PageDown?"PgDn":key.ToString();
            return prefix+name;
        }
        return null;
    }
    static bool AllowedFocus() {
        try {
            var element=AutomationElement.FocusedElement;
            if(element==null)return false;
            var password=element.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty,true);
            if(object.Equals(password,true))return false;
            var type=element.Current.ControlType;
            // Standard non-text controls often omit IsPassword. Never allow an Edit, Document,
            // or an unclassified custom input. A native caret also blocks the hint below.
            if(type==ControlType.Custom)return object.Equals(password,false);
            return type==ControlType.Pane || type==ControlType.Window || type==ControlType.Button ||
                   type==ControlType.List || type==ControlType.ListItem || type==ControlType.Tree ||
                   type==ControlType.TreeItem || type==ControlType.TabItem;
        } catch(Exception){return false;}
    }
    readonly Rectangle bounds;
    readonly Font font;
    string last,caption;
    IntPtr focus;
    long until;
    Task<bool> approval;
    bool invalid;
    internal ShortcutHint(Rectangle bounds) {
        this.bounds=bounds;
        font=new Font("Segoe UI",Math.Max(14,Math.Min(36,bounds.Height/55f)),FontStyle.Bold,GraphicsUnit.Pixel);
    }
    internal void Clear(){caption=last=null;invalid=true;until=0;}
    internal void Paint(IntPtr dc,long ms) {
        Present(dc,ms,Command(State));
    }
    internal void Present(IntPtr dc,long ms,string name) {
        bool fresh=name!=null && name!=last;
        last=name;
        if(!fresh && (caption==null || ms>=until))return;
        var info=new GuiInfo{size=Marshal.SizeOf(typeof(GuiInfo))};
        if(!GetGUIThreadInfo(0,ref info)||info.active!=GetForegroundWindow()||info.caret!=IntPtr.Zero ||
           info.focus==IntPtr.Zero || Screen.FromHandle(info.active).Bounds!=bounds){Clear();return;}
        if(fresh){
            if(approval!=null && !approval.IsCompleted){invalid=true;return;}
            caption=name;focus=info.focus;until=ms+1150;invalid=false;
            // Query only the two accessibility flags, off the capture thread. Unknown focus stays hidden.
            approval=Task.Run((Func<bool>)AllowedFocus);
        }
        if(focus!=info.focus)invalid=true;
        if(invalid || approval==null || !approval.IsCompleted || !approval.Result)return;
        using(var graphics=Graphics.FromHdc(dc))Draw(graphics,font,caption);
    }
    internal static void Draw(Graphics graphics,Font font,string command) {
        var s=graphics.MeasureString(command,font);
        float u=font.Size;
        graphics.SmoothingMode=SmoothingMode.AntiAlias;
        using(var bg=new SolidBrush(Color.FromArgb(225,21,28,40)))
            graphics.FillRectangle(bg,u*.7f,u*.7f,s.Width+u,s.Height+u*.5f);
        graphics.FillRectangle(Brushes.Crimson,u*.7f,u*.7f,Math.Max(3,u*.14f),s.Height+u*.5f);
        graphics.DrawString(command,font,Brushes.White,u*1.2f,u*.95f);
    }
    public void Dispose(){font.Dispose();}
}
