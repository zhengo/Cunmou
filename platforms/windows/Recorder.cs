using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal static class Program {
    [STAThread]
    static int Main(string[] args) {
        if (args.Length == 2 && args[0] == "--self-test") return SelfTest(args[1]);
        Native.Dpi();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if(args.Length==2 && args[0]=="--gui-self-test") {
            var form=new RecorderForm(args[1]);
            Application.Run(form);
            return form.TestExit;
        }
        Application.Run(new RecorderForm());
        return 0;
    }
    static int SelfTest(string dir) {
        Directory.CreateDirectory(dir);
        string report = Path.Combine(dir, "self-test.txt");
        string video = Path.Combine(dir, "synthetic.mp4");
        try {
            if (File.Exists(video)) File.Delete(video);
            using (var session = new Session(video, new Rectangle(0,0,320,180), new Size(320,180), false, false, 30, 19, true)) {
                session.Start();
                if (!SpinWait.SpinUntil(() => session.Frames >= 6 || session.Job.IsCompleted, 8000)) throw new Exception("No encoded frames.");
                if (session.Job.IsCompleted) session.Job.GetAwaiter().GetResult();
                Thread.Sleep(300); session.Pause();
                Thread.Sleep(100);
                long before = session.Frames;
                Thread.Sleep(850);
                if (session.Frames != before || !session.Paused) throw new Exception("Frames were emitted while paused.");
                session.Resume(); Thread.Sleep(540);
                if (session.Frames <= before || session.Paused) throw new Exception("Did not resume.");
                session.Stop();
                if (!session.Job.Wait(15000)) throw new Exception("Finalization timeout.");
                if (!File.Exists(video) || new FileInfo(video).Length < 1000 || File.Exists(session.Temporary)) throw new Exception("Final MP4 missing.");
                var open = RecorderForm.MakeOpenCommand(video);
                if (!open.UseShellExecute || open.FileName != video) throw new Exception("Open command mismatch.");
                File.WriteAllText(report,"PASS: start, pause (no frames), resume, stop, finalize, open-command configuration; frames="+session.Frames,Encoding.UTF8);
            }
            return 0;
        } catch (Exception e) { File.WriteAllText(report,e.ToString(),Encoding.UTF8); return 2; }
    }
}

