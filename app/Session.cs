using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using static Murmur.Ui;

namespace Murmur;

internal sealed partial class Shell
{
    readonly DispatcherTimer captureTimer=new(){Interval=TimeSpan.FromMilliseconds(47)};
    readonly Stopwatch watch=new();
    IRecording? recording;
    CancellationTokenSource? opening;
    bool Capturing => opening!=null || recording!=null;
    internal Func<string,CancellationToken,IRecording> OpenMic {get;init;}=static (input,token)=>new Recorder(input,token);
    readonly Queue<(ArraySegment<byte> Wave,double Seconds,IntPtr Target)> uploads=new();
    internal Dictation Transcription { get; init; }=Dictation.Live;
    bool sending => request!=null;
    bool IsBusy => Capturing || sending;
    IntPtr target;
    Capsule? hud;
    CancellationTokenSource? request;
    string? dictationError;

    void Hotkey(bool cancel,bool fromTray=false)
    {
        if (cancel){CancelRecording();return;}
        if (captureShortcut!=null && !fromTray){captureShortcut(data.Hotkey);return;}
        if (overlay.Visibility==Visibility.Visible) return;
        if(data.Key(data.Active).Length==0)
        {
            BringBack();
            EditKey(data.Active);
            return;
        }
        if(!fromTray && data.Hold)
            StartHold(Desktop.Target(),(int)data.Hotkey.Key);
        else Toggle(fromTray?IntPtr.Zero:Desktop.Target(),trayStart:fromTray);
    }
    void StartHold(IntPtr destination,int key)
    {
        if(Capturing || desktop==null || !desktop.BeginHold(key,observed=>{
            if(observed)Finish();
            else CancelRecording();
        }))return;
        // Capture on the stable window, since Refresh replaces the mic button.
        if(key is 1 or 2)Mouse.Capture(this);
        StartRecording(destination);
    }
    internal void Toggle(IntPtr destination,bool trayStart=false)
    {
        if (Capturing){ Finish();return; }
        StartRecording(destination,trayStart);
    }
    async void StartRecording(IntPtr destination,bool trayStart=false)
    {
        bool external=trayStart || destination!=IntPtr.Zero || !IsActive;
        dictationError=null;
        target=destination;
        using var setup=new CancellationTokenSource();
        opening=setup;
        var input=data.Microphone;
        var token=setup.Token;
        var ready=Task.Run(()=>OpenMic(input,token),token);
        if(!sending)desktop?.ListenForCancel(true);
        Deactivated+=ShowOnBlur;
        if(external || section!="Dictation") DisplayHud();
        if(section!="Dictation")scroll.IsEnabled=false;
        else RefreshDictation();
        try
        {
            var mic=await ready;
            // A release, Esc or another press may have won the race with
            // waveInOpen. Never attach a late device to another session.
            if(opening!=setup){mic.Dispose();return;}
            recording=mic;
            opening=null;
        }
        catch(Exception err)
        {
            if(opening!=setup)return;
            dictationError=err is UserError ? err.Message : "Could not open the microphone. Check your input in Settings.";
            CancelRecording();
            return;
        }
        watch.Restart();
        if(Transcription==Dictation.Live)_=Transcriber.Live.Prepare(data.Active);
        captureTimer.Tick+=Capture;
        captureTimer.Start();
    }
    void DisplayHud()
    {
        hud??=new Capsule{Preview=desktop==null || Application.Current is App {Preview:true}};
        hud.Start();
    }
    void ShowOnBlur(object? sender,EventArgs args)
    {
        if (!Capturing) return;
        DisplayHud();
    }
    void Capture(object? sender, EventArgs args)
    {
        var mic=recording;
        if (mic==null) return;
        try {mic.Read();}
        catch(UserError err){dictationError=err.Message;CancelRecording();return;}
        if (watch.Elapsed.TotalSeconds>=Recorder.MaxSeconds)
        {
            Finish();return;
        }
        if(IsVisible && WindowState!=WindowState.Minimized)
        {
            if(elapsed!=null)elapsed.Text="Listening    "+watch.Elapsed.ToString(@"m\:ss")+" / 12:00";
            ribbon?.Update(mic.Level,watch.Elapsed.TotalSeconds);
        }
        if(hud?.IsVisible==true)hud.Meter(mic.Level);
    }
    void StopMic()
    {
        var setup=opening;
        opening=null;
        setup?.Cancel();
        if(hud?.IsVisible==true)hud.Hide();
        Deactivated-=ShowOnBlur;
        desktop?.CancelHold();
        if(Mouse.Captured==this)Mouse.Capture(null);
        captureTimer.Stop();
        captureTimer.Tick-=Capture;
        watch.Stop();
        recording?.Dispose();
        recording=null;
    }
    void CancelRecording()
    {
        if(!IsBusy)return;
        if(!Capturing || closing)
        {
            uploads.Clear();
            request?.Cancel();
        }
        StopMic();
        if(!sending)desktop?.ListenForCancel(false);
        scroll.IsEnabled=!sending || section=="Dictation";
        if(!closing && section=="Dictation")RefreshDictation();
    }

