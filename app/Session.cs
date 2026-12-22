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
    Recorder? recording;
    readonly Queue<(ArraySegment<byte> Wave,double Seconds,IntPtr Target)> uploads=new();
    internal Dictation Transcription { get; init; }=Dictation.Live;
    bool sending => request!=null;
    bool IsBusy => recording!=null || sending;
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
        if(recording!=null || desktop==null || !desktop.BeginHold(key,observed=>{
            if(observed)Finish();
            else CancelRecording();
        }))return;
        // Capture on the stable window, since Refresh replaces the mic button.
        if(key is 1 or 2)Mouse.Capture(this);
        StartRecording(destination);
    }
    void Toggle(IntPtr destination,bool trayStart=false)
    {
        if (recording!=null){ Finish();return; }
        StartRecording(destination,trayStart);
    }
    void StartRecording(IntPtr destination,bool trayStart=false)
    {
        bool external=trayStart || destination!=IntPtr.Zero || !IsActive;
        dictationError=null;
        target=destination;
        try {recording=new Recorder(data.Microphone);}
        catch(UserError err)
        {
            StopMic();
            dictationError=err.Message;
            if(section=="Dictation")Refresh();
            return;
        }
        if(!sending)desktop?.ListenForCancel(true);
        watch.Restart();
        captureTimer.Tick+=Capture;
        captureTimer.Start();
        if (external || section!="Dictation") DisplayHud();
        if(section!="Dictation")scroll.IsEnabled=false;
        else if(IsVisible)Refresh();
        Deactivated+=ShowOnBlur;
    }
    void DisplayHud()
    {
        hud??=new Capsule();
        hud.Start();
    }
    void ShowOnBlur(object? sender,EventArgs args)
    {
        if (recording==null) return;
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
        if(recording==null || closing)
        {
            uploads.Clear();
            request?.Cancel();
        }
        StopMic();
        if(!sending)desktop?.ListenForCancel(false);
        scroll.IsEnabled=!sending || section=="Dictation";
        if(!closing && section=="Dictation")Refresh();
    }

    void Finish()
    {
        if(recording==null)return;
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
        if(!closing && recording==null)RefreshSession();
    }
    void RefreshSession()
    {
        if(!sending)
        {
            desktop?.ListenForCancel(false);
            scroll.IsEnabled=true;
        }
        if(section!="Dictionary" && (!sending || section=="Dictation"))Refresh();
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
        Width=245;
        Height=98;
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
        static readonly string[] colors=[
            "#85CEFF","#8BBFFF","#98B3FF","#AEACFF","#BEA9FF","#CDAAFF",
            "#D7A9FF","#E5A7F6","#EDA4E2","#F6A4CB","#FFA9BB"
        ];
        static readonly double[] weights=[.12,.34,.58,.38,.78,1,.58,.82,.46,.29,.1];
        readonly double[] samples=new double[colors.Length];
        readonly Pen outline=new(Paint("#504D5A"),1);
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
            dc.DrawRoundedRectangle(Paint("#F719181F"),outline,
                new Rect(.5,.5,ActualWidth-1,ActualHeight-1),mid,mid);
            for(int i=0;i<samples.Length;i++)
            {
                double h=(2+weights[i]*(3+11*samples[i]))*unit;
                double x=ActualWidth/2+(i-samples.Length/2)*4*unit;
                dc.DrawRoundedRectangle(Paint(colors[i]),null,new Rect(x-unit,mid-h/2,2*unit,h),unit,unit);
            }
        }
    }
}
