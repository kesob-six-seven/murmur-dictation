using System.Windows;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media;

namespace Murmur;

public partial class App : Application
{
    Mutex? instance;
    EventWaitHandle? show;
    RegisteredWaitHandle? listener;
    // Off-screen tests pump the WPF dispatcher to exercise timed input.
    internal bool Preview { get; init; }
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if(Preview)return;
        // On Windows on Arm the accelerated WPF renderer retained hundreds
        // of MiB across page changes, even after hiding the window.
        if(RuntimeInformation.OSArchitecture==Architecture.Arm64)
            RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
        bool tray=e.Args.Contains("--tray");
        instance=new Mutex(true,@"Local\Murmur.Dictation.98ab14",out bool created);
        show=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\Murmur.Show.98ab14");
        if (!created)
        {
            if(!tray)show.Set();
            Shutdown();
            return;
        }
        var vault = Vault.Local();
        Profile profile;
        try { profile=vault.Load(); }
        catch
        {
            MessageBox.Show("Murmur cannot read the encrypted profile in %LOCALAPPDATA%\\Murmur. It has been left untouched. Use the original Windows account or move profile.dat to a backup folder to start fresh.","Murmur");
            Shutdown();
            return;
        }
        var window=new Shell(profile,vault);
        MainWindow=window;
        listener=ThreadPool.RegisterWaitForSingleObject(show,(_,_) =>
            Dispatcher.BeginInvoke(window.BringBack),null,Timeout.Infinite,false);
        if(tray)window.StartInTray();
        else window.Show();
    }
    protected override void OnExit(ExitEventArgs e)
    {
        listener?.Unregister(null);
        show?.Dispose();
        instance?.Dispose();
        base.OnExit(e);
    }
}
