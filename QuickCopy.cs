using System.Runtime.InteropServices;
using System.Text;
namespace QingTime;

internal static class QuickCopy
{
    [DllImport("user32.dll")] static extern bool OpenClipboard(IntPtr owner);
    [DllImport("user32.dll")] static extern bool CloseClipboard();
    [DllImport("user32.dll")] static extern bool EmptyClipboard();
    [DllImport("user32.dll")] static extern IntPtr SetClipboardData(uint format,IntPtr memory);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalAlloc(uint flags,nuint bytes);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr memory);
    [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr memory);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalFree(IntPtr memory);
    internal static Task<bool> Text(IntPtr owner,string value)=>Run(()=>Write(owner,value));
    // Keep the UI responsive even if another application has the clipboard open.
    internal static Task<bool> Run(Func<bool> write)=>Task.Run(()=>{
        try{
            for(int i=0;i<6;i++){
                if(write())return true;
                if(i!=5)System.Threading.Thread.Sleep(12);
            }
        }catch{}
        return false;
    });
    static bool Write(IntPtr owner,string value)
    {
        if(owner==IntPtr.Zero||string.IsNullOrEmpty(value))return false;
        var bytes=Encoding.Unicode.GetBytes(value.Replace("\0","").ReplaceLineEndings("\r\n")+"\0");
        IntPtr block=GlobalAlloc(0x42,(nuint)bytes.Length);
        if(block==IntPtr.Zero)return false;
        try{
            var ptr=GlobalLock(block);if(ptr==IntPtr.Zero)return false;
            try{Marshal.Copy(bytes,0,ptr,bytes.Length);}finally{GlobalUnlock(block);}
            if(!OpenClipboard(owner))return false;
            try{
                if(!EmptyClipboard()||SetClipboardData(13,block)==IntPtr.Zero)return false;
                block=IntPtr.Zero;return true; // CF_UNICODETEXT is now owned by Windows.
            }finally{CloseClipboard();}
        }finally{if(block!=IntPtr.Zero)GlobalFree(block);}
    }
}