    void Finish()
    {
        if(opening!=null){CancelRecording();return;}
        if(recording==null)return;
        if(hud?.IsVisible==true)hud.Hide();
        ArraySegment<byte> wave=default;
        double seconds=0;
        try
        {
            wave=recording.Finish();
            seconds=recording.Seconds;
        }
        catch (UserError err){dictationError=err.Message;}
        finally { StopMic(); }
        EnqueueClip(wave,seconds,target);
        RefreshSession();
    }
    internal void EnqueueClip(ArraySegment<byte> wave,double seconds,IntPtr destination)
    {
        if(wave.Count==0)return;
        uploads.Enqueue((wave,seconds,destination));
        if(!sending)SendClips();
    }

    // Only this loop delivers transcripts. Completing an older upload must
    // never close a newer mic, hide its waveform or change its target.
    async void SendClips()
    {
        while(!closing && uploads.TryDequeue(out var clip))
        {
            using var pending=new CancellationTokenSource();
            request=pending;
            try
            {
                await Transcription.Run(data,clip.Wave,clip.Seconds,clip.Target,
                    entry=>temporary=data.KeepHistory?null:entry,pending.Token);
            }
            catch(OperationCanceledException) when(pending.IsCancellationRequested){ }
            catch(UserError err){dictationError=err.Message;}
            catch(OperationCanceledException){dictationError="The provider timed out. Try a shorter dictation.";}
            catch(System.Net.Http.HttpRequestException){dictationError="Couldn’t reach "+data.Active.Provider+". Check your connection.";}
            catch(Exception){dictationError="Transcription failed. Check your API key and try again.";}
            finally { request=null; }
            if(!closing && !Save(notify:false))dictationError="Could not save the profile. Check disk access.";
        }
        if(!closing && !Capturing)RefreshSession();
    }
    void RefreshSession()
    {
        if(!sending)
        {
            desktop?.ListenForCancel(false);
            scroll.IsEnabled=true;
        }
        if(section!="Dictionary" && (!sending || section=="Dictation"))RefreshDictation();
    }
}

// A click-through, non-activating recording indicator. Keep the same visual
// for every session so the window never changes size as audio levels change.
internal sealed class Capsule : Window
{
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")] static extern IntPtr GetStyle(IntPtr w,int index);
    [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW")] static extern IntPtr SetStyle(IntPtr w,int index,IntPtr style);
    readonly Waveform waveform=new();

    public Capsule()
    {
        WindowStyle=WindowStyle.None;
        ResizeMode=ResizeMode.NoResize;
        AllowsTransparency=true;
        Background=Brushes.Transparent;
        ShowActivated=ShowInTaskbar=Focusable=IsHitTestVisible=false;
        Topmost=true;
        Width=100;
        Height=40;
        Content=waveform;
        SourceInitialized+=(_,_)=>
        {
            var w=new WindowInteropHelper(this).Handle;
            const int noActivate=0x08000000,toolWindow=0x80,transparent=0x20;
            SetStyle(w,-20,GetStyle(w,-20)|noActivate|toolWindow|transparent);
        };
    }
    internal bool Preview { get; init; }
    public void Start()
    {
        if(IsVisible)return;
        var area=SystemParameters.WorkArea;
        Left=area.Left+(area.Width-Width)/2;
        Top=area.Bottom-Height-16;
        waveform.Reset();
        if(!Preview)Show();
    }
    public void Meter(double level) => waveform.Sample(level);

    sealed class Waveform : FrameworkElement
    {
        static readonly double[] weights=[.18,.45,.75,.54,1,.68,.86,.41,.22];
        readonly double[] samples=new double[weights.Length];
        readonly Pen outline=new(Paint("#46474F"),1);
        public void Reset()
        {
            Array.Clear(samples);
            InvalidateVisual();
        }
        public void Sample(double level)
        {
            Array.Copy(samples,1,samples,0,samples.Length-1);
            samples[^1]=Math.Clamp(level,0,1);
            InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc)
        {
            double mid=ActualHeight/2;
            double unit=ActualHeight/24;
            dc.DrawRoundedRectangle(Paint("#FA121317"),outline,
                new Rect(.5,.5,ActualWidth-1,ActualHeight-1),mid,mid);
            dc.DrawEllipse(Paint("#FF646C"),null,new Point(18,mid),4,4);
            for(int i=0;i<samples.Length;i++)
            {
                double h=(2+weights[i]*(2+11*samples[i]))*unit;
                double x=ActualWidth/2+9+(i-samples.Length/2)*6;
                dc.DrawRoundedRectangle(Paint("#F5F5F7"),null,new Rect(x-unit,mid-h/2,2*unit,h),unit,unit);
            }
        }
    }
}
