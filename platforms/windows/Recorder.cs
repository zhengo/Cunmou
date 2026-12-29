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

[assembly: System.Reflection.AssemblyTitle("寸眸")]
[assembly: System.Reflection.AssemblyProduct("寸眸 cunmou")]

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
        RecorderForm.Launch();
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

internal sealed partial class RecorderForm : Form {
    readonly ComboBox monitors = new ComboBox(), quality = new ComboBox();
    readonly CheckBox pointer = new CheckBox(), clicks = new CheckBox();
    readonly ActionButton start=new ActionButton(ActionButton.Symbol.Record), pause=new ActionButton(ActionButton.Symbol.Pause),
        stop=new ActionButton(ActionButton.Symbol.Stop), choose=new ActionButton(), openFolder=new ActionButton(), open=new ActionButton(), compress=new ActionButton();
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
        BuildInterface(); InitExtras(); FindRecent(); RefreshControls();
        timer.Interval=250; timer.Tick+=(s,e)=>{ if(session!=null && !stopping && !session.Job.IsCompleted) ShowLive(); };
        if(testFolder!=null) Shown+=async (sender,args)=>await ExerciseButtons();
        FormClosing+=ClosingWindow;
    }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.Exclude(Handle); SetTitleMark(); }
    void FindRecent() { compressed=null;
        try { if(Directory.Exists(folder)) {
            var dir=new DirectoryInfo(folder); var v=Array.FindAll(dir.GetFiles("录屏-*.mp4"), f=>!f.Name.EndsWith(".partial.mp4",StringComparison.OrdinalIgnoreCase) && !f.Name.Contains("-压缩"));
            Array.Sort(v,(a,b)=>b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc)); latest=v.Length==0?null:v[0].FullName;
        } else latest=null; } catch {latest=null;}
    }
    void OpenFolder() {
        try {
            var dir=Directory.CreateDirectory(folder);
            var command=MakeOpenCommand(dir.FullName);
            if(testFolder!=null)testOpened=command.FileName;
            else Process.Start(command);
        } catch(Exception e) {
            if(testFolder!=null)testFault=e;
            else MessageBox.Show(this,e.Message,"无法打开保存位置",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }
    }
    void ChooseFolder(){using(var d=new FolderBrowserDialog()){d.Description="选择录像保存位置"; if(Directory.Exists(folder))d.SelectedPath=folder;
        if(d.ShowDialog(this)==DialogResult.OK){folder=d.SelectedPath;FindRecent();RefreshControls();SetStatus("就绪");}}}
    void RefreshControls() {
        bool ready=session==null&&!compressing;
        start.Enabled=ready && monitors.SelectedIndex>=0; pause.Enabled=session!=null&&!stopping; stop.Enabled=session!=null&&!stopping; compress.Enabled=ready;
        open.Enabled=ready && File.Exists(compressed??latest); choose.Enabled=ready; monitors.Enabled=ready; quality.Enabled=ready;
        pointer.Enabled=ready; clicks.Enabled=ready && pointer.Checked;
        bool paused=session!=null && session.Paused;
        pause.Glyph=paused?ActionButton.Symbol.Resume:ActionButton.Symbol.Pause;
        pause.Text=paused?"继续录制":"暂停录制";
        UpdateFiles();UpdateExtras(ready);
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
            current=new Session(path,bounds,size,pointer.Checked,clicks.Checked,q==2?24:30,q==2?24:19,testFolder!=null,keys.Checked);
            session=current; current.Start(); RefreshControls(); ShowLive();
            string completed=await current.Job;
            latest=completed; compressed=null; ConfirmStop(); SetStatus("已保存");
        } catch(Exception e) {
            SetStatus("录制未完成");
            if(testFolder!=null)testFault=e;
            else MessageBox.Show(this,e.GetBaseException().Message,"录制未完成",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            closingAfterSave=false;
        } finally {
            if(current!=null)current.Dispose(); session=null; stopping=false; RefreshControls();
            if(closingAfterSave) Close();
        }
    }
    void ShowLive() {
        var t=session.Elapsed;
        elapsed.Text=t.ToString(@"hh\:mm\:ss");
        string state=session.Paused?"已暂停":session.Frames==0?"正在准备…":"正在录制";
        if(status.Text!=state)SetStatus(state);
    }
    void PauseResume() {if(session==null || stopping)return; if(session.Paused)session.Resume();else session.Pause(); RefreshControls(); ShowLive();}
    void StopRecording() {if(session==null || stopping)return; stopping=true; session.Stop(); RefreshControls(); elapsed.Text=session.Elapsed.ToString(@"hh\:mm\:ss"); SetStatus("正在保存…");}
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
            maxProgress=0;compressing=true; RefreshControls(); SetStatus("正在压缩…");UpdateProgress(0,false);
            var progress=new Progress<int>(value=>UpdateProgress(value>=0?value:-1,value>90 || value==-2));
            var result=await Task.Run(()=>Compressor.Run(input,progress));
            UpdateProgress(100,result.File!=null);
            await Task.Delay(350);
            if(result.File==null){SetStatus("未变小，保留原片");return;}
            compressed=result.File;
            SetStatus("已压缩"); savings=String.Format("{0} → {1} (-{2:0}%)", SizeText(result.Before),SizeText(result.After),100.0*(result.Before-result.After)/result.Before);
        } catch(Exception e) {
            SetStatus("压缩未完成，原片保留");
            if(testFolder!=null)testFault=e;
            else MessageBox.Show(this,e.GetBaseException().Message,"压缩未完成",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        } finally {compressing=false;RefreshControls();if(closingAfterSave)Close();}
    }
    static string SizeText(long size){return size<1048576 ? (size/1024.0).ToString("0.#")+" KB" : (size/1048576.0).ToString("0.##")+" MB"; }
    async Task ExerciseButtons() {
        string report=Path.Combine(testFolder,"gui-self-test.txt");
        try {
            VerifyLayout();
            folder=Path.Combine(testFolder,"空目录 & 测试路径");
            FindRecent();RefreshControls();
            Check(openFolder.Enabled && !open.Enabled,"folder available before the first recording");
            openFolder.PerformClick();
            Check(testFault==null && Directory.Exists(folder) && testOpened==Path.GetFullPath(folder),"open selected folder");
            folder=testFolder;FindRecent();RefreshControls();
            openFolder.PerformClick();
            Check(testOpened==Path.GetFullPath(folder),"open updated folder");
            var iconTest=new Point(Screen.PrimaryScreen.WorkingArea.Right-30,Screen.PrimaryScreen.WorkingArea.Bottom-30);
            Check(!hoverTimer.Enabled,"idle must not poll");
            OverIcon(iconTest,0);CheckHover(iconTest,249);
            Check(quick==null && session==null,"short hover must not open or record");
            CheckHover(iconTest,250);
            Check(quick!=null && quick.Idle && session==null && quick.Controls[2].Text=="打开软件" && quick.Controls[3].Text=="开始录制","idle panel actions");
            ((Button)quick.Controls[2]).PerformClick();
            Check(Visible && quick==null && session==null,"open software only");
            Check(stay.Checked && !keys.Checked && keys.Enabled && start.Enabled&&!pause.Enabled&&!stop.Enabled && status.Text=="就绪","idle controls");
            clicks.Checked=true;
            pointer.Checked=false;
            Check(!clicks.Checked && !clicks.Enabled,"click indicator requires pointer");
            pointer.Checked=true;
            Check(clicks.Enabled,"pointer enables click option");
            OverIcon(iconTest,0);CheckHover(iconTest,250);
            ((Button)quick.Controls[3]).PerformClick();
            Check(quick==null,"dismiss after manual start");
            for(int i=0;i<80 && (session==null || session.Frames<6) && testFault==null;i++)await Task.Delay(100);
            Check(testFault==null && session!=null && session.Frames>=6 && !start.Enabled && pause.Enabled && stop.Enabled,"record");
            OverIcon(iconTest,0);CheckHover(iconTest,249);
            CheckHover(iconTest,899);
            Check(quick==null,"recording must wait 900 ms");
            CheckHover(Point.Empty,899);Check(!hoverTimer.Enabled,"cancel when cursor leaves");
            OverIcon(iconTest,1000);CheckHover(iconTest,1900);
            Check(quick!=null && quick.Visible && Screen.PrimaryScreen.WorkingArea.Contains(quick.Bounds),"panel inside work area");
            CheckHover(Point.Empty,2000);CheckHover(Point.Empty,2400);Check(quick!=null,"cross gap");
            CheckHover(quick.Location,2410);
            ((Button)quick.Controls[3]).PerformClick(); Check(session.Paused && pause.Text=="继续录制" && status.Text=="已暂停","pause");
            await Task.Delay(150); long frames=session.Frames;
            await Task.Delay(650); Check(session.Frames==frames,"pause frame count");
            DismissPanel();OverIcon(iconTest,3000);CheckHover(iconTest,3899);
            Check(quick==null,"pause must wait 900 ms");
            CheckHover(iconTest,3900);
            Check(quick!=null && quick.Controls[3].Text=="继续","paused panel");
            ((Button)quick.Controls[3]).PerformClick(); await Task.Delay(500); Check(!session.Paused && session.Frames>frames && status.Text=="正在录制","resume");
            DismissPanel();OverIcon(iconTest,4000);CheckHover(iconTest,4920);
            CheckHover(Point.Empty,5000);CheckHover(Point.Empty,5600);Check(quick==null,"leave dismisses panel");
            OverIcon(iconTest,6000);CheckHover(iconTest,6950);
            ((Button)quick.Controls[4]).PerformClick(); Check(stopping && !stop.Enabled && quick==null,"stop/finalizing");
            for(int i=0;i<150 && session!=null;i++)await Task.Delay(100);
            Check(testFault==null && session==null && start.Enabled && open.Enabled && File.Exists(latest),"saved file and controls");
            open.PerformClick();Check(testOpened==latest && fileLabel.Text==Path.GetFileName(latest) && status.Text=="已保存","open recording button");
            latest=Path.Combine(testFolder,"compression-fixture.mp4");
            if(File.Exists(latest)){
                long original=new FileInfo(latest).Length;
                compress.PerformClick(); Check(compressing&&!start.Enabled && bar.Visible && stage.Visible && !open.Visible,"compression running");
                for(int i=0;i<200 && compressing;i++)await Task.Delay(100);
                Check(testFault==null&&!compressing&&compressed!=null&&new FileInfo(compressed).Length<original&&new FileInfo(latest).Length==original,"compression and preservation");
                open.PerformClick(); Check(testOpened==compressed && maxProgress==100 && !bar.Visible && open.Text=="打开压缩版" && status.Text=="已压缩","open compressed output");
            }
            File.WriteAllText(report,"PASS: layout at 96/120/144/168/192/216/240 DPI, open empty and changed folders / idle open / click start / idle 250 ms / recording and paused 900 ms / gap / dismiss / pause / resume / save, pointer options and WinForms button handlers: record, pause, resume, stop/save, compress, and dispatch to Open; synthetic input only.",Encoding.UTF8);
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
    readonly bool pointer, clicks, synthetic, showHints;
    volatile bool clearHints;
    readonly int fps, crf;
    readonly object gate=new object();
    readonly Stopwatch active=new Stopwatch();
    readonly ManualResetEventSlim wake=new ManualResetEventSlim(false);
    bool paused, stopping, ready; long frames;
    internal Task<string> Job {get;private set;}
    internal bool UsingDuplication {get;private set;}
    internal bool Paused {get{lock(gate)return paused;}}
    internal long Frames {get{return Interlocked.Read(ref frames);}}
    internal TimeSpan Elapsed {get{lock(gate)return active.Elapsed;}}
    internal Session(string path, Rectangle bounds, Size size, bool pointer, bool clicks, int fps, int crf, bool synthetic, bool hints=false) {
        showHints=hints&&!synthetic;
        file=path; Temporary=Path.ChangeExtension(path,"partial.mp4"); this.bounds=bounds; this.size=size;
        this.pointer=pointer;this.clicks=clicks;this.fps=fps;this.crf=crf;this.synthetic=synthetic;
    }
    internal void Start(){if(Job!=null)throw new InvalidOperationException("本次录制已启动。");Job=Task.Factory.StartNew<string>(Run,CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default);}
    internal void Pause(){lock(gate){if(stopping||paused)return;paused=true;clearHints=true;active.Stop();}wake.Set();}
    internal void Resume(){lock(gate){if(stopping||!paused)return;paused=false;if(ready)active.Start();}wake.Set();}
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
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool WriteFile(Microsoft.Win32.SafeHandles.SafeFileHandle pipe,IntPtr data,int size,out int written,IntPtr overlapped);
    string Run(){
        var err=new StringBuilder();
        var source=synthetic?size:bounds.Size;
        string scale=source==size?"":" -filter_threads 4 -vf scale="+size.Width+":"+size.Height+":flags=bicubic";
        // Fill the anonymous pipe before starting the clock. FFmpeg consumes this prefix
        // during startup, without interpreting it as pixels or a frame.
        const int prefixBytes=65536;
        var cli="-hide_banner -loglevel error -nostdin -n -skip_initial_bytes "+prefixBytes+" -f rawvideo -pixel_format bgr0 -video_size "+source.Width+"x"+source.Height+" -framerate "+fps+
            " -i pipe:0"+scale+" -an -c:v libx264 -threads 4 -preset ultrafast -tune zerolatency -crf "+crf+" -pix_fmt yuv420p -movflags +faststart \""+Temporary+"\"";
        using(var p=new Process()){
            p.StartInfo=new ProcessStartInfo(Encoder(),cli){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardError=true};
            p.ErrorDataReceived+=(s,e)=>{if(e.Data!=null)lock(err){if(err.Length<3000)err.AppendLine(e.Data);}};
            p.Start();p.BeginErrorReadLine();
            try {
                using(var input=p.StandardInput.BaseStream)
                using(var screen=synthetic?null:new ScreenBuffer(bounds))
                using(var hint=showHints?new ShortcutHint(bounds):null)
                using(var canvas=synthetic?new Bitmap(size.Width,size.Height,PixelFormat.Format32bppRgb):null)
                using(var g=synthetic?Graphics.FromImage(canvas):null)
                using(var ring=new Pen(Color.FromArgb(240,255,185,0),4f)){
                    // Use the existing DIB directly on Windows. Keep the managed buffer for synthetic tests.
                    var pipe=synthetic?null:input as FileStream;
                    int frameBytes=checked(source.Width*source.Height*4);
                    byte[] pixels=pipe==null?new byte[frameBytes]:null;
                    bool left=false,right=false; long clicked=-500;
                    input.Write(new byte[prefixBytes],0,prefixBytes);
                    input.Flush();
                    lock(gate){ready=true;if(!paused&&!stopping)active.Start();}
                    while(true){
                        bool isPaused,finishing; long ms;
                        lock(gate){finishing=stopping;isPaused=paused;ms=active.ElapsedMilliseconds;}
                        long next=Frames;
                        if(finishing && (next==0 || next>=(ms*fps+999)/1000))break;
                        if(isPaused&&!finishing){wake.Wait(150);wake.Reset();continue;}
                        long due=ms*fps/1000;
                        if(next>due){wake.Wait((int)Math.Max(1,Math.Min(33,(next*1000+fps-1)/fps-ms)));wake.Reset();continue;}
                        if(due-next>fps*3)throw new IOException("编码速度不足。请选「较小 · 720p 24帧」重试。");
                        // A late capture must not trigger a fresh screen read for every missed time slot.
                        // Hold the previous frame for missed slots, including the tail after Stop.
                        if(!finishing && (next==due || next==0)) {
                            if(synthetic){
                                g.Clear((due/6)%2==0?Color.RoyalBlue:Color.Teal);
                                g.FillEllipse(Brushes.Gold,(int)(due*5%(size.Width-24)),55,24,24);
                                var d=canvas.LockBits(new Rectangle(Point.Empty,size),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
                                try{Marshal.Copy(d.Scan0,pixels,0,pixels.Length);}
                                finally{canvas.UnlockBits(d);}
                            } else {
                                screen.Capture();
                                UsingDuplication=screen.UsingDuplication;
                                Point at;
                                if(pointer && Native.DrawCursor(screen.DC,bounds,out at) && clicks){
                                    bool l=Native.Left(),r=Native.Right(); if(l&&!left||r&&!right)clicked=ms; left=l;right=r;
                                    if(ms-clicked<270)using(var overlay=Graphics.FromHdc(screen.DC))
                                        overlay.DrawEllipse(ring,at.X-17,at.Y-17,34,34);
                                }
                                if(hint!=null){
                                    if(clearHints){hint.Clear();clearHints=false;}
                                    if(!Paused)hint.Paint(screen.DC,ms);
                                }
                                ScreenBuffer.GdiFlush();
                                if(pipe==null)Marshal.Copy(screen.Bits,pixels,0,pixels.Length);
                            }
                        }
                        lock(gate){if(paused&&!stopping)continue;}
                        if(pipe==null)input.Write(pixels,0,pixels.Length);
                        else {
                            int written;
                            if(!WriteFile(pipe.SafeFileHandle,screen.Bits,frameBytes,out written,IntPtr.Zero))
                                throw new Win32Exception(Marshal.GetLastWin32Error());
                            if(written!=frameBytes)throw new IOException("写入视频帧不完整。");
                        }
                        Interlocked.Increment(ref frames);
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

// Reuse a top-down 32-bit DIB so GDI writes directly into the encoder's source buffer.
internal sealed class ScreenBuffer : IDisposable {
    [StructLayout(LayoutKind.Sequential)]
    struct BitmapInfo {
        public int size,width,height;
        public ushort planes,bits;
        public int compression,imageSize,xDensity,yDensity,colors,important;
    }
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window,IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc,ref BitmapInfo info,uint usage,out IntPtr bits,IntPtr section,uint offset);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll",SetLastError=true)] static extern bool BitBlt(IntPtr dst,int x,int y,int w,int h,IntPtr src,int left,int top,int rop);
    [DllImport("gdi32.dll")] internal static extern bool GdiFlush();
    readonly Rectangle bounds;
    IntPtr screen,bitmap,old;
    DesktopFrames desktop;
    internal bool UsingDuplication {get{return desktop!=null;}}
    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);
    bool preciseTimer;
    internal IntPtr DC {get;private set;}
    internal IntPtr Bits {get;private set;}
    internal ScreenBuffer(Rectangle bounds) {
        this.bounds=bounds;
        try {
            screen=GetDC(IntPtr.Zero);
            if(screen==IntPtr.Zero)throw new IOException("无法访问显示器。");
            DC=CreateCompatibleDC(screen);
            var info=new BitmapInfo{size=Marshal.SizeOf(typeof(BitmapInfo)),width=bounds.Width,height=-bounds.Height,planes=1,bits=32};
            IntPtr data;
            bitmap=CreateDIBSection(screen,ref info,0,out data,IntPtr.Zero,0);
            Bits=data;
            if(DC==IntPtr.Zero || bitmap==IntPtr.Zero || Bits==IntPtr.Zero)throw new IOException("无法分配录屏画面。");
            old=SelectObject(DC,bitmap);
            if(old==IntPtr.Zero)throw new IOException("无法初始化录屏画面。");
            desktop=DesktopFrames.TryOpen(bounds);
            preciseTimer=timeBeginPeriod(1)==0;
        } catch {Dispose();throw;}
    }
    internal void Capture() {
        if(desktop!=null){
            if(desktop.Read(Bits))return;
            desktop.Dispose();desktop=null;
        }
        if(!BitBlt(DC,0,0,bounds.Width,bounds.Height,screen,bounds.X,bounds.Y,0x00CC0020))throw new Win32Exception(Marshal.GetLastWin32Error());
    }
    public void Dispose() {
        if(preciseTimer){timeEndPeriod(1);preciseTimer=false;}
        if(desktop!=null){desktop.Dispose();desktop=null;}
        if(old!=IntPtr.Zero)SelectObject(DC,old);
        if(bitmap!=IntPtr.Zero)DeleteObject(bitmap);
        if(DC!=IntPtr.Zero)DeleteDC(DC);
        if(screen!=IntPtr.Zero)ReleaseDC(IntPtr.Zero,screen);
        screen=DC=bitmap=old=Bits=IntPtr.Zero;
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
    internal static bool DrawCursor(IntPtr dc,Rectangle b,out Point at){
        at=Point.Empty;
        var c=new CursorInfo{Size=Marshal.SizeOf(typeof(CursorInfo))};
        if(!GetCursorInfo(ref c)||(c.Flags&1)==0||!b.Contains(c.Screen.X,c.Screen.Y))return false;
        IconInfo i;if(!GetIconInfo(c.Cursor,out i))return false;
        at=new Point(c.Screen.X-b.Left,c.Screen.Y-b.Top);
        try{return DrawIconEx(dc,at.X-i.X,at.Y-i.Y,c.Cursor,0,0,0,IntPtr.Zero,3);}
        finally{if(i.Mask!=IntPtr.Zero)DeleteObject(i.Mask);if(i.Color!=IntPtr.Zero)DeleteObject(i.Color);}
    }
}


internal static class Compressor {
    internal sealed class Result { internal string File; internal long Before,After; }
    static string Q(string path) {return "\""+path+"\"";}
    internal static Result Run(string input,IProgress<int> progress) {
        var original=new FileInfo(input);
        if(!original.Exists || !input.EndsWith(".mp4",StringComparison.OrdinalIgnoreCase))throw new IOException("请选择一个已有的 MP4。");
        string tag=DateTime.Now.ToString("yyyyMMdd-HHmmss",System.Globalization.CultureInfo.InvariantCulture)+"-"+Guid.NewGuid().ToString("N").Substring(0,6);
        string stem=Path.Combine(original.DirectoryName,Path.GetFileNameWithoutExtension(original.Name)+"-压缩-"+tag);
        string candidate=stem+".partial.mp4", finalFile=stem+".mp4";
        long before=original.Length;
        try {
            RunProcess("-hide_banner -loglevel error -nostdin -n -i "+Q(input)+" -map 0:v:0 -map 0:a? -c:v libx264 -threads 4 -preset slow -crf 23 -pix_fmt yuv420p -c:a copy -movflags +faststart "+Q(candidate),progress,false);
            long after=new FileInfo(candidate).Length;
            if(after<=0)throw new IOException("未生成有效视频。");
            if(after>=before)return new Result{Before=before,After=after};
            RunProcess("-hide_banner -loglevel error -nostdin -xerror -i "+Q(candidate)+" -map 0:v:0 -map 0:a? -f null NUL",progress,true);
            File.Move(candidate,finalFile);
            return new Result{File=finalFile,Before=before,After=after};
        } finally {if(File.Exists(candidate))try{File.Delete(candidate);}catch(IOException){}catch(UnauthorizedAccessException){}}
    }
    static void RunProcess(string args,IProgress<int> progress,bool checking) {
        using(var p=new Process()){
            args=args.Replace("-loglevel error","-loglevel info -nostats -progress pipe:2");
            p.StartInfo=new ProcessStartInfo(Session.Encoder(),args){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true};
            var errors=new StringBuilder();
            int previous=checking?91:0;
            progress.Report(previous);
            p.Start();
            double duration=0;
            string line;
            while((line=p.StandardError.ReadLine())!=null){
                if(line.TrimStart().StartsWith("Duration:",StringComparison.Ordinal)){
                    var m=System.Text.RegularExpressions.Regex.Match(line,@"Duration:\s*(\d+):(\d+):([\d.]+)");
                    if(m.Success)duration=3600*double.Parse(m.Groups[1].Value)+60*double.Parse(m.Groups[2].Value)+
                        double.Parse(m.Groups[3].Value,System.Globalization.CultureInfo.InvariantCulture);
                    if(duration<=0)progress.Report(checking?-2:-1);
                }
                long us;
                if(line.StartsWith("out_time_us=",StringComparison.Ordinal) && duration>0 && long.TryParse(line.Substring(12),out us)){
                    double fraction=Math.Max(0,Math.Min(1,us/1000000.0/duration));
                    int value=checking?91+(int)(fraction*8):(int)(fraction*90);
                    if(value>previous){previous=value;progress.Report(value);}
                }
                if(errors.Length>5000)errors.Remove(0,errors.Length-3000);
                errors.AppendLine(line);
            }
            p.WaitForExit();
            if(p.ExitCode!=0)throw new IOException("FFmpeg 工作失败。"+Environment.NewLine+errors.ToString().Trim());
        }
    }
}