internal sealed class RecorderForm : Form {
    readonly ComboBox monitors = new ComboBox(), quality = new ComboBox();
    readonly CheckBox pointer = new CheckBox(), clicks = new CheckBox();
    readonly Button choose = new Button(), start = new Button(), pause = new Button(), stop = new Button(), open = new Button(), compress = new Button();
    readonly Label status = new Label(), folderLabel = new Label();
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    readonly Screen[] screens = Screen.AllScreens;
    string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "本地录屏");
    string latest, compressed;
    Session session;
    bool closingAfterSave, stopping, compressing;
    readonly string testFolder;
    Exception testFault;
    string testOpened;
    internal int TestExit=3;
    public RecorderForm(string syntheticFolder=null) {
        testFolder=syntheticFolder;
        if(testFolder!=null){folder=testFolder;ShowInTaskbar=false;Opacity=0;}
        Text = "本地录屏"; ClientSize = new Size(520, 280); MinimumSize = new Size(535,320);
        StartPosition = FormStartPosition.CenterScreen; AutoScaleMode = AutoScaleMode.Dpi;
        Font=new Font("Microsoft YaHei UI",10f); FormBorderStyle=FormBorderStyle.FixedDialog; MaximizeBox=false;
        var title=new Label{Text="本地录屏",Font=new Font(Font,FontStyle.Bold),AutoSize=true,Left=20,Top=16};
        var info=new Label{Text="仅录当前选择的屏幕。文件保存在本机，不录声音。",Left=20,Top=43,AutoSize=true};
        var lbl=new Label{Text="屏幕",Left=20,Top=79,AutoSize=true};
        var qlb=new Label{Text="清晰度",Left=274,Top=79,AutoSize=true};
        Controls.AddRange(new Control[]{title,info,lbl,qlb});
        monitors.SetBounds(65,74,192,28); monitors.DropDownStyle=ComboBoxStyle.DropDownList;
        for(int i=0;i<screens.Length;i++) monitors.Items.Add((screens[i].Primary?"主屏 ":"屏幕 "+(i+1)+" ")+screens[i].Bounds.Width+"×"+screens[i].Bounds.Height);
        monitors.SelectedIndex = Array.FindIndex(screens,s=>s.Primary); if(monitors.SelectedIndex<0 && screens.Length>0) monitors.SelectedIndex=0;
        quality.SetBounds(338,74,160,28); quality.DropDownStyle=ComboBoxStyle.DropDownList;
        quality.Items.AddRange(new object[]{"清晰 · 1080p 30帧","原始分辨率 · 30帧","较小 · 720p 24帧"}); quality.SelectedIndex=0;
        pointer.Text="显示鼠标"; pointer.Checked=true; pointer.SetBounds(20,115,108,26);
        clicks.Text="点击光圈"; clicks.SetBounds(137,115,108,26);
        pointer.CheckedChanged+=(s,e)=>{if(!pointer.Checked) clicks.Checked=false; clicks.Enabled=pointer.Checked && session==null;};
        choose.Text="保存位置…"; choose.SetBounds(20,153,112,30); choose.Click+=(s,e)=>ChooseFolder();
        folderLabel.SetBounds(144,158,350,25); folderLabel.AutoEllipsis=true;
        Configure(start,"开始录制",20,197,112,StartRecording);
        Configure(pause,"暂停录制",142,197,112,PauseResume);
        Configure(stop,"停止并保存",264,197,112,StopRecording);
        Configure(open,"打开最近录像",386,197,114,OpenLatest);
        Configure(compress,"一键压缩",20,239,112,CompressRecording); status.SetBounds(142,246,357,26); status.AutoEllipsis=true;
        Controls.AddRange(new Control[]{monitors,quality,pointer,clicks,choose,folderLabel,start,pause,stop,open,compress,status});
        folderLabel.Text=folder; FindRecent(); RefreshControls(); status.Text="就绪";
        timer.Interval=250; timer.Tick+=(s,e)=>{ if(session!=null && !stopping && !session.Job.IsCompleted) ShowLive(); };
        timer.Start();
        if(testFolder!=null) Shown+=async (sender,args)=>await ExerciseButtons();
        FormClosing+=(s,e)=>{if(compressing){e.Cancel=true;closingAfterSave=true;return;} if(session==null)return; e.Cancel=true; if(stopping){closingAfterSave=true;return;}
            if(MessageBox.Show(this,"先停止并保存当前录像，再退出？","正在录屏",MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes){closingAfterSave=true;StopRecording();}};
    }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.Exclude(Handle); }
    void Configure(Button b,string text,int x,int y,int width,Action action) {b.Text=text; b.SetBounds(x,y,width,34); b.Click+=(s,e)=>action();}
    void FindRecent() { compressed=null;
        try { if(Directory.Exists(folder)) {
            var dir=new DirectoryInfo(folder); var v=Array.FindAll(dir.GetFiles("录屏-*.mp4"), f=>!f.Name.EndsWith(".partial.mp4",StringComparison.OrdinalIgnoreCase) && !f.Name.Contains("-压缩"));
            Array.Sort(v,(a,b)=>b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc)); latest=v.Length==0?null:v[0].FullName;
        } else latest=null; } catch {latest=null;}
    }
    void ChooseFolder(){using(var d=new FolderBrowserDialog()){d.Description="选择录像保存位置"; if(Directory.Exists(folder))d.SelectedPath=folder;
        if(d.ShowDialog(this)==DialogResult.OK){folder=d.SelectedPath;folderLabel.Text=folder;FindRecent();RefreshControls();}}}
    void RefreshControls() {
        bool ready=session==null&&!compressing;
        start.Enabled=ready && monitors.SelectedIndex>=0; pause.Enabled=session!=null&&!stopping; stop.Enabled=session!=null&&!stopping; compress.Enabled=ready;
        open.Enabled=ready && File.Exists(compressed??latest); choose.Enabled=ready; monitors.Enabled=ready; quality.Enabled=ready;
        pointer.Enabled=ready; clicks.Enabled=ready && pointer.Checked;
        pause.Text=session!=null && session.Paused?"继续录制":"暂停录制";
    }
    async void StartRecording() {
        if(session!=null || compressing || monitors.SelectedIndex<0)return;
        Session current=null;
        try {
            Directory.CreateDirectory(folder);
            Rectangle bounds=screens[monitors.SelectedIndex].Bounds; int q=quality.SelectedIndex;
            double scale=q==1?1:Math.Min(1,Math.Min((q==2?1280.0:1920.0)/bounds.Width,(q==2?720.0:1080.0)/bounds.Height));
            Size size=new Size(Math.Max(2,((int)(bounds.Width*scale))&~1),Math.Max(2,((int)(bounds.Height*scale))&~1));
            string stamp=DateTime.Now.ToString("yyyyMMdd-HHmmss-fff",System.Globalization.CultureInfo.InvariantCulture);
            string path=Path.Combine(folder,"录屏-"+stamp+".mp4");
            if(testFolder!=null){bounds=new Rectangle(0,0,320,180);size=bounds.Size;}
            current=new Session(path,bounds,size,pointer.Checked,clicks.Checked,q==2?24:30,q==2?24:19,testFolder!=null);
            session=current; current.Start(); RefreshControls(); ShowLive();
            string completed=await current.Job;
            latest=completed; compressed=null; status.Text="已保存："+Path.GetFileName(completed);
        } catch(Exception e) {
            status.Text="录制未完成";
            if(testFolder!=null)testFault=e;
            else MessageBox.Show(this,e.GetBaseException().Message,"录制未完成",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            closingAfterSave=false;
        } finally {
            if(current!=null)current.Dispose(); session=null; stopping=false; RefreshControls();
            if(closingAfterSave) Close();
        }
    }
    void ShowLive() { var t=session.Elapsed; status.Text=(session.Paused?"已暂停 ":"● 正在录制 ")+t.ToString(@"hh\:mm\:ss"); }
    void PauseResume() {if(session==null || stopping)return; if(session.Paused)session.Resume();else session.Pause(); RefreshControls(); ShowLive();}
    void StopRecording() {if(session==null || stopping)return; stopping=true; session.Stop(); RefreshControls(); status.Text="正在保存 MP4…";}
    async void CompressRecording() {
        if(session!=null||compressing)return;
        string input=latest;
        if(!File.Exists(input)) {
            using(var picker=new OpenFileDialog{Filter="MP4 视频|*.mp4",CheckFileExists=true,Multiselect=false,Title="选择要压缩的 MP4"}) {
                if(picker.ShowDialog(this)!=DialogResult.OK)return;
                input=picker.FileName;
            }
        }
        try {
            compressing=true; RefreshControls(); status.Text="正在压缩并检查视频…";
            var result=await Task.Run(()=>Compressor.Run(input));
            if(result.File==null){status.Text="未变小，保留原片。";return;}
            compressed=result.File;
            status.Text=String.Format("已压缩：{0} → {1}（减小 {2:0}%）", SizeText(result.Before),SizeText(result.After),100.0*(result.Before-result.After)/result.Before);
        } catch(Exception e) {
            status.Text="压缩未完成，原片保留。";
            if(testFolder!=null)testFault=e;
            else MessageBox.Show(this,e.GetBaseException().Message,"压缩未完成",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        } finally {compressing=false;RefreshControls();if(closingAfterSave)Close();}
    }
    static string SizeText(long size){return size<1048576 ? (size/1024.0).ToString("0.#")+" KB" : (size/1048576.0).ToString("0.##")+" MB"; }
    async Task ExerciseButtons() {
        string report=Path.Combine(testFolder,"gui-self-test.txt");
        try {
            Check(start.Enabled&&!pause.Enabled&&!stop.Enabled,"idle controls");
            start.PerformClick();
            for(int i=0;i<80 && (session==null || session.Frames<6) && testFault==null;i++)await Task.Delay(100);
            Check(testFault==null && session!=null && session.Frames>=6 && !start.Enabled && pause.Enabled && stop.Enabled,"record");
            pause.PerformClick(); Check(session.Paused && pause.Text=="继续录制","pause");
            await Task.Delay(150); long frames=session.Frames;
            await Task.Delay(650); Check(session.Frames==frames,"pause frame count");
            pause.PerformClick(); await Task.Delay(500); Check(!session.Paused && session.Frames>frames,"resume");
            stop.PerformClick(); Check(stopping && !stop.Enabled,"stop/finalizing");
            for(int i=0;i<150 && session!=null;i++)await Task.Delay(100);
            Check(testFault==null && session==null && start.Enabled && open.Enabled && File.Exists(latest),"saved file and controls");
            open.PerformClick();Check(testOpened==latest,"open recording button");
            latest=Path.Combine(testFolder,"compression-fixture.mp4");
            if(File.Exists(latest)){
                long original=new FileInfo(latest).Length;
                compress.PerformClick(); Check(compressing&&!start.Enabled,"compression running");
                for(int i=0;i<200 && compressing;i++)await Task.Delay(100);
                Check(testFault==null&&!compressing&&compressed!=null&&new FileInfo(compressed).Length<original&&new FileInfo(latest).Length==original,"compression and preservation");
                open.PerformClick(); Check(testOpened==compressed,"open compressed output");
            }
            File.WriteAllText(report,"PASS: normal WinForms button handlers: record, pause, resume, stop/save, compress, and dispatch to Open; synthetic input only.",Encoding.UTF8);
            TestExit=0;
        } catch(Exception e) {File.WriteAllText(report,e.ToString()+Environment.NewLine+testFault,Encoding.UTF8);}
        finally {if(session!=null){closingAfterSave=true;StopRecording();}else Close();}
    }
    static void Check(bool ok,string name){if(!ok)throw new InvalidOperationException("GUI self-test: "+name);}
    internal static ProcessStartInfo MakeOpenCommand(string file) { return new ProcessStartInfo(file){UseShellExecute=true}; }
    void OpenLatest() { try { if(!File.Exists(compressed??latest)){FindRecent();RefreshControls();return;} var command=MakeOpenCommand(compressed??latest); if(testFolder!=null)testOpened=command.FileName; else Process.Start(command); }
        catch(Exception e) { MessageBox.Show(this,e.Message,"无法打开录像",MessageBoxButtons.OK,MessageBoxIcon.Information); } }
}

internal sealed class Session : IDisposable {
    readonly string file;
    internal readonly string Temporary;
    readonly Rectangle bounds;
    readonly Size size;
    readonly bool pointer, clicks, synthetic;
    readonly int fps, crf;
    readonly object gate=new object();
    readonly Stopwatch active=new Stopwatch();
    readonly ManualResetEventSlim wake=new ManualResetEventSlim(false);
    bool paused, stopping; long frames;
    internal Task<string> Job {get;private set;}
    internal bool Paused {get{lock(gate)return paused;}}
    internal long Frames {get{return Interlocked.Read(ref frames);}}
    internal TimeSpan Elapsed {get{lock(gate)return active.Elapsed;}}
    internal Session(string path, Rectangle bounds, Size size, bool pointer, bool clicks, int fps, int crf, bool synthetic) {
        file=path; Temporary=Path.ChangeExtension(path,"partial.mp4"); this.bounds=bounds; this.size=size;
        this.pointer=pointer;this.clicks=clicks;this.fps=fps;this.crf=crf;this.synthetic=synthetic;
    }
    internal void Start(){if(Job!=null)throw new InvalidOperationException("本次录制已启动。");Job=Task.Factory.StartNew<string>(Run,CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default);}
    internal void Pause(){lock(gate){if(stopping||paused)return;paused=true;active.Stop();}wake.Set();}
    internal void Resume(){lock(gate){if(stopping||!paused)return;paused=false;active.Start();}wake.Set();}
    internal void Stop(){lock(gate){stopping=true;active.Stop();}wake.Set();}
    public void Dispose(){if(Job==null || Job.IsCompleted)wake.Dispose();}
    internal static string Encoder(){
        string nearby=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ffmpeg.exe");
        if(File.Exists(nearby))return nearby;
        var path=Environment.GetEnvironmentVariable("PATH")??"";
        foreach(var p in path.Split(Path.PathSeparator))try {
            if(string.IsNullOrWhiteSpace(p))continue; string f=Path.Combine(p.Trim().Trim('"'),"ffmpeg.exe"); if(File.Exists(f))return f;
        }catch(ArgumentException){}
        throw new FileNotFoundException("未找到 FFmpeg。请把 ffmpeg.exe 放到本程序旁边，或加入 PATH。");
    }
    string Run(){
        var err=new StringBuilder();
        var cli="-hide_banner -loglevel error -nostdin -n -f rawvideo -pixel_format bgr0 -video_size "+size.Width+"x"+size.Height+" -framerate "+fps+
            " -i pipe:0 -an -c:v libx264 -threads 4 -preset ultrafast -crf "+crf+" -pix_fmt yuv420p -movflags +faststart \""+Temporary+"\"";
        using(var p=new Process()){
            p.StartInfo=new ProcessStartInfo(Encoder(),cli){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardError=true};
            p.ErrorDataReceived+=(s,e)=>{if(e.Data!=null)lock(err){if(err.Length<3000)err.AppendLine(e.Data);}};
            p.Start();p.BeginErrorReadLine();
            try {
                using(var input=p.StandardInput.BaseStream)
                using(var full=new Bitmap(bounds.Width,bounds.Height,PixelFormat.Format32bppRgb))
                using(var canvas=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppRgb))
                using(var gFull=Graphics.FromImage(full))
                using(var g=Graphics.FromImage(canvas))
                using(var ring=new Pen(Color.FromArgb(240,255,185,0),4f)){
                    byte[] pixels=new byte[size.Width*size.Height*4]; var area=new Rectangle(Point.Empty,size);
                    long prevCapture=-100; bool left=false,right=false; long clicked=-500;
                    lock(gate){if(!paused&&!stopping)active.Start();}
                    while(true){
                        bool isPaused; long ms;
                        lock(gate){if(stopping)break;isPaused=paused;ms=active.ElapsedMilliseconds;}
                        if(isPaused){wake.Wait(150);wake.Reset();continue;}
                        long next=Frames;
                        long due=ms*fps/1000;
                        if(next>due){wake.Wait((int)Math.Max(1, Math.Min(33,(next*1000+fps-1)/fps-ms))); wake.Reset();continue;}
                        // Under transient encoder pressure retain timeline using the newest frame without recapturing all old slots.
                        if(prevCapture!=due){
                            if(synthetic) {
                                g.Clear((due/6)%2==0?Color.RoyalBlue:Color.Teal);
                                g.FillEllipse(Brushes.Gold,(int)(due*5%(size.Width-24)),55,24,24);
                            } else {
                                gFull.CopyFromScreen(bounds.Location,Point.Empty,bounds.Size,CopyPixelOperation.SourceCopy|CopyPixelOperation.CaptureBlt);
                                if(pointer){Point at; if(Native.DrawCursor(gFull,bounds,out at) && clicks) {
                                    bool l=Native.Left(),r=Native.Right(); if(l&&!left||r&&!right)clicked=ms; left=l;right=r;
                                    if(ms-clicked<270)gFull.DrawEllipse(ring,at.X-17,at.Y-17,34,34);
                                }}
                                g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.Bilinear;
                                g.DrawImage(full,area,new Rectangle(Point.Empty,bounds.Size),GraphicsUnit.Pixel);
                            }
                            var d=canvas.LockBits(area,ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
                            try{if(d.Stride==size.Width*4)Marshal.Copy(d.Scan0,pixels,0,pixels.Length);else for(int row=0;row<size.Height;row++)Marshal.Copy(IntPtr.Add(d.Scan0,row*d.Stride),pixels,row*size.Width*4,size.Width*4);}
                            finally{canvas.UnlockBits(d);}
                            prevCapture=due;
                        }
                        if(due-next>fps*3)throw new IOException("编码速度不足。请选「较小 · 720p 24帧」重试。");
                        lock(gate){if(stopping)break;if(paused)continue;}
                        input.Write(pixels,0,pixels.Length);Interlocked.Increment(ref frames);
                    }
                }
                if(!p.WaitForExit(45000)) {p.Kill();throw new IOException("视频封装超时，未生成正式文件。");}
                p.WaitForExit();
                if(p.ExitCode!=0||Frames==0||!File.Exists(Temporary)||new FileInfo(Temporary).Length<128){
                    string detail;lock(err){detail=err.ToString().Trim();}
                    throw new IOException(Frames==0&&p.ExitCode==0?"录制太短，没有可保存画面。":"FFmpeg 未能生成可用录像。"+(detail.Length>0?Environment.NewLine+detail:""));
                }
                File.Move(Temporary,file);return file;
            } catch(Exception e) {
                string detail; lock(err){detail=err.ToString().Trim();}
                if(File.Exists(Temporary))detail+=(detail.Length>0?Environment.NewLine:"")+"未完成的文件保留在："+Temporary;
                throw new IOException(e.Message+(detail.Length>0?Environment.NewLine+detail:""),e);
            } finally {try{if(!p.HasExited && !p.WaitForExit(1500))p.Kill();}catch(InvalidOperationException){}}
        }
    }
}

internal static class Native {
    [StructLayout(LayoutKind.Sequential)] struct Pt {public int X,Y;}
    [StructLayout(LayoutKind.Sequential)] struct CursorInfo {public int Size, Flags;public IntPtr Cursor;public Pt Screen;}
    [StructLayout(LayoutKind.Sequential)] struct IconInfo{public int Icon,X,Y;public IntPtr Mask,Color;}
    [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CursorInfo c);
    [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr ico,out IconInfo i);
    [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr dc,int x,int y,IntPtr ico,int w,int h,int step,IntPtr brush,int flags);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr c);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h,uint affinity);
    internal static void Dpi(){try{if(!SetProcessDpiAwarenessContext(new IntPtr(-4)))SetProcessDPIAware();}catch(EntryPointNotFoundException){SetProcessDPIAware();}}
    internal static void Exclude(IntPtr h){try{SetWindowDisplayAffinity(h,0x11);}catch(EntryPointNotFoundException){}}
    internal static bool Left(){return (GetAsyncKeyState(1)&0x8000)!=0;}
    internal static bool Right(){return (GetAsyncKeyState(2)&0x8000)!=0;}
    internal static bool DrawCursor(Graphics g,Rectangle b,out Point at){
        at=Point.Empty;
        var c=new CursorInfo{Size=Marshal.SizeOf(typeof(CursorInfo))};
        if(!GetCursorInfo(ref c)||(c.Flags&1)==0||!b.Contains(c.Screen.X,c.Screen.Y))return false;
        IconInfo i;if(!GetIconInfo(c.Cursor,out i))return false;
        at=new Point(c.Screen.X-b.Left,c.Screen.Y-b.Top);
        try{var dc=g.GetHdc();try{return DrawIconEx(dc,at.X-i.X,at.Y-i.Y,c.Cursor,0,0,0,IntPtr.Zero,3);}finally{g.ReleaseHdc(dc);}}
        finally{if(i.Mask!=IntPtr.Zero)DeleteObject(i.Mask);if(i.Color!=IntPtr.Zero)DeleteObject(i.Color);}
    }
}


