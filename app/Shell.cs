using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using static Murmur.Ui;
using Forms=System.Windows.Forms;

namespace Murmur;

internal sealed partial class Shell : Window
{
    readonly Profile data;
    readonly Vault vault;
    readonly Grid root=new(), side=new();
    readonly StackPanel page=Col();
    readonly ScrollViewer scroll=new(){ VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
    readonly Border overlay=Box(null,"#9507070B",0);
    readonly Border toast=Box(null,ControlFill,10,"#444444",14);
    readonly DispatcherTimer toastTimer=new(){Interval=TimeSpan.FromSeconds(4)};
    readonly DispatcherTimer clock=new(){Interval=TimeSpan.FromSeconds(5)};
    readonly BitmapFrame brand;
    Desktop? desktop;
    Forms.NotifyIcon? tray;
    Action? exitModal;
    string section="Dictation";
    DateTime today=DateTime.Today;
    bool closing;

    // Let Windows own caption buttons, drag, snap layouts, the system menu and resize.
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);

    void StyleCaption()
    {
        if (SystemParameters.HighContrast) return;
        var hwnd=new WindowInteropHelper(this).Handle;
        int dark=1, background=0x211E1E, foreground=0xF5F5F5;
        DwmSetWindowAttribute(hwnd,20,ref dark,4);
        DwmSetWindowAttribute(hwnd,35,ref background,4);
        DwmSetWindowAttribute(hwnd,36,ref foreground,4);
    }

    public Shell(Profile profile,Vault vault,bool preview=false)
    {
        data=profile;
        this.vault=vault;
        if (data.Shortcut<0 || data.Shortcut>=Desktop.Shortcuts.Length) data.Shortcut=0;
        Title="Murmur";
        FontFamily=Face;
        WindowStyle=WindowStyle.SingleBorderWindow;
        ResizeMode=ResizeMode.CanResize;
        SourceInitialized+=(_,_)=>StyleCaption();
        Background=Paint(CanvasFill);
        root.Background=Paint(CanvasFill);
        UseLayoutRounding=true;
        TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        var area=SystemParameters.WorkArea;
        Width=Math.Min(1090,area.Width*.95);
        Height=Math.Min(770,area.Height*.95);
        MinWidth=Math.Min(855,area.Width*.95);
        MinHeight=Math.Min(570,area.Height*.95);
        var iconUri=new Uri("pack://application:,,,/Murmur;component/Murmur.ico");
        var decoder=BitmapDecoder.Create(iconUri,BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        brand=decoder.Frames.MaxBy(f=>f.PixelWidth)!;
        Icon=brand;
        Content=root;
        var layout=new Grid();
        layout.ColumnDefinitions.Add(new(){Width=new(218)});
        layout.ColumnDefinitions.Add(new());
        root.Children.Add(layout);
        var sidebar=Box(side,SidebarFill,0);
        layout.Children.Add(sidebar);
        Grid.SetColumn(scroll,1);
        layout.Children.Add(scroll);
        page.MaxWidth=1050;
        scroll.Content=page;
        StateChanged+=(_,_)=>
        {
            if(WindowState==WindowState.Minimized && tray!=null && data.Tray) Hide();
            if(WindowState!=WindowState.Minimized && deferredRefresh && IsVisible)Refresh();
        };
        root.SizeChanged+=(_,_)=>{
            FitWave();
            double x=root.ActualWidth<970?26:40;
            page.Margin=new(x,root.ActualHeight<630?21:31,x,root.ActualHeight<630?8:24);
            layout.ColumnDefinitions[0].Width=new(root.ActualWidth<970?182:218);
        };
        overlay.Visibility=Visibility.Collapsed;
        overlay.MouseLeftButtonDown+=(_,ev)=>{if(ev.OriginalSource==overlay) Dismiss();};
        root.Children.Add(overlay);
        toast.Visibility=Visibility.Collapsed;
        toast.HorizontalAlignment=HorizontalAlignment.Center;
        toast.VerticalAlignment=VerticalAlignment.Bottom;
        toast.Margin=new(18,0,18,24);
        toast.IsHitTestVisible=false;
        root.Children.Add(toast);
        toastTimer.Tick+=(_,_)=>{toast.Visibility=Visibility.Collapsed;toastTimer.Stop();};
        PreviewMouseLeftButtonUp+=(_,ev)=>{
            if(Mouse.Captured!=this)return;
            ev.Handled=true;
            Mouse.Capture(null);
            desktop?.MouseReleased();
        };
        PreviewKeyDown+=(_,ev)=>
        {
            if(desktop?.HandleLocalKey(ev)==true){ev.Handled=true;return;}
            if(captureShortcut!=null){CaptureKey(ev);return;}
            if(ev.Key!=Key.Escape) return;
            if(overlay.IsVisible) Dismiss();
            else if(IsBusy) CancelRecording();
        };
        PreviewKeyUp+=(_,ev)=>{
            if(desktop?.HandleLocalKey(ev)==true)ev.Handled=true;
        };
        Navigate("Dictation");
        if (preview) return;
        SourceInitialized+=(_,_)=>
        {
            if(!ListenForShortcut().Bound) Notify("Shortcut in use. Choose another in Settings.",true);
            using var stream=Application.GetResourceStream(iconUri).Stream;
            var menu=new Forms.ContextMenuStrip();
            menu.Items.Add("Open Murmur",null,(_,_)=>Dispatcher.Invoke(BringBack));
            menu.Items.Add("Start or stop dictation",null,(_,_)=>Dispatcher.Invoke(()=>Hotkey(false,true)));
            menu.Items.Add("Quit",null,(_,_)=>Dispatcher.Invoke(Close));
            tray=new Forms.NotifyIcon{Text="Murmur",Icon=new System.Drawing.Icon(stream,32,32),ContextMenuStrip=menu,Visible=true};
            tray.MouseClick+=(_,e)=>{if(e.Button==Forms.MouseButtons.Left) Dispatcher.Invoke(BringBack);};
            clock.Tick+=(_,_)=>{
                if(!IsVisible || WindowState==WindowState.Minimized)return;
                if (today!=DateTime.Today) { today=DateTime.Today; if(section is "Usage" or "Dictation") Refresh(); }
                refreshGroqBars?.Invoke(DateTimeOffset.Now);
                UpdateRemaining();
            };
            void UpdateClock() => clock.IsEnabled=IsVisible && WindowState!=WindowState.Minimized;
            IsVisibleChanged+=(_,_)=>UpdateClock();
            StateChanged+=(_,_)=>UpdateClock();
            UpdateClock();
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,()=>{
                if(closing)return;
                hud??=new Capsule();
                new WindowInteropHelper(hud).EnsureHandle();
            });
        };
        Closed+=(_,_)=>
        {
            closing=true;
            clock.Stop();
            toastTimer.Stop();
            exitModal?.Invoke();
            CancelRecording();
            desktop?.Dispose();
            if(tray!=null){tray.Visible=false;tray.ContextMenuStrip?.Dispose();tray.Icon?.Dispose();tray.Dispose();}
            hud?.Close();
        };
    }

