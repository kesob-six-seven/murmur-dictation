using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Diagnostics;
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
        var target=new Window {Title="Murmur shortcut test",Width=460,Height=158,
            WindowStartupLocation=WindowStartupLocation.CenterScreen,Content=status};
        var combo=new Desktop.Combo(4,40);
        long start=0,elapsed=0;
        int presses=0,releases=0,confirmed=0;
        Desktop? listener=null;
        var clock=Stopwatch.StartNew();
        void Trace(string action) => Console.WriteLine($"{clock.ElapsedMilliseconds} ms  {action}");
        void Update()
        {
            var duration=presses==releases?elapsed:Environment.TickCount64-start;
            status.Text=$"Hold {combo.Label} for 3 seconds   ·   Microphone disabled\nStarts {presses}   Releases {releases}   Confirmed {confirmed}\n{(presses==releases?"Last hold":"HOLDING")} {duration} ms";
        }
        void Start(bool cancel)
        {
            if(cancel || !listener!.BeginHold((int)combo.Key,ok=>{
                releases++;
                if(ok)confirmed++;
                elapsed=Environment.TickCount64-start;
                Trace($"Finish {releases}, duration {elapsed} ms, confirmed={ok}");
                Update();
            }))return;
            presses++;
            start=Environment.TickCount64;
            Trace($"Start {presses}");
            Update();
        }
        using var binding=listener=new Desktop(hidden,combo,Start);
        if(!binding.Bound)throw new InvalidOperationException("Shortcut in use.");
        binding.WatchShortcut(true);
        Update();
        var meter=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(50)};
        meter.Tick+=(_,_)=>{if(presses!=releases)Update();};
        meter.Start();
        var timer=new DispatcherTimer {Interval=TimeSpan.FromMinutes(2)};
        timer.Tick+=(_,_)=>target.Close();
        timer.Start();
        target.Closed+=(_,_)=>app.Shutdown();
        app.Run(target);
    }
}
