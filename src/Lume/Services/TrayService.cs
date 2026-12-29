using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace Lume.Services;

/// <summary>Notification-area presence and its compact menu.</summary>
public sealed class TrayService : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly Forms.ContextMenuStrip _menu;
    private readonly Forms.ToolStripMenuItem _settingsItem;
    private readonly Forms.ToolStripMenuItem _showItem;
    private readonly Forms.ToolStripMenuItem _topmostItem;
    private readonly Forms.ToolStripMenuItem _lockedItem;
    private readonly Forms.ToolStripMenuItem _startupItem;
    private readonly Drawing.Font _regularFont;
    private readonly Drawing.Font _boldFont;
    private readonly Drawing.Icon _trayIcon;
    private bool _disposed;

    public event Action? ToggleVisibilityRequested;
    internal event Action? LeftClickRequested,ConfigRequested;
    public event Action? AboutRequested;
    public event Action? OpenSettingsRequested;
    public event Action? TopmostToggleRequested;
    public event Action? LockedToggleRequested;
    public event Action? StartupToggleRequested;
    public event Action? ExitRequested;

    internal event Action? CloudRequested;
    internal void ShowCloud(CloudReport report)
    {
        if(!_disposed)_icon.ShowBalloonTip(8000,report.Issue==CloudIssue.Upgrade?Ui.T("请更新网易云音乐"):Ui.T("Foxdrop · 网易云同步"),
            Ui.Status(report.Caption)+Ui.T(" 点击查看设置。"),Forms.ToolTipIcon.Info);
    }

    public TrayService()
    {
        _regularFont = new Drawing.Font("Microsoft YaHei UI", 9.5f, Drawing.FontStyle.Regular, Drawing.GraphicsUnit.Point);
        _boldFont = new Drawing.Font("Microsoft YaHei UI", 9.5f, Drawing.FontStyle.Bold, Drawing.GraphicsUnit.Point);
        _menu = new Forms.ContextMenuStrip
        {
            ShowImageMargin=false, ShowCheckMargin=false, Font=_regularFont,
            Padding=new Forms.Padding(6,6,6,6), AutoSize=false, DropShadowEnabled=true
        };
        _trayIcon = LoadIcon();
        _menu.Renderer=new TrayRenderer(_trayIcon);
        var header=MakeItem("Foxdrop",()=>{},true);
        header.Enabled=false;header.Name="brand";
        _settingsItem=MakeItem("设置",()=>OpenSettingsRequested?.Invoke(),true,"\uE713");
        _showItem=MakeItem("隐藏挂件",()=>ToggleVisibilityRequested?.Invoke(),false,"\uED1A");
        _topmostItem=MakeItem("始终置顶",()=>TopmostToggleRequested?.Invoke(),false,"\uE718");
        _lockedItem=MakeItem("锁定位置",()=>LockedToggleRequested?.Invoke(),false,"\uE72E");
        _startupItem=MakeItem("开机自启",()=>StartupToggleRequested?.Invoke(),false,"\uE7E8");
        foreach(var row in new[]{_topmostItem,_lockedItem,_startupItem})row.Name="toggle";
        var quit=MakeItem("退出 Foxdrop",()=>ExitRequested?.Invoke(),false,"\uE7E8");quit.Name="exit";
        _menu.Items.AddRange(new Forms.ToolStripItem[]{
            header,new Forms.ToolStripSeparator(),_settingsItem,
            MakeItem("配置码",()=>ConfigRequested?.Invoke(),false,"\uE8C8"),
            _showItem,new Forms.ToolStripSeparator(),_topmostItem,_lockedItem,_startupItem,
            new Forms.ToolStripSeparator(),MakeItem("关于 Foxdrop",()=>AboutRequested?.Invoke(),false,"\uE946"),quit
        });
        _menu.Opening+=(_,_)=>{
            var renderer=(TrayRenderer)_menu.Renderer;
            renderer.Dark=Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1) is 0;
            int U(int value)=>(int)Math.Round(value*_menu.DeviceDpi/96d);
            _menu.Padding=new Forms.Padding(U(6));
            int height=_menu.Padding.Vertical;
            foreach(Forms.ToolStripItem item in _menu.Items){
                item.AutoSize=false;
                item.Margin=Forms.Padding.Empty;
                item.Size=new Drawing.Size(U(218),U(item is Forms.ToolStripSeparator?9:item.Name=="brand"?46:36));
                height+=item.Height;
            }
            _menu.Size=new Drawing.Size(U(218)+_menu.Padding.Horizontal,height);
        };
        _menu.HandleCreated+=(_,_)=>{int round=2;DwmSetWindowAttribute(_menu.Handle,33,ref round,4);};
        _icon = new Forms.NotifyIcon
        {
            Icon = _trayIcon,
            Text = "Foxdrop",
            Visible = true,
            ContextMenuStrip = _menu
        };
        _icon.BalloonTipClicked+=(_,_)=>CloudRequested?.Invoke();
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left) LeftClickRequested?.Invoke();
        };
    }

    private Forms.ToolStripMenuItem MakeItem(string text, Action action, bool bold = false,string glyph="")
    {
        var item = new Forms.ToolStripMenuItem(Ui.T(text))
        {
            AccessibleDescription=text, Tag=glyph,
            Font = bold ? _boldFont : _regularFont,
            Padding = new Forms.Padding(4, 4, 8, 4),
            CheckOnClick = false
        };
        item.Click += (_, _) => action();
        return item;
    }

    internal void Localize()
    {
        foreach(Forms.ToolStripMenuItem item in _menu.Items.OfType<Forms.ToolStripMenuItem>())
            if(item.AccessibleDescription is string source)item.Text=Ui.T(source);
    }

    public void UpdateState(bool visible, bool topmost, bool locked, bool startup)
    {
        if (_disposed) return;
        _showItem.AccessibleDescription = visible ? "隐藏挂件" : "显示挂件";
        _showItem.Text=Ui.T(_showItem.AccessibleDescription);
        _showItem.Tag=visible?"\uED1A":"\uE7B3";
        _topmostItem.Checked = topmost;
        _lockedItem.Checked = locked;
        _startupItem.Checked = startup;
    }

    private static Drawing.Icon LoadIcon()
    {
        try
        {
            var resource = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/foxdrop.ico"));
            if (resource is not null)
            {
                using Stream stream = resource.Stream;
                return new Drawing.Icon(stream, 32, 32);
            }
        }
        catch (Exception ex)
        {
            AppLog.Info($"Tray icon resource failed: {ex.Message}");
        }
        try
        {
            string? exe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exe))
            {
                var extracted = Drawing.Icon.ExtractAssociatedIcon(exe);
                if (extracted is not null) return extracted;
            }
        }
        catch
        {
            // Fall through to the stock icon.
        }
        return Drawing.SystemIcons.Application;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _icon.Visible = false;
        _icon.Dispose();
        if(_menu.Renderer is TrayRenderer renderer)renderer.Dispose();
        _menu.Dispose();
        _regularFont.Dispose();
        _boldFont.Dispose();
        _trayIcon.Dispose();
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint handle,int attribute,ref int value,int size);

    private sealed class TrayRenderer(Drawing.Icon logo) : Forms.ToolStripRenderer,IDisposable
    {
        readonly Drawing.Font glyph=new("Segoe MDL2 Assets",11);
        readonly Drawing.Font small=new("Segoe UI",8.5f);
        public bool Dark;
        Drawing.Color Tone(int light,int dark)=>Drawing.Color.FromArgb(unchecked((int)0xff000000)|(Dark?dark:light));
        Drawing.Color Ink=>Tone(0x203332,0xe5f2ef);
        Drawing.Color Muted=>Tone(0x536c69,0xadc1bd);
        Drawing.Color Accent=>Tone(0x007565,0x5cdbc2);
        public void Dispose(){glyph.Dispose();small.Dispose();}
        protected override void OnRenderToolStripBackground(Forms.ToolStripRenderEventArgs e)
            =>e.Graphics.Clear(Tone(0xf9fcfb,0x192321));
        protected override void OnRenderToolStripBorder(Forms.ToolStripRenderEventArgs e){}
        protected override void OnRenderSeparator(Forms.ToolStripSeparatorRenderEventArgs e)
        {
            using var p=new Drawing.Pen(Tone(0xe0e9e7,0x344442));
            int pad=e.Item.Width/18;
            e.Graphics.DrawLine(p,pad,e.Item.Height/2,e.Item.Width-pad,e.Item.Height/2);
        }
        protected override void OnRenderItemCheck(Forms.ToolStripItemImageRenderEventArgs e){}
        protected override void OnRenderItemText(Forms.ToolStripItemTextRenderEventArgs e){}
        protected override void OnRenderMenuItemBackground(Forms.ToolStripItemRenderEventArgs e)
        {
            var g=e.Graphics;
            var row=(Forms.ToolStripMenuItem)e.Item;
            int w=row.Width,h=row.Height;
            int U(int x)=>(int)Math.Round(x*w/218d);
            g.SmoothingMode=Drawing.Drawing2D.SmoothingMode.AntiAlias;
            void Pill(int x,int y,int width,int height,int radius,Drawing.Color color){
                using var b=new Drawing.SolidBrush(color);
                using var p=new Drawing.Drawing2D.GraphicsPath();
                int d=radius*2;
                p.AddArc(x,y,d,d,180,90);p.AddArc(x+width-d,y,d,d,270,90);
                p.AddArc(x+width-d,y+height-d,d,d,0,90);p.AddArc(x,y+height-d,d,d,90,90);
                p.CloseFigure();g.FillPath(b,p);
            }
            void Label(string text,Drawing.Font font,int x,int width,Drawing.Color color,bool right=false)=>
                Forms.TextRenderer.DrawText(g,text,font,new Drawing.Rectangle(U(x),0,U(width),h),color,
                    Forms.TextFormatFlags.NoPadding|Forms.TextFormatFlags.SingleLine|Forms.TextFormatFlags.VerticalCenter|
                    Forms.TextFormatFlags.NoPrefix|(right?Forms.TextFormatFlags.Right:Forms.TextFormatFlags.Left));
            if(row.Name=="brand"){
                g.DrawIcon(logo,new Drawing.Rectangle(U(10),(h-U(24))/2,U(24),U(24)));
                Label(row.Text!,row.Font,42,113,Ink);Label(typeof(TrayService).Assembly.GetName().Version!.ToString(3),small,155,50,Muted,true);return;
            }
            bool exit=row.Name=="exit", hot=row.Selected;
            var tone=exit?Tone(0xae3938,0xff9c91):hot||row.Checked?Accent:Muted;
            if(hot)Pill(0,0,w,h,U(8),exit?Tone(0xfce9e7,0x472b2b):Tone(0xdef2ec,0x29473f));
            Label((string)row.Tag!,glyph,13,24,tone);
            Label(row.Text!,row.Font,42,125,exit||hot?tone:Ink);
            if(row.Name=="toggle"){
                Pill(U(176),(h-U(16))/2,U(29),U(16),U(8),row.Checked?Accent:Tone(0xbdccc9,0x536663));
                using var knob=new Drawing.SolidBrush(row.Checked&&Dark?Tone(0xffffff,0x123a33):Drawing.Color.White);
                g.FillEllipse(knob,U(row.Checked?191:178),(h-U(12))/2,U(12),U(12));
            }
        }
    }
}
