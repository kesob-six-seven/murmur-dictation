using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Murmur;

// Exercise the real Windows shortcut on a hidden listener while a second
// window has focus. No microphone, profile, clipboard or provider involved.
static class ShortcutProbe
{
    public static void Run()
    {
        var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
        var hidden=new Window();
        var status=new TextBlock {Margin=new Thickness(16),FontSize=16};
        var target=new Window {Title="Murmur shortcut test",Width=400,Height=140,
            WindowStartupLocation=WindowStartupLocation.CenterScreen,Content=status};
        var combo=new Desktop.Combo(4,40);
        long start=0,elapsed=0;
        int presses=0,releases=0,confirmed=0;
        Desktop? listener=null;
        void Update()
        {
            status.Text=$"Press {combo.Label}   ·   Microphone disabled\nStarts {presses}   Releases {releases}   Confirmed {confirmed}\nLast hold {elapsed} ms";
            Console.WriteLine(status.Text);
        }
        void Start(bool cancel)
        {
            if(cancel || !listener!.BeginHold((int)combo.Key,ok=>{
                releases++;
                if(ok)confirmed++;
                elapsed=Environment.TickCount64-start;
                Update();
            }))return;
            presses++;
            start=Environment.TickCount64;
            Update();
        }
        using var binding=listener=new Desktop(hidden,combo,Start);
        if(!binding.Bound)throw new InvalidOperationException("Shortcut in use.");
        binding.WatchShortcut(true);
        Update();
        var timer=new DispatcherTimer {Interval=TimeSpan.FromMinutes(2)};
        timer.Tick+=(_,_)=>target.Close();
        timer.Start();
        target.Closed+=(_,_)=>app.Shutdown();
        app.Run(target);
    }
}
