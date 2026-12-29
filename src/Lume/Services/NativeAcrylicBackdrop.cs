using System.Runtime.InteropServices;

namespace Lume.Services;

/// <summary>
/// Real-time GPU frosted glass using Windows.UI.Composition BackdropBrush + a custom D2D
/// GaussianBlur/Color blend graph, ported from ALTaleX531/Win32Acrylic (MIT).
/// Unlike DWM Acrylic, the Gaussian standard deviation and tint are live adjustable.
/// </summary>
internal sealed class NativeAcrylicBackdrop : IDisposable
{
    private const int GwlExStyle = -20;
    private const int WsPopup = unchecked((int)0x80000000);
    private const int WsExTopmost = 0x8, WsExToolWindow = 0x80, WsExTransparent = 0x20, WsExNoActivate = 0x08000000, WsExNoRedirection = 0x200000;
    private static readonly IntPtr HwndTopmost = new(-1);
    private static readonly IntPtr HwndBottom = new(1);
    public bool DesktopLayer { get; set; }
    private const uint SwpNoActivate = 0x10, SwpShowWindow = 0x40;
    private readonly string _className = "LumeCompositionGlass_" + Guid.NewGuid().ToString("N");
    private readonly WndProc _proc;
    private IntPtr _hwnd, _native;
    private IntPtr _overlay;
    private int _x, _y, _w, _h, _radius;
    private double _blur;
    private float _mix = -1, _noise = -1;
    private bool _pure;
    private float _saturation = -1;

