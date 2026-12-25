using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PCHealthBooster.Services;

/// <summary>Reads the icon Windows shows for a program or shortcut.</summary>
internal static class AppIcon
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public nint Icon;
        public int IconIndex;
        public uint Attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string DisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string TypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern nint SHGetFileInfo(string path, uint attributes, ref SHFILEINFO info, int size, uint flags);

    [DllImport("user32.dll")] private static extern bool DestroyIcon(nint icon);

    public static ImageSource? Load(string? path)
    {
        const uint largeIcon = 0x100;
        if (path is null) return null;
        var info = new SHFILEINFO();
        if (SHGetFileInfo(path, 0, ref info, Marshal.SizeOf<SHFILEINFO>(), largeIcon) == 0 || info.Icon == 0) return null;
        try
        {
            var image = Imaging.CreateBitmapSourceFromHIcon(info.Icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        catch (COMException) { return null; }
        finally { DestroyIcon(info.Icon); }
    }
}