    internal Desktop ListenForShortcut()
    {
        desktop??=new(this,data.Hotkey,cancel=>Hotkey(cancel));
        desktop.WatchShortcut(data.Hold);
        return desktop;
    }

    // SourceInitialized installs the shortcut and the notification icon.
    // Create the handle without ever showing or activating the main window.
    internal void StartInTray() => new WindowInteropHelper(this).EnsureHandle();

    public void BringBack()
    {
        Show();
        if(WindowState==WindowState.Minimized) WindowState=WindowState.Normal;
        if(deferredRefresh)Refresh();
        Activate();
    }
    void Notify(string message,bool error=false)
    {
        toastTimer.Stop();
        toast.Background=Paint(error?"#883548":ControlFill);
        toast.Child=Note(message,13.5,White);
        toast.Visibility=Visibility.Visible;
        toastTimer.Start();
    }
    bool Save(bool notify=true)
    {
        try { vault.Save(data); return true; }
        catch
        {
            if(notify)Notify("Could not save locally. Check access to your Murmur folder.",true);
            return false;
        }
    }
    static void Open(string url)
    {
        try { Process.Start(new ProcessStartInfo(url){UseShellExecute=true}); }
        catch { MessageBox.Show("Could not open "+url,"Murmur"); }
    }
    void BuildSide()
    {
        side.Children.Clear();
        var logo=Row(new Image{Source=brand,Width=31,Height=31},Txt("Murmur",21,Ink,true).Gap(10));
        var top=Col(logo.Gap(9,0,0,23)).Gap(14,29,14);
        side.Children.Add(top);
        void Nav(StackPanel parent,string title,string icon)
        {
            bool active=title==section;
            var row=Row(Icon(icon,19,active?Accent:Muted,active?2.15:1.9),
                Txt(title,14.5,active?Ink:"#C2C2CC",active).Gap(12));
            var btn=Btn(row,()=>Navigate(title),null,active?"#34343B":"Transparent",11);
            AutomationProperties.SetName(btn,title);
            btn.Height=40;
            btn.Padding=new(14,0,0,0);
            btn.HorizontalContentAlignment=HorizontalAlignment.Left;
            parent.Children.Add(btn.Gap(bottom:4));
        }
        Nav(top,"Dictation","wave");
        Nav(top,"History","history");
        Nav(top,"Dictionary","book");
        Nav(top,"Snippets","snippets");
        Nav(top,"Usage","usage");
        var bottom=Col().Gap(14,0,14,15);
        bottom.VerticalAlignment=VerticalAlignment.Bottom;
        Nav(bottom,"API keys","key");
        Nav(bottom,"Settings","settings");
        bottom.Children.Add(Rule().Gap(8,11,8,11));
        var e=data.Active;
        bool has=data.Key(e).Length>0;
        var details=Row(Logo(e,34),Col(Txt(e.Provider,14,Ink,true),
            Txt(has?"Key saved":"Add API key",12,has?Good:Muted).Gap(top:2)).Gap(10));
        var account=Btn(Pair(details,Icon("chevrons",16,Subtle)),PickEngine,"Choose transcription model");
        account.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        account.Padding=new(7);
        bottom.Children.Add(account);
        side.Children.Add(bottom);
    }
    internal void Navigate(string name)
    {
        if (overlay.Visibility==Visibility.Visible) Dismiss();
        if (IsBusy && name!="Dictation"){Notify("Finish or cancel your recording first.");return;}
        section=name;
        Refresh();
        scroll.ScrollToHome();
    }
    bool deferredRefresh;
    void RefreshDictation()
    {
        if(!IsVisible || WindowState==WindowState.Minimized){deferredRefresh=true;return;}
        Refresh();
    }
    void Refresh()
    {
        deferredRefresh=false;
        page.Children.Clear();
        refreshGroqBars=null;
        remainingLabel=null; remainingDetail=null; ribbon=null; wavePanel=null; elapsed=null;
        BuildSide();
        switch(section)
        {
            case "Dictation": Home();break;
            case "History": History();break;
            case "Dictionary": PhrasePage(false);break;
            case "Snippets": PhrasePage(true);break;
            case "Usage": Usage();break;
            case "API keys": ApiKeys();break;
            case "Settings": Settings();break;
        }
    }
    void Heading(string title,UIElement? actions=null)
    {
        var text=Txt(title,29,Ink,true);
        page.Children.Add(Pair(text,actions ?? new Border()).Gap(bottom:24));
    }
    void Modal(string title,FrameworkElement content,Action? onClose=null,double width=448)
    {
        if (overlay.Visibility==Visibility.Visible) Dismiss();
        exitModal=onClose;
        var close=Btn(Icon("close",15,Muted,2.2),Dismiss,"Dismiss",ControlFill,15);
        close.Width=close.Height=29;
        var pane=Col(Pair(Txt(title,21,Ink,true),close).Gap(bottom:18),content);
        var panel=Box(new ScrollViewer{Content=pane,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},Sheet,22,"#484850",24);
        panel.MaxWidth=width;
        panel.Margin=new(24,19,24,19);
        panel.VerticalAlignment=VerticalAlignment.Center;
        panel.Effect=new DropShadowEffect{BlurRadius=42,ShadowDepth=10,Opacity=.48};
        overlay.Child=panel;
        overlay.Visibility=Visibility.Visible;
        KeyboardNavigation.SetTabNavigation(panel,KeyboardNavigationMode.Cycle);
        side.IsEnabled=scroll.IsEnabled=false;
        close.Focus();
    }
    void Dismiss()
    {
        overlay.Child=null;
        overlay.Visibility=Visibility.Collapsed;
        side.IsEnabled=scroll.IsEnabled=true;
        var action=exitModal;
        exitModal=null;
        action?.Invoke();
    }
    void Confirm(string title,string detail,string label,Action go)
    {
        var buttons=Row(Link("Cancel",Dismiss,Muted).Gap(right:12),ActionBtn(label,()=>{Dismiss();go();},true));
        buttons.HorizontalAlignment=HorizontalAlignment.Right;
        Modal(title,Col(Note(detail,14),buttons.Gap(top:22)));
    }
    void Choose(string title,IEnumerable<(string Label,string Value)> list,string selected,Action<string> pick)
    {
        var items=Col();
        foreach (var (label,value) in list)
        {
            var btn=Btn(Pair(Txt(label,14,value==selected?Accent:Ink,value==selected),
                value==selected?Icon("check",17,Accent):new Border()),()=>{Dismiss();pick(value);},label,
                value==selected?Selected:"Transparent");
            btn.Padding=new(12,10,12,10);
            btn.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            items.Children.Add(btn.Gap(bottom:3));
        }
        Modal(title,items,width:400);
    }
}
