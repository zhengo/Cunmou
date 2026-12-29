using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;

// Media Foundation (mfapi.h, mfobjects.h, mfreadwrite.h). Each worker owns
// a startup/shutdown pair. All COM references are local to that worker.
internal sealed class MediaSession : IDisposable {
    [DllImport("mfplat.dll")] static extern int MFStartup(int version,int flags);
    [DllImport("mfplat.dll")] static extern int MFShutdown();
    [DllImport("mfplat.dll")] static extern int MFCreateAttributes(out IntPtr p,int capacity);
    [DllImport("mfplat.dll")] static extern int MFCreateMediaType(out IntPtr p);
    [DllImport("mfplat.dll")] static extern int MFCreateSample(out IntPtr p);
    [DllImport("mfplat.dll")] static extern int MFCreateMemoryBuffer(int bytes,out IntPtr p);
    [DllImport("mfreadwrite.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int MFCreateSinkWriterFromURL(string path,IntPtr stream,IntPtr attributes,out IntPtr p);
    [DllImport("mfreadwrite.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int MFCreateSourceReaderFromURL(string path,IntPtr attributes,out IntPtr p);
    [DllImport("kernel32.dll",EntryPoint="RtlMoveMemory")]
    static extern void Copy(IntPtr dest,IntPtr src,UIntPtr bytes);
    static readonly Guid Major=new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"),
        Sub=new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"),
        FrameSize=new Guid("1652c33d-d6b2-4012-b834-72030849a37d"),
        FrameRate=new Guid("c459a2e8-3d2c-4e44-b132-fee5156c7bb0"),
        Aspect=new Guid("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6"),
        Interlace=new Guid("e2724bb8-e676-4806-b4b2-a8d6efb44ccd"),
        Bitrate=new Guid("20332624-fb0d-4d9e-bd0d-cbf6786c102e"),
        Stride=new Guid("644b4e48-1e02-4516-b0eb-c01ca9d49ac6"),
        Profile=new Guid("ad76a80b-2d5c-4e0b-b375-64e520137036"),
        Duration=new Guid("6c990d33-bb8e-477a-8598-0d5d96fcd88a"),
        Hardware=new Guid("a634a91c-822b-41b9-a494-4de4643612b0"),
        Video=Format("73646976"), Audio=Format("73647561"), H264=Format("34363248"),
        RGB=Format("00000016"), NV12=Format("3231564e"), AAC=Format("00001610"), PCM=Format("00000001");
    static Guid Format(string code){return new Guid(code+"-0000-0010-8000-00aa00389b71");}
    static T Method<T>(IntPtr p,int slot) where T:class {
        var f=Marshal.ReadIntPtr(Marshal.ReadIntPtr(p),slot*IntPtr.Size);
        return (T)(object)Marshal.GetDelegateForFunctionPointer(f,typeof(T));
    }
    static void Check(int hr){
        if(hr<0)throw new COMException("Windows 媒体处理失败 (0x"+hr.ToString("X8")+")。请检查系统媒体组件，或试用 FF 版。",hr);
    }
    static void Release(ref IntPtr p){if(p!=IntPtr.Zero){Marshal.Release(p);p=IntPtr.Zero;}}
    delegate int SetInt(IntPtr p,ref Guid k,int v);
    delegate int SetLong(IntPtr p,ref Guid k,long v);
    delegate int SetGuid(IntPtr p,ref Guid k,ref Guid v);
    delegate int GetLong(IntPtr p,ref Guid k,out long v);
    delegate int GetGuid(IntPtr p,ref Guid k,out Guid v);
    delegate int AddStream(IntPtr p,IntPtr type,out int i);
    delegate int SetInput(IntPtr p,int i,IntPtr type,IntPtr options);
    delegate int Simple(IntPtr p);
    delegate int WriteSample(IntPtr p,int i,IntPtr s);
    delegate int SetTime(IntPtr p,long t);
    delegate int AddBuffer(IntPtr p,IntPtr b);
    delegate int Lock(IntPtr p,out IntPtr data,IntPtr max,IntPtr current);
    delegate int SetLength(IntPtr p,int n);
    static void Set(IntPtr p,Guid k,int v){Check(Method<SetInt>(p,21)(p,ref k,v));}
    static void Set(IntPtr p,Guid k,long v){Check(Method<SetLong>(p,22)(p,ref k,v));}
    static void Set(IntPtr p,Guid k,Guid v){Check(Method<SetGuid>(p,24)(p,ref k,ref v));}
    static long Long(IntPtr p,Guid k){long v;Check(Method<GetLong>(p,8)(p,ref k,out v));return v;}
    static Guid Id(IntPtr p,Guid k){Guid v;Check(Method<GetGuid>(p,10)(p,ref k,out v));return v;}
    static long Pair(int a,int b){return ((long)a<<32)|(uint)b;}
    static void Configure(IntPtr type,Guid sub,Size size,long rate){
        Set(type,Major,Video);Set(type,Sub,sub);
        Set(type,FrameSize,Pair(size.Width,size.Height));Set(type,FrameRate,rate);
        Set(type,Aspect,Pair(1,1));Set(type,Interlace,2);
    }
    IntPtr writer;
    int videoIndex,audioIndex;
    bool started;
    internal MediaSession(){
        try{Check(MFStartup(0x20070,0));started=true;}
        catch(DllNotFoundException){throw new IOException("缺少 Windows 媒体组件。请安装媒体功能包或使用 FF 版。");}
    }
    public void Dispose(){
        Release(ref writer);
        if(started){MFShutdown();started=false;}
    }
    void Open(string path,Size size,long rate,int bitrate,IntPtr input,IntPtr audio,bool hw){
        IntPtr attrs=IntPtr.Zero,output=IntPtr.Zero;
        try{
            Check(MFCreateAttributes(out attrs,2));
            Set(attrs,Hardware,hw?1:0);
            Check(MFCreateSinkWriterFromURL(path,IntPtr.Zero,attrs,out writer));
            Check(MFCreateMediaType(out output));
            Configure(output,H264,size,rate);
            Set(output,Bitrate,bitrate);Set(output,Profile,100);
            var add=Method<AddStream>(writer,3);
            var set=Method<SetInput>(writer,4);
            Check(add(writer,output,out videoIndex));
            if(audio!=IntPtr.Zero)Check(add(writer,audio,out audioIndex));
            Check(set(writer,videoIndex,input,IntPtr.Zero));
            if(audio!=IntPtr.Zero)Check(set(writer,audioIndex,audio,IntPtr.Zero));
            Check(Method<Simple>(writer,5)(writer));
        }finally{Release(ref attrs);Release(ref output);}
    }
    void Begin(string path,Size size,long rate,int bitrate,IntPtr input,IntPtr audio){
        if(File.Exists(path))throw new IOException("临时文件已存在，请重试。");
        try{Open(path,size,rate,bitrate,input,audio,true);}
        catch(COMException){
            Release(ref writer);
            Open(path,size,rate,bitrate,input,audio,false);
        }
    }
    internal void Record(string path,Size source,Size size,int fps){
        IntPtr type=IntPtr.Zero;
        try{
            Check(MFCreateMediaType(out type));
            Configure(type,RGB,source,Pair(fps,1));
            Set(type,Stride,checked(source.Width*4));
            int bitrate=(int)Math.Max(500000,Math.Min(60000000,(long)size.Width*size.Height*(fps==24?3:6)));
            Begin(path,size,Pair(fps,1),bitrate,type,IntPtr.Zero);
        }finally{Release(ref type);}
    }
    internal void Frame(IntPtr pixels,int bytes,long index,int fps){
        IntPtr sample=IntPtr.Zero,buffer=IntPtr.Zero,data;
        try{
            Check(MFCreateMemoryBuffer(bytes,out buffer));
            Check(Method<Lock>(buffer,3)(buffer,out data,IntPtr.Zero,IntPtr.Zero));
            try{Copy(data,pixels,(UIntPtr)(uint)bytes);}
            finally{Check(Method<Simple>(buffer,4)(buffer));}
            Check(Method<SetLength>(buffer,6)(buffer,bytes));
            Check(MFCreateSample(out sample));
            Check(Method<AddBuffer>(sample,42)(sample,buffer));
            long time=index*10000000/fps;
            Check(Method<SetTime>(sample,36)(sample,time));
            Check(Method<SetTime>(sample,38)(sample,(index+1)*10000000/fps-time));
            Check(Method<WriteSample>(writer,6)(writer,videoIndex,sample));
        }finally{Release(ref buffer);Release(ref sample);}
    }
    internal void Finish(){
        Check(Method<Simple>(writer,11)(writer));
        Release(ref writer);
    }

    delegate int NativeType(IntPtr p,int i,int n,out IntPtr type);
    delegate int CurrentType(IntPtr p,int i,out IntPtr type);
    delegate int SetType(IntPtr p,int i,IntPtr reserved,IntPtr type);
    delegate int ReadSample(IntPtr p,int i,int control,out int stream,out int flags,out long time,out IntPtr sample);
    delegate int Attribute(IntPtr p,int i,ref Guid key,out Variant value);
    [StructLayout(LayoutKind.Explicit,Size=24)]
    struct Variant {
        [FieldOffset(0)] public ushort Kind;
        [FieldOffset(8)] public long Value;
    }
    static void Decode(IntPtr reader,int i,Guid major,Guid sub){
        IntPtr type=IntPtr.Zero;
        try{
            Check(MFCreateMediaType(out type));Set(type,Major,major);Set(type,Sub,sub);
            Check(Method<SetType>(reader,7)(reader,i,IntPtr.Zero,type));
        }finally{Release(ref type);}
    }
    // Accept one video and optionally one AAC track. Refuse ambiguous
    // layouts rather than silently dropping an audio track.
    internal void Transcode(string path,string target,IProgress<int> progress){
        bool verify=target==null;
        IntPtr reader=IntPtr.Zero,audio=IntPtr.Zero,input=IntPtr.Zero;
        try{
            Check(MFCreateSourceReaderFromURL(path,IntPtr.Zero,out reader));
            int v=-1,a=-1;
            for(int i=0;;i++){
                IntPtr t=IntPtr.Zero;
                try{
                    int hr=Method<NativeType>(reader,5)(reader,i,0,out t);
                    if(hr==unchecked((int)0xc00d36b3))break; // MF_E_INVALIDSTREAMNUMBER
                    Check(hr);
                    Guid kind=Id(t,Major);
                    if(kind==Video && v<0)v=i;
                    else if(kind==Audio && a<0 && Id(t,Sub)==AAC){a=i;audio=t;t=IntPtr.Zero;}
                    else throw new IOException("原生版仅支持单视频和可选的单条 AAC 音轨。请使用 FF 版。");
                }finally{Release(ref t);}
            }
            if(v<0)throw new IOException("文件中没有视频。");
            Decode(reader,v,Video,NV12);
            if(a>=0 && verify)Decode(reader,a,Audio,PCM);
            Check(Method<CurrentType>(reader,6)(reader,v,out input));
            long frame=Long(input,FrameSize),rate=Long(input,FrameRate);
            var size=new Size((int)(frame>>32),(int)frame);
            if(!verify){
                int bits=(int)Math.Max(240000,Math.Min(20000000,(long)size.Width*size.Height*2));
                Begin(target,size,rate,bits,input,audio);
            }
            Guid key=Duration;Variant duration;
            long length=Method<Attribute>(reader,12)(reader,-1,ref key,out duration)>=0 && duration.Kind==21?duration.Value:0;
            int last=-3;
            bool videoEnd=false,audioEnd=a<0;
            long videoTime=0,audioTime=0;
            int frames=0,packets=0;
            var read=Method<ReadSample>(reader,9);
            while(!videoEnd || !audioEnd){
                bool video=audioEnd || (!videoEnd && videoTime<=audioTime);
                int stream,flags;long time;IntPtr sample=IntPtr.Zero;
                try{
                    Check(read(reader,video?v:a,0,out stream,out flags,out time,out sample));
                    // Decoders can announce their negotiated type before the first sample.
                    if((flags & 1)!=0 || ((flags & 0x30)!=0 && (video?frames:packets)>0))throw new IOException("解码出错或视频中途切换了格式。");
                    if((flags & 2)!=0){if(video)videoEnd=true;else audioEnd=true;}
                    if(sample==IntPtr.Zero)continue;
                    if(video){videoTime=time;frames++;}else{audioTime=time;packets++;}
                    if(!verify)Check(Method<WriteSample>(writer,6)(writer,video?videoIndex:audioIndex,sample));
                    int percent=length<=0?(verify?-2:-1):(verify?91:0)+(int)(Math.Min(1,Math.Max(0,(double)time/length))*(verify?8:90));
                    if(percent>last){progress.Report(percent);last=percent;}
                }finally{Release(ref sample);}
            }
            if(frames==0 || (a>=0 && packets==0))throw new IOException("媒体流为空。");
            if(!verify)Finish();
        }finally{Release(ref input);Release(ref audio);Release(ref reader);}
    }
}