internal static class Compressor {
    internal sealed class Result { internal string File; internal long Before,After; }
    static string Q(string path) {return "\""+path+"\"";}
    internal static Result Run(string input) {
        var original=new FileInfo(input);
        if(!original.Exists || !input.EndsWith(".mp4",StringComparison.OrdinalIgnoreCase))throw new IOException("请选择一个已有的 MP4。");
        string tag=DateTime.Now.ToString("yyyyMMdd-HHmmss",System.Globalization.CultureInfo.InvariantCulture)+"-"+Guid.NewGuid().ToString("N").Substring(0,6);
        string stem=Path.Combine(original.DirectoryName,Path.GetFileNameWithoutExtension(original.Name)+"-压缩-"+tag);
        string candidate=stem+".partial.mp4", finalFile=stem+".mp4";
        long before=original.Length;
        try {
            RunProcess("-hide_banner -loglevel error -nostdin -n -i "+Q(input)+" -map 0:v:0 -map 0:a? -c:v libx264 -threads 4 -preset slow -crf 23 -pix_fmt yuv420p -c:a copy -movflags +faststart "+Q(candidate));
            long after=new FileInfo(candidate).Length;
            if(after<=0)throw new IOException("未生成有效视频。");
            if(after>=before)return new Result{Before=before,After=after};
            RunProcess("-hide_banner -loglevel error -nostdin -xerror -i "+Q(candidate)+" -map 0:v:0 -map 0:a? -f null NUL");
            File.Move(candidate,finalFile);
            return new Result{File=finalFile,Before=before,After=after};
        } finally {if(File.Exists(candidate))try{File.Delete(candidate);}catch(IOException){}catch(UnauthorizedAccessException){}}
    }
    static void RunProcess(string args) {
        using(var p=new Process()){
            p.StartInfo=new ProcessStartInfo(Session.Encoder(),args){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true};
            var errors=new StringBuilder();
            p.ErrorDataReceived+=(s,e)=>{if(e.Data!=null)lock(errors){if(errors.Length<3500)errors.AppendLine(e.Data);}};
            p.Start();p.BeginErrorReadLine();p.WaitForExit();
            if(p.ExitCode!=0)throw new IOException("FFmpeg 工作失败。"+Environment.NewLine+errors.ToString().Trim());
        }
    }
}