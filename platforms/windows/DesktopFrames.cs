using System;
using System.Drawing;
using System.Runtime.InteropServices;

// Windows 8+ DXGI desktop duplication. All native objects live on the capture thread.
// Bind only the COM slots used below, so no graphics framework is shipped with the EXE.
internal sealed class DesktopFrames : IDisposable {
    [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(ref Guid iid,out IntPtr factory);
    [DllImport("d3d11.dll")] static extern int D3D11CreateDevice(IntPtr adapter,int driverType,IntPtr module,uint flags,
        IntPtr levels,uint count,uint sdk,out IntPtr device,out int level,out IntPtr context);
    [DllImport("kernel32.dll",EntryPoint="RtlMoveMemory")] static extern void CopyBytes(IntPtr dest,IntPtr src,UIntPtr bytes);

    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
    struct OutputInfo {
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string deviceName;
        public int left,top,right,bottom,attached,rotation;
        public IntPtr monitor;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct TextureDesc {
        public int width,height,mips,layers,format,samples,quality,usage,bind,cpuAccess,misc;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct FrameInfo {
        public long lastPresent,lastPointer;
        public uint accumulated,coalesced,protectedMasked;
        public int pointerX,pointerY,visible;
        public uint metaSize,pointerSize;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Mapping {public IntPtr pixels; public int pitch,depth;}
    delegate int Enumerate(IntPtr self,uint index,out IntPtr item);
    delegate int GetOutputInfo(IntPtr self,out OutputInfo desc);
    delegate int Duplicate(IntPtr self,IntPtr device,out IntPtr result);
    delegate int CreateTexture(IntPtr self,ref TextureDesc desc,IntPtr initial,out IntPtr texture);
    delegate int Acquire(IntPtr self,uint timeout,out FrameInfo info,out IntPtr resource);
    delegate int ReleaseFrame(IntPtr self);
    delegate void CopyResource(IntPtr self,IntPtr dest,IntPtr source);
    delegate int Map(IntPtr self,IntPtr resource,uint subResource,int access,uint flags,out Mapping mapping);
    delegate void Unmap(IntPtr self,IntPtr resource,uint subResource);
    static T Method<T>(IntPtr instance,int slot) where T:class {
        IntPtr address=Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance),slot*IntPtr.Size);
        return (T)(object)Marshal.GetDelegateForFunctionPointer(address,typeof(T));
    }
    static void Release(ref IntPtr item) {
        if(item!=IntPtr.Zero){Marshal.Release(item);item=IntPtr.Zero;}
    }
    const int NotFound=unchecked((int)0x887A0002), WaitTimeout=unchecked((int)0x887A0027);
    IntPtr device,context,duplication,staging;
    Acquire acquire;
    ReleaseFrame releaseFrame;
    CopyResource copy;
    Map map;
    Unmap unmap;
    bool valid;
    readonly int stride,height;
    DesktopFrames(Rectangle bounds){stride=checked(bounds.Width*4);height=bounds.Height;}
    internal static DesktopFrames TryOpen(Rectangle bounds) {
        var instance=new DesktopFrames(bounds);
        bool ready=false;
        try {ready=instance.Open(bounds);return ready?instance:null;}
        catch(DllNotFoundException){return null;}
        catch(EntryPointNotFoundException){return null;}
        catch(COMException){return null;}
        finally {if(!ready)instance.Dispose();}
    }
    bool Open(Rectangle bounds) {
        var iid=new Guid("770aae78-f26f-4dba-a829-253c83d1b387"); // IDXGIFactory1
        var outputId=new Guid("00cddea8-939b-4b83-a340-a685226666cc"); // IDXGIOutput1
        IntPtr factory;
        if(CreateDXGIFactory1(ref iid,out factory)<0)return false;
        try {
            var adapters=Method<Enumerate>(factory,12); // EnumAdapters1
            for(uint a=0;;a++){
                IntPtr adapter;
                if(adapters(factory,a,out adapter)<0)return false;
                try {
                    var outputs=Method<Enumerate>(adapter,7);
                    for(uint i=0;;i++){
                        IntPtr output;
                        int result=outputs(adapter,i,out output);
                        if(result==NotFound)break;
                        if(result<0)return false;
                        IntPtr output1=IntPtr.Zero;
                        try {
                            OutputInfo info;
                            if(Method<GetOutputInfo>(output,7)(output,out info)<0 || info.attached==0 ||
                               Rectangle.FromLTRB(info.left,info.top,info.right,info.bottom)!=bounds)continue;
                            // Do not silently select another display, or return a rotated desktop.
                            if(info.rotation!=1 || Marshal.QueryInterface(output,ref outputId,out output1)<0)return false;
                            int level;
                            if(D3D11CreateDevice(adapter,0,IntPtr.Zero,0,IntPtr.Zero,0,7,out device,out level,out context)<0)return false;
                            if(Method<Duplicate>(output1,22)(output1,device,out duplication)<0)return false;
                            var desc=new TextureDesc{width=bounds.Width,height=height,mips=1,layers=1,
                                format=87,samples=1,usage=3,cpuAccess=0x20000}; // BGRA8, STAGING, CPU_READ
                            if(Method<CreateTexture>(device,5)(device,ref desc,IntPtr.Zero,out staging)<0)return false;
                            acquire=Method<Acquire>(duplication,8);
                            releaseFrame=Method<ReleaseFrame>(duplication,14);
                            copy=Method<CopyResource>(context,47);
                            map=Method<Map>(context,14);
                            unmap=Method<Unmap>(context,15);
                            return true;
                        } finally {Release(ref output1);Release(ref output);}
                    }
                } finally {Release(ref adapter);}
            }
        } finally {Release(ref factory);}
    }
    internal bool Read(IntPtr target) {
        FrameInfo info; IntPtr resource;
        // Polling with no timeout sometimes returns the previous desktop just before
        // composition completes. Allow a small part of the 33 ms budget for a fresh frame.
        int result;
        int attempts=0;
        do {
            result=acquire(duplication,valid?8u:60u,out info,out resource);
            if(result<0 || valid || info.lastPresent!=0)break;
            // Ignore pointer-only notifications before the first real desktop.
            Release(ref resource);
            releaseFrame(duplication);
            if(++attempts>=4)return false;
        } while(true);
        if(result>=0) {
            IntPtr texture=IntPtr.Zero;
            try {
                if(info.lastPresent!=0){
                    var id=new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c"); // ID3D11Texture2D
                    if(Marshal.QueryInterface(resource,ref id,out texture)<0)return false;
                    copy(context,staging,texture);
                    valid=true;
                }
            } finally {Release(ref texture);Release(ref resource);releaseFrame(duplication);}
        } else if(result!=WaitTimeout || !valid)return false;
        // Reuse the clean image when only the pointer moved. Draw the pointer on the DIB separately.
        Mapping m;
        if(map(context,staging,0,1,0,out m)<0)return false;
        try {
            if(m.pitch<stride)return false;
            if(m.pitch==stride)CopyBytes(target,m.pixels,(UIntPtr)checked((uint)(stride*height)));
            else for(int y=0;y<height;y++)
                CopyBytes(IntPtr.Add(target,y*stride),IntPtr.Add(m.pixels,y*m.pitch),(UIntPtr)(uint)stride);
            return true;
        } finally {unmap(context,staging,0);}
    }
    public void Dispose(){Release(ref staging);Release(ref duplication);Release(ref context);Release(ref device);}
}