    private delegate IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WndClassEx
    {
        public int cbSize; public uint style; public WndProc proc; public int clsExtra, wndExtra;
        public IntPtr instance, icon, cursor, background; public string? menu; public string className; public IntPtr iconSmall;
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool UnregisterClass(string name, IntPtr instance);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern ushort RegisterClassEx(ref WndClassEx w);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateWindowEx(int ex, string cls, string title, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
    [DllImport("user32.dll")] private static extern IntPtr DefWindowProc(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32.dll")] private static extern int SetWindowRgn(IntPtr h, IntPtr region, bool redraw);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateRoundRectRgn(int l, int t, int r, int b, int w, int h);
    [DllImport("LumeAcrylic.dll", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr LumeAcrylicCreate(IntPtr hwnd, float blur, float r, float g, float b, float a);
    [DllImport("LumeAcrylic.dll", CallingConvention = CallingConvention.Cdecl)] private static extern void LumeAcrylicSetBlur(IntPtr p, float value);
    [DllImport("LumeAcrylic.dll", CallingConvention = CallingConvention.Cdecl)] private static extern void LumeAcrylicSetTint(IntPtr p, float r, float g, float b, float a);
    [DllImport("LumeAcrylic.dll", CallingConvention = CallingConvention.Cdecl)] private static extern void LumeAcrylicSetLum(IntPtr p, float r, float g, float b, float a);
    [DllImport("LumeAcrylic.dll", CallingConvention = CallingConvention.Cdecl)] private static extern void LumeAcrylicSetNoise(IntPtr p, float value);
    [DllImport("LumeAcrylic.dll", CallingConvention = CallingConvention.Cdecl)] private static extern void LumeAcrylicSetPure(IntPtr p, int value);
    [DllImport("LumeAcrylic.dll", CallingConvention = CallingConvention.Cdecl)] private static extern void LumeAcrylicSetSaturation(IntPtr p, float value);
    [DllImport("LumeAcrylic.dll", CallingConvention = CallingConvention.Cdecl)] private static extern void LumeAcrylicDestroy(IntPtr p);
    [DllImport("LumeAcrylic.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int LumeAcrylicLastError();

    [DllImport("LumeAcrylic.dll", CallingConvention=CallingConvention.Cdecl)]
    private static extern void LumeAcrylicSetOpacity(IntPtr p,float value);
    internal void Fade(double opacity)
    {
        if(_native!=IntPtr.Zero) LumeAcrylicSetOpacity(_native,(float)Math.Clamp(opacity,0,1));
    }
    internal bool ReadyForTest => _native != IntPtr.Zero;

    public NativeAcrylicBackdrop()
    {
        _proc = WindowProc;
        var wc = new WndClassEx { cbSize = Marshal.SizeOf<WndClassEx>(), style = 0x20, proc = _proc, instance = GetModuleHandle(null), className = _className };
        RegisterClassEx(ref wc);
        _hwnd = CreateWindowEx(WsExToolWindow | WsExTransparent | WsExNoActivate | WsExNoRedirection, _className, "", WsPopup,
            0, 0, 10, 10, IntPtr.Zero, IntPtr.Zero, wc.instance, IntPtr.Zero);
        if (_hwnd == IntPtr.Zero) return;
        _native = LumeAcrylicCreate(_hwnd, 14.4f, 0.07f, 0.09f, 0.13f, 0.42f);
        AppLog.Info($"Composition glass host: hwnd=0x{_hwnd.ToInt64():X}, native=0x{_native.ToInt64():X}, error=0x{LumeAcrylicLastError():X8}");
    }

    private IntPtr WindowProc(IntPtr hwnd, uint msg, IntPtr w, IntPtr l) => DefWindowProc(hwnd, msg, w, l);

    /// <summary>Update the live GPU material. Radius is DIP (0..120), strength and grain are 0..1.</summary>
    public void SetMaterial(double radiusDip, double strength, double grain, bool light, double dpi, bool pure = false, double saturation = 1.0, double clarity = 0.72)
    {
        if (_native == IntPtr.Zero) return;
        strength = Math.Clamp(strength, 0, 1);
        double curve = strength <= 0 ? 0 : 1 - Math.Pow(1 - strength, 3);
        double sigma = Math.Clamp(radiusDip * dpi * 0.9 * curve, 0.01, 140);
        if (Math.Abs(sigma - _blur) > 0.08)
        {
            _blur = sigma;
            LumeAcrylicSetBlur(_native, (float)sigma);
        }
        double noise = Math.Clamp(grain, 0, 1) * 0.07;
        if (Math.Abs(noise - _noise) > 0.0005)
        {
            _noise = (float)noise;
            LumeAcrylicSetNoise(_native, _noise);
        }
        if (pure != _pure)
        {
            _pure = pure;
            LumeAcrylicSetPure(_native, pure ? 1 : 0);
        }
        float sat = (float)Math.Clamp(saturation, 0.0, 2.0);
        if (Math.Abs(sat - _saturation) > 0.001f)
        {
            _saturation = sat;
            LumeAcrylicSetSaturation(_native, sat);
        }
        double mix = light ? 1 + clarity : -clarity;
        float veil = (float)((1 - clarity) / 0.28);
        if (Math.Abs(mix - _mix) > 0.001)
        {
            _mix = (float)mix;
            if (light)
            {
                // airy pale porcelain glass over the real live backdrop
                LumeAcrylicSetTint(_native, 0.96f, 0.975f, 1.0f, Math.Min(.95f, .30f * veil));
                LumeAcrylicSetLum(_native, 0.96f, 0.975f, 1.0f, Math.Min(.95f, .58f * veil));
            }
            else
            {
                // smoked neutral blue that preserves colourful wallpaper as it moves
                LumeAcrylicSetTint(_native, 0.075f, 0.09f, 0.125f, Math.Min(.95f, .38f * veil));
                LumeAcrylicSetLum(_native, 0.085f, 0.10f, 0.14f, Math.Min(.95f, .66f * veil));
            }
        }
    }

    bool wasCurve;
    [DllImport("gdi32.dll")] static extern IntPtr CreatePolygonRgn([In] System.Drawing.Point[] points,int count,int mode);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr handle);
    public void Place(int x, int y, int w, int h, double radiusDip, double dpi,bool curve=false)
    {
        if (_hwnd == IntPtr.Zero || w < 2 || h < 2) return;
        bool moved = x != _x || y != _y || w != _w || h != _h;
        int radius = Math.Max(0, (int)Math.Round(radiusDip * dpi));
        int oldW = _w, oldH = _h;
        if (moved)
        {
            _x = x; _y = y; _w = w; _h = h;
            // Geometry changes must never show or promote a detached backing surface.
            SetWindowPos(_hwnd,IntPtr.Zero,x,y,w,h,SwpNoActivate|0x4u|0x200u|
                (oldW==w && oldH==h ? 0x1u : 0u));
        }
        // A window region travels with the window. Recreating it on every pointer move caused
        // a visible region/repaint flash; only rebuild it when shape or size actually changes.
        if (w != oldW || h != oldH || radius != _radius || curve!=wasCurve)
        {
            _radius = radius;
            wasCurve=curve;
            IntPtr rgn=IntPtr.Zero;
            if(curve){
                var points=Contour.Corners(w,h,radius).Select(p=>new System.Drawing.Point((int)Math.Round(p.X),(int)Math.Round(p.Y))).ToArray();
                rgn=CreatePolygonRgn(points,points.Length,1);
            }
            if(rgn==IntPtr.Zero)rgn = CreateRoundRectRgn(0, 0, w + 1, h + 1, Math.Max(1, radius * 2), Math.Max(1, radius * 2));
            if(rgn!=IntPtr.Zero&&SetWindowRgn(_hwnd,rgn,true)==0)DeleteObject(rgn);
        }
    }

    [DllImport("user32.dll")] static extern nint BeginDeferWindowPos(int count);
    [DllImport("user32.dll")] static extern nint DeferWindowPos(nint batch,nint hwnd,nint after,int x,int y,int width,int height,uint flags);
    [DllImport("user32.dll")] static extern bool EndDeferWindowPos(nint batch);
    internal bool TryMovePair(nint overlay,int x,int y,int offsetX,int offsetY)
    {
        if(!_shown || _hwnd==0 || overlay==0 || _overlay!=overlay)return false;
        const uint move=SwpNoActivate|0x1|0x4|0x200;
        nint batch=BeginDeferWindowPos(2);
        if(batch!=0)batch=DeferWindowPos(batch,overlay,0,x,y,0,0,move);
        if(batch!=0)batch=DeferWindowPos(batch,_hwnd,0,x+offsetX,y+offsetY,0,0,move);
        if(batch==0 || !EndDeferWindowPos(batch))return false;
        _x=x+offsetX;_y=y+offsetY;
        return true;
    }

    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd,uint command);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    internal bool Showing=>_shown;
    internal IntPtr HostHandle=>_hwnd;
    public bool IsOrderedFor(IntPtr overlayHwnd) => _shown && _overlay == overlayHwnd &&
        overlayHwnd!=0 && _hwnd!=0 && GetWindow(overlayHwnd,2)==_hwnd && IsWindowVisible(_hwnd);

    public void PlaceBelow(IntPtr overlayHwnd)
    {
        if(_hwnd==0 || overlayHwnd==0 || !IsWindowVisible(overlayHwnd) || IsIconic(overlayHwnd))
        {Hide();return;}
        const uint flags=SwpNoActivate|0x1|0x2|0x200;
        if(IsOrderedFor(overlayHwnd) && (!DesktopLayer || GetWindow(_hwnd,2)==0))return;
        _overlay=overlayHwnd;
        if(DesktopLayer)SetWindowPos(overlayHwnd,HwndBottom,0,0,0,0,flags);
        // Show and insert in a single operation. SW_SHOWNOACTIVATE alone raises a popup.
        _shown=SetWindowPos(_hwnd,DesktopLayer?HwndBottom:overlayHwnd,0,0,0,0,flags|SwpShowWindow);
        if(!_shown || GetWindow(overlayHwnd,2)!=_hwnd)
        {
            ShowWindow(_hwnd,0);
            _shown=false;
        }
    }
    public void MoveOverlay(IntPtr hwnd, int x, int y)
    {
        if (hwnd != IntPtr.Zero) SetWindowPos(hwnd, DesktopLayer ? HwndBottom : HwndTopmost, x, y, 0, 0, SwpNoActivate | 0x1);
    }
    private bool _shown;
    public void Hide()
    {
        if (_hwnd != IntPtr.Zero && (_shown || IsWindowVisible(_hwnd))) ShowWindow(_hwnd, 0);
        _shown = false;
    }
    public void Show()
    {
        if(_overlay!=0){PlaceBelow(_overlay);return;}
        if (!_shown && _hwnd != IntPtr.Zero) ShowWindow(_hwnd, 4);
        _shown = true;
    }
    public void Dispose()
    {
        if (_native != IntPtr.Zero) { LumeAcrylicDestroy(_native); _native = IntPtr.Zero; }
        if (_hwnd != IntPtr.Zero) { DestroyWindow(_hwnd); _hwnd = IntPtr.Zero; }
        UnregisterClass(_className,GetModuleHandle(null));
    }
}
