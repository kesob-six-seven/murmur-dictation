using System.IO;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Murmur;

static class Program
{
    [DllImport("user32.dll",EntryPoint="PostMessageW")]
    static extern bool PostMessage(IntPtr hwnd,int message,IntPtr id,IntPtr data);
    static int count;
    static void Check(bool condition, string message)
    {
        if(!condition) throw new Exception(message);
        count++;
    }
    [STAThread]
    static void Main(string[] args)
    {
        var folder=Path.GetFullPath(".build/test-output");
        Directory.CreateDirectory(folder);
        if(args.Contains("--shortcut-probe"))
        {
            ShortcutProbe.Run();
            return;
        }
        if(args.Contains("--memory-probe"))
        {
            if(args.Contains("--software"))RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
            var probe=new App{Preview=true};
            probe.InitializeComponent();
            probe.ShutdownMode=ShutdownMode.OnExplicitShutdown;
            var window=new Shell(new Profile(),new Vault(Path.Combine(folder,"probe.dat")),true){
                ShowActivated=false,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.Manual,
                Left=SystemParameters.VirtualScreenLeft-1600,Top=0
            };
            void Report(string phase)
            {
                Pump(800);
                using var proc=Process.GetCurrentProcess();
                Console.WriteLine($"{phase} private {proc.PrivateMemorySize64/1048576} MiB, working set {proc.WorkingSet64/1048576} MiB, managed {GC.GetTotalMemory(false)/1048576} MiB");
            }
            window.Show();
            Report("Open");
            for(int i=0;i<10;i++){
                window.Navigate("Settings");
                Pump(60);
                window.Navigate("Dictation");
                Pump(60);
            }
            Report("After navigation");
            window.WindowState=WindowState.Minimized;
            window.Hide();
            Report("Hidden");
            window.Close();
            return;
        }
        var pcm=new byte[32000];
        for (int i=0;i<16000;i++)
            BitConverter.TryWriteBytes(pcm.AsSpan(i*2), (short)(2000*Math.Sin(2*Math.PI*440*i/16000)));
        var stream=Recorder.BeginWave();
        stream.Capacity=65536;
        stream.Write(pcm);
        Check(Recorder.FinishWave(stream,0).Count==0,"A silent recording produces no upload");
        using var tap=Recorder.BeginWave();
        tap.Write(pcm,0,3200);
        Check(Recorder.FinishWave(tap,.1).Count==0,"A quick tap ends silently");
        var wave=Recorder.FinishWave(stream,.1);
        using var padded=Recorder.BeginWave();
        padded.Write(new byte[32000]);
        padded.Write(pcm);
        padded.Write(new byte[32000]);
        var trimmed=Recorder.FinishWave(padded,.1);
        Check(trimmed.Count is >=44840 and <=44844 && trimmed.AsSpan().IndexOf(pcm)>=6400,
            "Trim upload silence without changing speech samples");
        Check(ReferenceEquals(wave.Array,stream.GetBuffer()) && wave.Count<stream.Capacity,"Reuse audio buffer without exposing spare capacity");
        stream.Dispose();
        Check(wave.Count==32044 && BitConverter.ToInt32(wave.AsSpan(24))==16000 && BitConverter.ToInt32(wave.AsSpan(40))==32000
            && Encoding.ASCII.GetString(wave.AsSpan(0,4))=="RIFF" && wave.AsSpan(44).SequenceEqual(pcm),"WAV format");
        HoldTiming();
        Check(Limit.Duration("1h2m3.5s250ms")==TimeSpan.FromSeconds(3723.75),"Reset parse");
        Check(Limit.Duration("2m59.56s")==TimeSpan.FromSeconds(179.56),"Fractional reset");
        Check(Limit.Duration("bad")==null && Limit.Duration("10h invalid")==null,"Invalid reset");
        Check(Profile.Format(" Um, thanks, new line hello  there. ",true)=="Thanks\r\nHello there.","Cleanup");
        Check(Profile.Format("The new line is called UM. Say uh again.",true)=="The new line is called UM. Say uh again.","Keep literal words and acronyms");
        Check(Writing.Apply(new Profile{WritingStyle=WritingMode.Notes},"The next point is a new bullet design.")=="• The next point is a new bullet design.","Keep literal list phrases");
        Check(Profile.Format("Uhh... i’ll check. send it, new paragraph i agree!",true)=="I’ll check. Send it\r\n\r\nI agree!","Spoken formatting and capitalization");
        Check(Profile.Format("Um, new line",false)=="Um, new line","Verbatim");
        using var http=new HttpClient(new Fake());
        var client=new Transcriber(http);
        Network(client,wave).GetAwaiter().GetResult();
        Pipeline(client,wave).GetAwaiter().GetResult();
        AudioWindows();
        var profile=new Profile();
        var provider=Engine.All[0];
        for(int i=0;i<111;i++)profile.Record(provider,"Three words here.",5,DateTimeOffset.Now);
        Check(profile.History.Count==100,"History limit");
        profile.KeepHistory=false;
        profile.Record(provider,"This should not persist",10,DateTimeOffset.Now);
        Check(profile.History.Count==100 && profile.Month(DateTime.Today,"Groq").Requests==112,"Opt out / totals");
        Check(profile.Month(DateTime.Today,"OpenAI").Requests==0,"Provider isolation");
        profile.SetKey(provider,"mock-secret");
        var path=Path.Combine(folder,"encrypted-test.dat");
        var vault=new Vault(path);
        vault.Save(profile);
        Check(!Encoding.UTF8.GetString(File.ReadAllBytes(path)).Contains("mock-secret"),"No plaintext");
        var saved=vault.Load();
        Check(saved.Key(provider)=="mock-secret" && saved.History.Count==100,"DPAPI round trip");
        saved.History.Clear();
        Check(saved.GroqRemaining(DateTimeOffset.Now).Hour.UsedSeconds==565,"Usage survives history cap, opt out, restart and deletion");
        var old=new Profile{History=[new(DateTimeOffset.Now,"Old",45,"Groq",1),new(DateTimeOffset.Now,"Other",3,"OpenAI",1)]};
        old.Record(provider,"New",15,DateTimeOffset.Now);
        Check(old.GroqRemaining(DateTimeOffset.Now).Hour.UsedSeconds==60,"Seed old Groq clips once before recording");
        vault.Save(old);
        Check(vault.Load().GroqRemaining(DateTimeOffset.Now).Day.UsedSeconds==60,"No reseeding on restart");
        saved.Limits[provider.Model]=new(1,100,DateTimeOffset.Now,null);
        saved.SetKey(provider,"another-test-key");
        Check(saved.Limits.Count==0,"Changed keys clear old limits");
        var local=new Profile{CleanUp=true};
        Check(local.Mode==WritingMode.Clean && Writing.Apply(local,"Um, good morning")=="Good morning","Legacy cleanup preference");
        local.WritingStyle=WritingMode.Original;
        local.Corrections.Add(new("open eye","OpenAI"));
        local.Corrections.Add(new("eye","I"));
        local.Corrections.Add(new("tail","A+B"));
        local.Corrections.Add(new("a+b","literal"));
        local.Snippets.Add(new("my signature","Regards,\r\nChris $1"));
        local.Snippets.Add(new("quote cost","The total is $100."));
        Check(Writing.Apply(local,"Try Open   Eye today. Eye!")=="Try OpenAI today. I!","Longest phrase, flexible case and spacing");
        Check(Writing.Apply(local,"cocktail, tail, a+b")=="cocktail, A+B, literal","Literal, whole-word, non-recursive substitution");
        Check(Writing.Apply(local,"MY SIGNATURE.")=="Regards,\r\nChris $1","Standalone multi-line expansion");
        Check(Writing.Apply(local,"Hello. Quote cost.")=="Hello. The total is $100.","Avoid duplicate punctuation");
        local.WritingStyle=WritingMode.Notes;
        Check(Writing.Apply(local,"Um, try Open Eye. Review it!")=="• Try OpenAI.\r\n• Review it!","Notes and dictionary");
        Check(Writing.Apply(local,"first; second, next point third")=="• First\r\n• Second\r\n• Third","Spoken and written list boundaries");
        Check(Writing.Apply(local,"My signature!")=="Regards,\r\nChris $1","Standalone snippet remains exact in Notes");
        vault.Save(local);
        var reloaded=vault.Load();
        Check(reloaded.Mode==WritingMode.Notes && Writing.Apply(reloaded,"My signature")=="Regards,\r\nChris $1","Saved styles and snippets");
        Check(!Encoding.UTF8.GetString(File.ReadAllBytes(path)).Contains("Chris"),"No plaintext snippets");
        Console.WriteLine("Core tests passed. Rendering WPF views.");
        var app=new App{Preview=true};
        app.InitializeComponent();
        app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
        var queuedProfile=new Profile();
        queuedProfile.SetKey(queuedProfile.Active,"queued");
        var destinations=new List<IntPtr>();
        var gate=new TaskCompletionSource<string>();
        var queuedShell=new Shell(queuedProfile,new Vault(Path.Combine(folder,"queue.dat")),true){
            Transcription=new Dictation(client,(_,destination,_)=>{
                destinations.Add(destination);
                return gate.Task;
            })
        };
        queuedShell.Dispatcher.Invoke(()=>{
            queuedShell.EnqueueClip(wave,1,41);
            queuedShell.EnqueueClip(default,0,42);
            queuedShell.EnqueueClip(wave,1,43);
        },DispatcherPriority.Normal);
        Pump(100);
        Check(destinations.SequenceEqual(new IntPtr[]{41}),"Only the first clip delivers while blocked");
        gate.SetResult("Copied");
        Pump(150);
        Check(destinations.SequenceEqual(new IntPtr[]{41,43}),"Back-to-back clips retain order and targets, skipping silence");
        queuedShell.Close();
        using var started=new AutoResetEvent(false);
        using var stopped=new AutoResetEvent(false);
        var slow=new Shell(queuedProfile,vault,true){
            OpenMic=(_,token)=>{
                started.Set();
                if(token.WaitHandle.WaitOne(2000))stopped.Set();
                throw new UserError("Simulated slow device");
            }
        };
        for(int i=0;i<2;i++)
        {
            slow.Dispatcher.Invoke(()=>slow.Toggle(IntPtr.Zero),DispatcherPriority.Normal);
            Check(started.WaitOne(1000),"Microphone opening starts without blocking the dispatcher");
            slow.Dispatcher.Invoke(()=>slow.Toggle(IntPtr.Zero),DispatcherPriority.Normal);
            Check(stopped.WaitOne(1000),"Release during device startup cancels only that attempt");
        }
        Pump(80);
        slow.Close();
        var hud=new Capsule{Preview=true};
        Check(!hud.IsHitTestVisible && !hud.Focusable && !hud.ShowActivated && !hud.ShowInTaskbar,
            "The recording indicator leaves focus and clicks with the target app");
        var indicator=(FrameworkElement)hud.Content;
        Check(hud.Width==100 && hud.Height==40 && VisualTreeHelper.GetChildrenCount(indicator)==0,
            "A single 100 × 40 waveform without text or controls");
        byte[] RenderIndicator(string name)
        {
            var size=new Size(hud.Width,hud.Height);
            indicator.Measure(size);
            indicator.Arrange(new Rect(size));
            indicator.UpdateLayout();
            var bitmap=new RenderTargetBitmap((int)size.Width*3,(int)size.Height*3,288,288,PixelFormats.Pbgra32);
            bitmap.Render(indicator);
            var encoder=new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var image=new MemoryStream();
            encoder.Save(image);
            File.WriteAllBytes(Path.Combine(folder,name+".png"),image.ToArray());
            return image.ToArray();
        }
        hud.Start();
        var quiet=RenderIndicator("Quiet");
        for(int i=0;i<11;i++)hud.Meter(.85);
        var active=RenderIndicator("Recording");
        Check(!active.SequenceEqual(quiet),"The waveform responds to speech");
        hud.Start();
        Check(quiet.SequenceEqual(RenderIndicator("Restarted")),"Each hold resets the waveform");
        Check(Recorder.Inputs().All(i=>i.Name!=null),"Input enumeration without opening a microphone");
        var p=new Profile();
        Check(Desktop.Shortcuts.Length==24 && Desktop.Shortcuts.Distinct().Count()==24,"Unique presets");
        Check(Desktop.Shortcuts.All(c=>c.Problem()==null),"Valid presets");
        string[] legacy=["Ctrl + Alt + Space","Ctrl + Shift + Space","Ctrl + Shift + D","Alt + Shift + D",
            "F9","Ctrl + Alt + D","Ctrl + Shift + M","Ctrl + Alt + M","Alt + Shift + Space","F8","F10","Alt + Shift + M"];
        Check(legacy.Select((label,i)=>new Profile{Shortcut=i}.Hotkey.Label==label).All(ok=>ok),"Existing preset indices");
        Check(new Profile{Shortcut=99}.Hotkey.Label=="Ctrl + Alt + Space","Invalid preset fallback");
        Check(new Desktop.Combo(7,75).Label=="Ctrl + Alt + Shift + K","Multi-modifier display");
        Check(new Desktop.Combo(2,86).Problem()!=null && new Desktop.Combo(0,27).Problem()!=null,"Protected keys");
        Check(new Desktop.Combo(0,123).Problem()!=null && new Desktop.Combo(0,16).Problem()!=null,"Reject F12 and lone modifier");
        Check(new Desktop.Combo(1,190).Label=="Alt + ." && new Desktop.Combo(8,54).Label=="Win + 6","Punctuation and digit");
        // A hidden native handle checks chrome setup and registration without activating a
        // visible window, touching the real user profile, or injecting system keystrokes.
        if(!args.Contains("--offscreen-only"))
        {
            var other=new Shell(p,vault,true);
            var second=new Window();
            var firstKey=new Desktop.Combo(7,132);
            var secondKey=new Desktop.Combo(7,133);
            int presses=0;
            using(var first=new Desktop(other,firstKey,_=>presses++))
            using(var next=new Desktop(second,secondKey,_=>{}))
            {
                Check(first.Bound && next.Bound,"Native registration");
                Check(!first.Bind(secondKey) && first.Bound && !next.Bind(firstKey),"Keep old shortcut on conflict");
                Check(first.Bind(new Desktop.Combo(7,134)) && next.Bind(firstKey),"Change shortcut and release the old one");
                int releases=0;
                void Released(bool confirmed){if(confirmed)releases++;}
                first.ShortcutPressed();
                first.ShortcutPressed();
                Pump(40);
                Check(!other.IsVisible && app.Windows.Cast<Window>().All(w=>!w.IsVisible) &&
                    new WindowInteropHelper(other).Handle!=IntPtr.Zero,"Test windows remain hidden with valid handles");
                Check(presses==1 && first.BeginHold(134,Released),"Coalesce queued presses and start one hold");
                Check(first.ListeningForRelease,"Subscribe to raw keyboard releases: "+first.RegistrationError);
                long before=Environment.TickCount64;
                first.OnKeyInput(16,1);
                first.OnKeyInput(134,0);
                first.OnKeyInput(133,1);
                Pump(230);
                Check(releases==0 && first.Holding && !first.BeginHold(134,Released),
                    $"Ignore modifier release, unrelated key-up and missing polls (elapsed {Environment.TickCount64-before} ms, releases {releases})");
                first.OnKeyInput(134,1);
                for(int i=0;i<30;i++)first.ShortcutPressed();
                Pump(160);
                Check(presses==1 && releases==0,"Repeats retract an early key-up without dispatching another press");
                first.OnKeyInput(134,1);
                first.OnKeyInput(134,1);
                Pump(200);
                Check(releases==1,"One finish on sustained key-up");
                Check(first.BeginHold(134,Released),"Rearm for second hold");
                first.CancelHold();
                first.ShortcutPressed();
                Pump(120);
                Check(presses==1 && !first.Holding && !first.BeginHold(134,Released),"Cancelling while still down blocks repeats");
                first.OnKeyInput(134,1);
                Pump(200);
                first.ShortcutPressed();
                Pump(40);
                Check(releases==1 && presses==2,"Cancel never transcribes and the next press works after release");
                var source=HwndSource.FromHwnd(new WindowInteropHelper(other).Handle)!;
                KeyEventArgs LocalKey(Key key,RoutedEvent ev) => new(Keyboard.PrimaryDevice,source,0,key){RoutedEvent=ev};
                Check(first.BeginHold(134,Released) && first.Holding,"Local hold active");
                Check(!first.HandleLocalKey(LocalKey(Key.LeftShift,Keyboard.PreviewKeyUpEvent)),
                    "Other keys remain available while holding");
                first.OnKeyInput(134,1);
                Check(first.HandleLocalKey(LocalKey(Key.F23,Keyboard.PreviewKeyDownEvent)),
                    "Intercept a local repeat before it reaches the rebuilt button");
                Pump(140);
                Check(releases==1 && first.Holding,"Local repeat keeps recording");
                Check(first.HandleLocalKey(LocalKey(Key.F23,Keyboard.PreviewKeyUpEvent)),"Local key-up reaches the hold");
                Pump(200);
                Check(releases==2 && !first.Holding,"Local key-up finishes once without a raw release");
                first.WatchShortcut(true);
                first.SampleShortcut(_=>false);
                first.SampleShortcut(k=>k is 134 or 16 or 91);
                first.SampleShortcut(k=>k is 134 or 16 or 17 or 18);
                Pump(40);
                Check(presses==2,"An extra modifier disarms the current press");
                first.SampleShortcut(_=>false);
                first.SampleShortcut(k=>k is 134 or 16 or 17 or 18);
                Pump(40);
                Check(presses==3,"Recover a missed hotkey with the test window hidden");
                first.SampleShortcut(_=>false);
                first.SampleShortcut(k=>k is 134 or 16 or 17 or 18);
                first.ShortcutPressed();
                Pump(40);
                Check(presses==4,"Native and fallback activation coalesce");
                first.OnKeyInput(134,1);
                first.OnKeyInput(134,0,k=>k==16);
                first.OnKeyInput(134,1);
                first.OnKeyInput(133,0,_=>true);
                Pump(40);
                Check(presses==4,"Unrelated and partially modified raw keys cannot start dictation");
                first.OnKeyInput(134,0,k=>k is 16 or 17 or 18);
                first.ShortcutPressed();
                Pump(40);
                Check(presses==5,"Raw key-down starts once even when Windows also sends WM_HOTKEY");
                first.OnKeyInput(134,1);
                first.WatchShortcut(false);
                first.OnKeyInput(134,0,k=>k is 16 or 17 or 18);
                Pump(40);
                Check(presses==5,"Toggle mode ignores the physical key fallback");
            }
            int starts=0,ends=0;
            Desktop? tray=null;
            using(var hidden=tray=new Desktop(other,firstKey,_=>{
                if(tray!.BeginHold(132,_=>ends++))starts++;
            }))
            {
                hidden.WatchShortcut(true);
                hidden.ShortcutPressed();
                hidden.OnKeyInput(132,1);
                Pump(150);
                Check(starts==1 && ends==1 && !hidden.Holding,"A release before the dispatcher starts the hold still counts");
                for(int i=0;i<5;i++)
                {
                    // Queue WM_HOTKEY on our own hidden HWND. No keyboard
                    // injection, foreground window, or real microphone.
                    Check(PostMessage(new WindowInteropHelper(other).Handle,0x312,hidden.HotkeyId,
                        (IntPtr)(firstKey.Key<<16 | firstKey.Modifiers)),"Post a Windows hotkey to the hidden listener");
                    Pump(150);
                    Check(starts==i+2 && ends==starts && !hidden.Holding,"A tap without raw input rearms for the next press");
                }
                hidden.OnKeyInput(132,0,k=>k is 16 or 17 or 18);
                Pump(160);
                Check(hidden.Holding && starts==7 && ends==6,"A physical press starts even without WM_HOTKEY or a positive poll");
                hidden.OnKeyInput(132,1);
                Pump(120);
                Check(!hidden.Holding && ends==7,"Release the physical shortcut in the tray");
            }
            second.Close();
            other.Close();
            TestHiddenSession(folder,client,wave);
        }
        var shell=new Shell(p,vault,true);
        Check(!shell.AllowsTransparency && shell.WindowStyle==WindowStyle.SingleBorderWindow && shell.ResizeMode==ResizeMode.CanResize,"Native Windows controls");
        var root=(Grid)shell.Content;
        shell.Content=null;
        TextBlock.SetFontFamily(root,Ui.Face);
        void Render(string name,int width=1090,int height=770)
        {
            var size=new Size(width,height);
            root.Width=width;
            root.Height=height;
            root.Measure(size);
            root.Arrange(new Rect(size));
            root.UpdateLayout();
            var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            bitmap.Render(root);
            var encoder=new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream=File.Create(Path.Combine(folder,name+".png"));
            encoder.Save(stream);
            Check(stream.Length>3000,name+" view");
        }
        Render("Dictation");
        Render("Compact",855,600);
        shell.EditKey(provider);
        Render("Connect");
        foreach(string screen in new[]{"Usage","Settings","Dictionary","Snippets","History","API keys"})
        {
            shell.Navigate(screen);Render(screen);
        }
        shell.Navigate("Dictionary");
        shell.EditPhrase(false);
        Render("AddCorrection");
        shell.Navigate("Snippets");
        shell.EditPhrase(true);
        Render("AddSnippet");
        shell.Navigate("Dictation");
        shell.PickMode();
        Render("Modes");
        shell.Navigate("Settings");
        shell.EditShortcut();
        Render("Shortcuts");
        Render("ShortcutsCompact",855,570);
        static IEnumerable<Button> Buttons(DependencyObject n)
        {
            if(n is Button b)yield return b;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(n);i++)
                foreach(var button in Buttons(VisualTreeHelper.GetChild(n,i)))yield return button;
        }
        Button Find(string name)
        {
            root.UpdateLayout();
            return Buttons(root).Where(b=>AutomationProperties.GetName(b)==name).OrderByDescending(b=>b.IsEnabled).First();
        }
        void Click(string name)
        {
            var b=Find(name);
            Check(b.IsEnabled,"Button enabled "+name);
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        Click("Record a shortcut");
        shell.ReadShortcut(Key.LeftCtrl,ModifierKeys.Control);
        Check(!Find("Save shortcut").IsEnabled,"Wait for non-modifier");
        Render("Listening");
        shell.ReadShortcut(Key.Escape,ModifierKeys.None);
        Check(Find("Save shortcut").IsEnabled,"Esc cancels capture");
        Click("Record a shortcut");
        shell.ReadShortcut(Key.K,ModifierKeys.Alt|ModifierKeys.Control|ModifierKeys.Shift);
        Render("Custom");
        Click("Save shortcut");
        Check(p.Hotkey.Label=="Ctrl + Alt + Shift + K" && vault.Load().Hotkey==p.Hotkey,"Save and reopen custom shortcut");
        shell.EditShortcut();
        Click("F8");
        Click("Cancel");
        Check(p.Hotkey.Label=="Ctrl + Alt + Shift + K","Cancel does not change shortcut");
        shell.EditShortcut();
        Click("F9");
        Click("Save shortcut");
        Check(p.Hotkey.Label=="F9" && vault.Load().CustomShortcut==null,"Replace custom shortcut with a preset");
        shell.EditShortcut();
        Click("Shift + →");
        Click("Save shortcut");
        Check(vault.Load().Hotkey==new Desktop.Combo(4,39),"Save a new two-key preset");
        shell.EditShortcut();
        Click("F11");
        Click("Save shortcut");
        Check(vault.Load().Hotkey==new Desktop.Combo(0,122),"Save a new single-key preset");
        shell.EditShortcut();
        Click("Use default");
        Click("Save shortcut");
        Check(vault.Load().Hotkey==Desktop.Shortcuts[0],"Restore default");
        p=new Profile();
        shell=new Shell(p,vault,true);
        root=(Grid)shell.Content;
        shell.Content=null;
        TextBlock.SetFontFamily(root,Ui.Face);
        static IEnumerable<TextBox> Fields(DependencyObject n)
        {
            if(n is TextBox t)yield return t;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(n);i++)
                foreach(var field in Fields(VisualTreeHelper.GetChild(n,i)))yield return field;
        }
        void Enter(string name,string value)
        {
            root.UpdateLayout();
            Fields(root).Single(b=>AutomationProperties.GetName(b)==name).Text=value;
        }
        shell.Navigate("Snippets");
        Render("SnippetStart");
        Click("Add snippet");
        Enter("Spoken trigger","my email");
        Enter("Insert this text","hello@example.org");
        Click("Add snippet");
        Check(Writing.Apply(vault.Load(),"My email.")=="hello@example.org","Saved snippet from editor");
        Click("Edit my email");
        Enter("Insert this text","work@example.org");
        Click("Save changes");
        Check(p.Snippets.Count==1 && Writing.Apply(p,"My email")=="work@example.org","Edited snippet");
        shell.Navigate("Dictionary");
        Click("Add correction");
        Enter("Heard as","MY EMAIL");
        Enter("Write as","collision");
        Click("Add correction");
        Check(p.Corrections.Count==0,"Refuse duplicate trigger");
        Enter("Heard as","mermer");
        Enter("Write as","Murmur");
        Click("Add correction");
        Check(Writing.Apply(vault.Load(),"Mermer is open.")=="Murmur is open.","Correction from editor");
        shell.Navigate("Snippets");
        Render("SavedSnippets");
        Click("Try a phrase");
        Enter("Sample dictation","My email.");
        Render("LocalPreview");
        shell.Navigate("Dictation");
        shell.PickMode();
        Click("Clean");
        Check(vault.Load().Mode==WritingMode.Clean,"Style saved from editor");
        p.SetKey(provider,"offline-test");
        p.Limits[provider.Model]=new(47,100,DateTimeOffset.Now,DateTimeOffset.Now.AddMinutes(5));
        p.MonthlyMinutes["Groq"]=60;
        p.Hold=true;p.Shortcut=4;
        p.Record(provider,"Can you send me the latest version before the meeting?",6,DateTimeOffset.Now);
        shell.Navigate("Dictation");
        Render("Connected");
        Click("Hold to dictate");
        Check(Find("Hold to dictate").IsEnabled,"A stray click cannot toggle the mic in hold mode");
        Click("Hold to talk · On");
        Check(!vault.Load().Hold && Find("Start dictation").IsEnabled,"Change to toggle on Home");
        Click("Hold to talk · Off");
        Check(vault.Load().Hold && Find("Hold to dictate").IsEnabled,"Enable hold on Home");
        Click("Edit limits");
        Render("GroqLimits",855,570);
        Enter("Minutes per hour","0");
        Enter("Minutes per day","480");
        Click("Save limits");
        Check(p.GroqLimits==new GroqLimits(),"Reject zero minutes");
        Enter("Minutes per hour","120");
        Enter("Minutes per day","-10");
        Click("Save limits");
        Check(p.GroqLimits==new GroqLimits(),"Reject negative minutes");
        Enter("Minutes per day","480");
        Click("Save limits");
        Check(vault.Load().GroqLimits==new GroqLimits(120,480),"Save custom Groq plan");
        Click("Edit limits");
        Click("Use free limits");
        Click("Dismiss");
        Check(p.GroqLimits==new GroqLimits(120,480),"Discard changes to Groq plan");
        Click("Edit limits");
        Click("Use free limits");
        Click("Save limits");
        Check(vault.Load().GroqLimits==new GroqLimits(30,120),"Reset to free limits");
        shell.Navigate("Usage");
        Render("Budget");
        shell.Navigate("History");
        Render("WithHistory");
        p.Model=Engine.All.Last().Model;
        shell.Navigate("Dictation");
        root.UpdateLayout();
        Check(!Buttons(root).Any(b=>AutomationProperties.GetName(b)=="Edit limits"),"No Groq bars when using OpenAI");
        p.Model=provider.Model;
        p.KeepHistory=false;
        var now=DateTimeOffset.Now;
        for(int i=1;i<=5;i++)p.Record(provider,"Test",600,now.AddHours(-i));
        p.Record(provider,"Test",444,now);
        p.KeepHistory=true;
        shell.Navigate("Dictation");
        Render("GroqUsage");
        Render("GroqCompact",839,528);
        Check(p.GroqRemaining(DateTimeOffset.Now).Hour.Fraction==0.75,"Fractional hour after editing limits");
        Console.WriteLine($"{count} checks passed. UI snapshots in {folder}");
    }
    static void AudioWindows()
    {
        var now=new DateTimeOffset(2026,12,21,0,15,0,TimeSpan.FromHours(5.5));
        var p=new Profile{KeepHistory=false};
        var empty=p.GroqRemaining(now);
        Check(empty.Hour.Label=="30 min left" && empty.Day.Label=="120 min left" && empty.Day.Fraction==1,"Full Groq allowance");
        p.Record(Engine.All[0],"old",60,now.AddHours(-24));
        p.Record(Engine.All[1],"day",300,now.AddHours(-1));
        p.Record(Engine.All[0],"hour",72.25,now.AddMinutes(-30).ToUniversalTime());
        p.Record(Engine.All[2],"other",600,now);
        var before=p.GroqRemaining(now);
        Check(before.Hour.UsedSeconds==72.25 && before.Day.UsedSeconds==372.25,"Rolling windows across midnight and offsets, exact boundaries, both Groq models");
        Check(before.Hour.Label=="28m 47s left" && p.GroqAudio!.Count==2,"Conservative display and expired clips pruned");
        var hourLater=p.GroqRemaining(now.AddMinutes(30));
        Check(hourLater.Hour.Fraction==1 && hourLater.Day==before.Day,"Hour replenishes independently");
        Check(p.GroqRemaining(now.AddHours(23.5))==empty && p.GroqAudio!.Count==0,"Day replenishes and clears timestamps");
        p.GroqLimits=new(1,2);
        p.Record(Engine.All[0],"large",190,now.AddHours(24));
        var over=p.GroqRemaining(now.AddHours(24));
        Check(over.Hour.Fraction==0 && over.Day.Label=="0 min left","No negative time or fills");
        Check(new AudioBalance(1,59.8).Label=="<1s left","Small positive balance");
    }
    static void Pump(int milliseconds)
    {
        var frame=new DispatcherFrame();
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(milliseconds)};
        timer.Tick+=(_,_)=>frame.Continue=false;
        timer.Start();
        Dispatcher.PushFrame(frame);
        timer.Stop();
    }
    sealed class TestRecording(ArraySegment<byte> audio) : IRecording
    {
        public int Reads,Finishes,Disposals;
        public double Seconds=>1;
        public double Level=>.2;
        public void Read()=>Reads++;
        public ArraySegment<byte> Finish(){Finishes++;return audio;}
        public void Dispose()=>Disposals++;
    }

    static void TestHiddenSession(string folder,Transcriber client,ArraySegment<byte> wave)
    {
        var profile=new Profile{Hold=true,CustomShortcut=new Desktop.Combo(7,132)};
        profile.SetKey(profile.Active,"hold-test");
        var device=new TestRecording(wave);
        int starts=0;
        var delivered=new List<string>();
        var shell=new Shell(profile,new Vault(Path.Combine(folder,"hold-test.dat")),true){
            OpenMic=(_,_)=>{Interlocked.Increment(ref starts);return device;},
            Transcription=new Dictation(client,(text,_,_)=>{
                delivered.Add(text);
                return Task.FromResult(text);
            })
        };
        using var input=shell.ListenForShortcut();
        Check(input.Bound && !shell.IsVisible,"Hidden session owns its shortcut");
        input.OnKeyInput(132,0,k=>k is 17 or 18);
        input.OnKeyInput(160,0,k=>k is 132 or 17 or 18);
        Pump(100);
        Check(input.Holding && starts==1,"A single physical down starts the hidden microphone");
        for(int i=0;i<30;i++)
        {
            input.OnKeyInput(132,0,k=>k is 16 or 17 or 18);
            Pump(100);
        }
        Check(input.Holding && starts==1 && device.Reads>10 && device.Finishes==0 && delivered.Count==0,
            "Three seconds of repeats keep the same microphone open without uploading");
        input.OnKeyInput(132,1);
        Pump(250);
        Check(!input.Holding && starts==1 && device.Finishes==1 && device.Disposals==1 &&
            delivered.SequenceEqual(new[]{"Success."}),"Release closes the mic and delivers exactly one transcript");
        shell.Close();
    }

    static void HoldTiming()
    {
        int releases=0;
        var arrow=new HoldRelease(39,true,confirmed=>{if(confirmed)releases++;});
        arrow.Input(39,false,0);
        Check(!arrow.Released(false,0) && !arrow.Released(false,1050),"An initially masked key can reach its first repeat");
        arrow.Input(16,true,1060);
        arrow.Input(38,true,1061);
        Check(!arrow.Released(false,1170),"Only the main key controls release");
        bool stayedDown=true;
        for(int t=1180;t<12000;t+=40)
        {
            arrow.Input(39,true,t);
            stayedDown&=!arrow.Released(false,t+10);
            arrow.Input(39,false,t+20);
            stayedDown&=!arrow.Released(false,t+30);
        }
        Check(stayedDown,"A stream of break/make pairs stays one continuous hold");
        arrow.Input(39,true,12100);
        Check(!arrow.Released(true,12200),"Raw break cannot stop a key still physically down");
        Check(!arrow.Released(false,12210),"A stale break plus a momentary polling gap cannot end the hold");
        arrow.Input(39,false,12240);
        arrow.Input(39,true,12400);
        arrow.Input(39,true,12430);
        Check(!arrow.Released(false,12440) && arrow.Released(false,12460),"Repeated breaks do not postpone a real release");
        arrow.Complete();
        arrow.Complete();
        Check(releases==1,"Complete once");
        var missed=new HoldRelease(120,true,_=>{});
        Check(!missed.Released(true,0) && !missed.Released(false,100) && !missed.Released(false,180)
            && missed.Released(false,200),"Rearm within 100ms after a sampled hold with no key-up");
        bool? upload=null;
        var tap=new HoldRelease(120,true,confirmed=>upload=confirmed);
        Check(!tap.Released(false,0) && !tap.Released(false,40) && tap.Released(false,64),"Rearm after an unobserved tap in 64ms");
        tap.Complete();
        Check(upload==false,"Unobserved tap discards trailing audio");
        var keyboard=new HoldRelease(32,false,_=>{});
        Check(!keyboard.Released(true,0) && !keyboard.Released(false,10) && !keyboard.Released(true,70)
            && !keyboard.Released(false,90) && keyboard.Released(false,190),"Debounce when raw registration is unavailable");
        var mouse=new HoldRelease(1,false,_=>{});
        Check(!mouse.Released(true,0) && !mouse.Released(false,20) && !mouse.Released(true,50),"Brief mouse state dropout");
        mouse.Input(1,true,100);
        Check(mouse.Released(false,100),"Captured mouse-up finishes immediately");
        var outside=new HoldRelease(2,false,_=>{});
        Check(!outside.Released(true,0) && !outside.Released(false,10) && outside.Released(false,110),"Swapped button fallback outside the window");
    }
    static async Task Pipeline(Transcriber client,ArraySegment<byte> wave)
    {
        var p=new Profile{CleanUp=true,Language="en",Vocabulary="Murmur\nCodex"};
        p.SetKey(p.Active,"test");
        var destination=new IntPtr(42);
        IntPtr deliveredTo=IntPtr.Zero;
        var pipeline=new Dictation(client,(text,handle,token)=>{
            deliveredTo=handle;
            return Task.FromResult(text);
        });
        Entry? preview=null;
        var result=await pipeline.Run(p,wave,1,destination,entry=>preview=entry,default);
        Check(deliveredTo==destination && result=="Success." && preview?.Text==result,"Targeted delivery");
        Check(p.History.Single().Text==result && p.Limits[p.Active.Model].Left==42,"Persisted result and quota");
        Check(p.Month(DateTime.Now,"Groq").Seconds==1,"Usage time");
        p.Paste=false;
        p.KeepHistory=false;
        await pipeline.Run(p,wave,1,destination,_=>{},default);
        Check(deliveredTo==IntPtr.Zero && p.History.Count==1,"Clipboard-only private dictation");
        p.SetKey(p.Active,"limited");
        try { await pipeline.Run(p,wave,1,destination,_=>throw new Exception("Delivered on failure"),default); }
        catch(UserError){Check(p.Limits[p.Active.Model].Left==0 && p.Month(DateTime.Now,"Groq").Requests==2,"Rate limit handling");}
        Check(p.GroqRemaining(DateTimeOffset.Now).Day.UsedSeconds==2,"Ignore provider failures in Groq bars");
        p.SetKey(p.Active,"empty");
        var empty=await pipeline.Run(p,wave,1,destination,_=>throw new Exception("Delivered empty speech"),default);
        Check(empty=="" && p.History.Count==1,"Empty provider text ends quietly");
        p.SetKey(p.Active,"styles");
        p.KeepHistory=true;
        foreach(var (mode,expected) in new[]{
            (WritingMode.Original,"Um, send the draft. check the dates."),
            (WritingMode.Clean,"Send the draft. Check the dates."),
            (WritingMode.Notes,"• Send the draft.\r\n• Check the dates.")})
        {
            p.WritingStyle=mode;
            var delivered=await pipeline.Run(p,wave,1,destination,_=>{},default);
            Check(delivered==expected && p.History[0].Mode==mode && p.History[0].Text==expected,"Delivery and history for "+mode);
        }
    }
    static async Task Network(Transcriber client,ArraySegment<byte> wave)
    {
        await client.Prepare(Engine.All[0]);
        foreach(var e in Engine.All)
        {
            await client.Verify(e,"test",default);
            Limit? limit=null;
            var text=await client.Transcribe(e,"test",wave,"en","Murmur\nCodex",v=>limit=v,default);
            Check(text=="Success." && limit?.Left==42 && limit.Total==50,"Transcription response");
            Check(limit!.Current(DateTimeOffset.Now) && !limit.Current(DateTimeOffset.Now.AddMinutes(2)),"Expiration");
        }
        try
        {
            await client.Transcribe(Engine.All[0],"limited",wave,"","",v=>Check(v.Left==0,"Quota on 429"),default);
            Check(false,"Missing rate limit error");
        }
        catch(UserError err){ Check(err.Message.Contains("15 seconds"),"Retry delay"); }
        try { await client.Verify(Engine.All[0],"rejected",default); Check(false,"Missing auth error");}
        catch(UserError err){Check(!err.Message.Contains("sensitive-body"),"Error redaction");}
        try {await client.Verify(Engine.All[2],"gsk_example",default);Check(false,"Wrong provider");}
        catch(UserError err){ Check(err.Message.Contains("another provider"),"Prevent key mix-up");}
        try {await Desktop.Deliver("should never reach clipboard",IntPtr.Zero,new CancellationToken(true));Check(false,"Delivery canceled");}
        catch(OperationCanceledException){Check(true,"Canceled before touching clipboard");}
    }
    sealed class Fake : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            if(request.Method==HttpMethod.Head)
            {
                Check(request.Headers.Authorization==null && request.Content==null &&
                    request.RequestUri!.AbsoluteUri==Engine.All[0].BaseUrl,"Early connection contains no key or audio");
                return new(HttpStatusCode.NotFound);
            }
            var key=request.Headers.Authorization?.Parameter;
            Check(request.Headers.Authorization?.Scheme=="Bearer","Bearer key");
            if (key=="rejected") return new(HttpStatusCode.Unauthorized){Content=new StringContent("sensitive-body")};
            if (request.Method==HttpMethod.Get)
            {
                Check(request.RequestUri!.AbsolutePath.Contains("/models/"),"Model check URL");
                return new(HttpStatusCode.OK);
            }
            bool groq=request.RequestUri!.Host=="api.groq.com";
            Check(request.RequestUri.AbsoluteUri==(groq?"https://api.groq.com/openai/v1/":"https://api.openai.com/v1/")+"audio/transcriptions","Endpoint");
            var parts=((MultipartFormDataContent)request.Content!).ToDictionary(p=>p.Headers.ContentDisposition!.Name!.Trim('"'));
            var wav=await parts["file"].ReadAsByteArrayAsync(token);
            Check(wav.Length==32044 && wav.Skip(44).Any(b=>b!=0),"PCM upload");
            if (key=="test")
            {
                Check(await parts[groq?"language":"languages[]"].ReadAsStringAsync(token)=="en","Language hint");
                Check(await parts["prompt"].ReadAsStringAsync(token)=="Murmur, Codex","Vocabulary hint");
                Check(Engine.All.Any(e=>e.Model==parts["model"].ReadAsStringAsync().Result && e.Groq==groq),"Model");
            }
            var result=new HttpResponseMessage(key=="limited"?HttpStatusCode.TooManyRequests:HttpStatusCode.OK);
            result.Headers.Add("x-ratelimit-remaining-requests",key=="limited"?"0":"42");
            result.Headers.Add("x-ratelimit-limit-requests","50");
            result.Headers.Add("x-ratelimit-reset-requests","1m23s");
            if (key=="limited") result.Headers.Add("Retry-After","15");
            result.Content=new StringContent(key switch {
                "empty"=>"{\"text\":\"\"}",
                "styles"=>"{\"text\":\"Um, send the draft. check the dates.\"}",
                _=>"{\"text\":\" Success. \"}"
            });
            return result;
        }
    }
}
