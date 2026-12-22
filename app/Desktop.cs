using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Threading;

namespace Murmur;

internal sealed class Desktop : IDisposable
{
    public sealed record Combo(uint Modifiers,uint Key)
    {
        // ModifierKeys uses the same Alt, Control, Shift and Windows bits as RegisterHotKey.
        [System.Text.Json.Serialization.JsonIgnore]
        public string Label
        {
            get
            {
                var names=new List<string>();
                if((Modifiers & 2)!=0)names.Add("Ctrl");
                if((Modifiers & 1)!=0)names.Add("Alt");
                if((Modifiers & 4)!=0)names.Add("Shift");
                if((Modifiers & 8)!=0)names.Add("Win");
                names.Add(Key switch
                {
                    >=48 and <=57 or >=65 and <=90 => ((char)Key).ToString(),
                    >=96 and <=105 => "Num "+(Key-96),
                    >=112 and <=135 => "F"+(Key-111),
                    8=>"Backspace",9=>"Tab",13=>"Enter",20=>"Caps Lock",32=>"Space",
                    33=>"Page Up",34=>"Page Down",37=>"←",38=>"↑",39=>"→",40=>"↓",
                    45=>"Insert",46=>"Delete",106=>"Num ×",107=>"Num +",109=>"Num −",
                    110=>"Num .",111=>"Num /",186=>";",187=>"=",188=>",",189=>"−",190=>".",
                    191=>"/",192=>"`",219=>"[",220=>"\\",221=>"]",222=>"'",226=>"OEM 102",
                    _=>KeyInterop.KeyFromVirtualKey((int)Key).ToString()
                });
                return string.Join(" + ",names);
            }
        }
        public string? Problem()
        {
            if(Modifiers>15 || Key<8 || Key>254 || Key is 16 or 17 or 18 or 91 or 92 or >=160 and <=165 ||
                KeyInterop.KeyFromVirtualKey((int)Key)==System.Windows.Input.Key.None)
                return "Add a letter, number, function key or another key.";
            if(Key==27)return "Esc is used to cancel recording.";
            if(Key==123 || (Modifiers==1 && Key==115) || (Modifiers==3 && Key==46))
                return "Windows reserves this shortcut. Try another.";
            if(Modifiers==2 && Key==86)return "Murmur uses Ctrl + V to paste your text.";
            return null;
        }
    }
    // Profiles store the preset index. Only append new shortcuts here.
    public static readonly Combo[] Shortcuts =
    [
        new(3,32), new(6,32), new(6,68), new(5,68), new(0,120),
        new(3,68), new(6,77), new(3,77), new(5,32), new(0,119), new(0,121), new(5,77),
        new(3,120), new(5,120), new(6,120), new(2,32), new(2,120), new(1,120), new(4,39),
        new(0,115), new(0,116), new(0,117), new(0,118), new(0,122)
    ];
    const int EscapeId=102;
    int toggleId=101;
    internal int HotkeyId => toggleId;
    Combo? bound;
    readonly IntPtr handle;
    readonly HwndSource source;
    readonly Action<bool> fire;
    readonly DispatcherTimer shortcutTimer=new(DispatcherPriority.Normal){Interval=TimeSpan.FromMilliseconds(20)};
    bool mainDown;
    long chordDeadline;
    bool watchShortcut;
    bool keyboardEvents;
    bool? pendingKeyUp;
    public void WatchShortcut(bool enabled)
    {
        watchShortcut=enabled;
        chordDeadline=0;
        mainDown=bound!=null && Down((int)bound.Key);
        UpdateKeyboardEvents();
        shortcutTimer.IsEnabled=enabled && bound!=null;
    }
    // A physical key event and polling back up WM_HOTKEY. Only a fresh
    // press of the configured key with the exact modifiers can start a hold.
    internal void SampleShortcut(Func<int,bool> down)
    {
        if(!watchShortcut || bound==null)return;
        MainKeyChanged(down((int)bound.Key),down);
    }
    void MainKeyChanged(bool pressed,Func<int,bool> down,uint arrivingModifier=0)
    {
        // An arrow often arrives a few milliseconds before Shift. Windows
        // doesn't send WM_HOTKEY for that order. Allow the chord to form
        // once, without arming old held keys or extending it on repeat.
        if(!pressed){mainDown=false;chordDeadline=0;return;}
        long now=Environment.TickCount64;
        if(!mainDown)
        {
            mainDown=true;
            chordDeadline=now+200;
        }
        if(hold!=null || hotkeyQueued || bound==null || chordDeadline==0 || now>chordDeadline)return;
        uint mods=(down(18)?1u:0)|(down(17)?2u:0)|(down(16)?4u:0)|(down(91)||down(92)?8u:0);
        mods|=arrivingModifier;
        if((mods & ~bound.Modifiers)!=0)chordDeadline=0;
        if(mods==bound.Modifiers)ShortcutPressed();
    }
    public bool Bound => bound!=null;
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr w,int id,uint mods,uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr w,int id);
    [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
    [DllImport("user32.dll")] static extern uint SendInput(uint count, [In] Input[] input,int size);
    [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
    [StructLayout(LayoutKind.Explicit,Size=40)]
    struct Input
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public ushort VirtualKey;
        [FieldOffset(12)] public uint Flags;
        public Input(ushort vk,bool up=false) => (Type,VirtualKey,Flags)=(1,vk,up?2u:0);
    }
    public static bool Down(int key) => GetAsyncKeyState(key)<0;
    public static IntPtr Target()
    {
        var w=GetForegroundWindow();
        GetWindowThreadProcessId(w,out var pid);
        return pid==Environment.ProcessId ? IntPtr.Zero : w;
    }
    public Desktop(Window window, Combo shortcut, Action<bool> fire)
    {
        this.fire=fire;
        handle = new WindowInteropHelper(window).EnsureHandle();
        source = HwndSource.FromHwnd(handle)!;
        source.AddHook(Hook);
        shortcutTimer.Tick+=(_,_)=>SampleShortcut(Down);
        holdTimer.Tick+=(_,_)=>CheckRelease();
        Bind(shortcut);
    }
    public bool Bind(Combo shortcut)
    {
        if (bound==shortcut) return true;
        if (shortcut.Problem()!=null) return false;
        // Acquire the new registration first. A conflict must leave the old one in place.
        int next=toggleId==101 ? 103 : 101;
        if (!RegisterHotKey(handle,next,0x4000|shortcut.Modifiers,shortcut.Key)) return false;
        ClearHold();
        if (Bound) UnregisterHotKey(handle,toggleId);
        bound=shortcut;
        toggleId=next;
        WatchShortcut(watchShortcut);
        return true;
    }
    public bool ListenForCancel(bool enable) => enable ? RegisterHotKey(handle,EscapeId,0x4000,27)
        : UnregisterHotKey(handle,EscapeId);

    // RegisterHotKey only reports presses. Arm the keyboard sink before
    // a hold starts so a fast key-up can't race microphone or UI startup.
    [StructLayout(LayoutKind.Sequential)]
    struct InputDevice { public ushort Page, Usage; public uint Flags; public IntPtr Window; }
    [StructLayout(LayoutKind.Sequential)]
    struct RawHeader { public uint Type, Size; public IntPtr Device, Param; }
    [StructLayout(LayoutKind.Sequential)]
    struct KeyInput
    {
        public RawHeader Header;
        public ushort Scan, Flags, Reserved, Key;
        public uint Message, Extra;
    }
    [DllImport("user32.dll",SetLastError=true)] static extern bool RegisterRawInputDevices(ref InputDevice device,uint count,uint size);
    [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr input,uint kind,out KeyInput data,ref uint size,uint header);
    readonly DispatcherTimer holdTimer=new(DispatcherPriority.Normal){Interval=TimeSpan.FromMilliseconds(12)};
    HoldRelease? hold;
    internal bool Holding => hold?.Active==true;
    internal bool ListeningForRelease => hold?.RawKeyboard==true;
    internal int RegistrationError {get; private set;}
    bool hotkeyQueued;
    void UpdateKeyboardEvents(int startingKey=0)
    {
        bool enable=(watchShortcut && bound!=null) || startingKey>2 || hold is { IsMouse:false };
        if(keyboardEvents==enable)return;
        var device=new InputDevice{Page=1,Usage=6,Flags=enable?0x100u:1u,Window=enable?handle:IntPtr.Zero};
        bool ok=RegisterRawInputDevices(ref device,1,(uint)Marshal.SizeOf<InputDevice>());
        RegistrationError=ok ? 0 : Marshal.GetLastPInvokeError();
        if(ok)keyboardEvents=enable;
    }
    internal bool BeginHold(int key,Action<bool> onRelease)
    {
        if(hold!=null)return false;
        UpdateKeyboardEvents(key);
        hold=new HoldRelease(key,key>2 && keyboardEvents,onRelease);
        if(key==bound?.Key && pendingKeyUp is bool up)
            hold.Input(key,up,Environment.TickCount64);
        CheckRelease();
        holdTimer.Start();
        return true;
    }
    internal void CancelHold() => hold?.Cancel();
    void ClearHold()
    {
        holdTimer.Stop();
        hold=null;
        UpdateKeyboardEvents();
    }
    void CheckRelease()
    {
        if(hold is not { } current || !current.Released(Down(current.Key),Environment.TickCount64))return;
        ClearHold();
        current.Complete();
    }
    internal void OnKeyInput(int key,uint flags,Func<int,bool>? down=null)
    {
        bool up=(flags&1)!=0;
        if(!up && watchShortcut && mainDown && chordDeadline!=0 && bound!=null)
        {
            uint modifier=key switch {
                18 or 164 or 165=>1,17 or 162 or 163=>2,16 or 160 or 161=>4,91 or 92=>8,_=>0
            };
            if(modifier!=0)
            {
                MainKeyChanged(true,down??Down,modifier);
                if(hotkeyQueued)pendingKeyUp=false;
            }
        }
        if(watchShortcut && key==bound?.Key)
        {
            MainKeyChanged(!up,down??Down);
            if(hotkeyQueued)pendingKeyUp=up;
        }
        if(key==hold?.Key)hold.Input(key,up,Environment.TickCount64);
    }
    internal bool HandleLocalKey(KeyEventArgs ev)
    {
        if(hold is not { IsMouse:false } current)return false;
        var key=KeyInterop.VirtualKeyFromKey(ev.Key==Key.System?ev.SystemKey:ev.Key);
        if(key!=current.Key)return false;
        current.Input(key,ev.RoutedEvent==Keyboard.PreviewKeyUpEvent,Environment.TickCount64);
        return true;
    }
    internal void MouseReleased()
    {
        if(hold is not { IsMouse:true } current)return;
        current.Input(current.Key,true,Environment.TickCount64);
        CheckRelease();
    }
    internal void ShortcutPressed()
    {
        if(bound==null)return;
        chordDeadline=0;
        mainDown=true;
        if(hold!=null)
        {
            // Consume repeats here, before a queued action can outlive its hold.
            hold.Input((int)bound.Key,false,Environment.TickCount64);
            return;
        }
        if(hotkeyQueued)return;
        hotkeyQueued=true;
        pendingKeyUp=null;
        var shortcut=bound;
        source.Dispatcher.BeginInvoke(DispatcherPriority.Normal,()=>{
            hotkeyQueued=false;
            if(bound==shortcut && hold==null)fire(false);
            pendingKeyUp=null;
        });
    }
    IntPtr Hook(IntPtr hwnd,int msg,IntPtr wParam,IntPtr lParam,ref bool handled)
    {
        if(msg==0x00FF && keyboardEvents) // WM_INPUT
        {
            uint size=(uint)Marshal.SizeOf<KeyInput>();
            uint read=GetRawInputData(lParam,0x10000003,out var input,ref size,(uint)Marshal.SizeOf<RawHeader>());
            if(read==Marshal.SizeOf<KeyInput>() && input.Header.Type==1)
                OnKeyInput(input.Key,input.Flags);
        }
        if (msg==0x312 && (wParam==toggleId || wParam==EscapeId))
        {
            handled=true;
            if(wParam==EscapeId)source.Dispatcher.BeginInvoke(DispatcherPriority.Normal,()=>fire(true));
            else ShortcutPressed();
        }
        return IntPtr.Zero;
    }

    public static async Task<string> Deliver(string text, IntPtr target, CancellationToken token=default)
    {
        for (int n=0;;n++)
        {
            token.ThrowIfCancellationRequested();
            try { Clipboard.SetText(text); break; }
            catch (COMException) when (n<4) { await Task.Delay(50,token); }
            catch (COMException) { throw new UserError("Clipboard is busy. Copy the transcript from Dictation."); }
        }
        if (target==IntPtr.Zero) return "Copied to clipboard";
        var sequence=GetClipboardSequenceNumber();
        for (int n=0;n<30 && ModifiersDown();n++) await Task.Delay(30,token);
        token.ThrowIfCancellationRequested();
        if (sequence!=GetClipboardSequenceNumber()) return "Clipboard changed. Copy the text from Dictation.";
        if (ModifiersDown() || Target()!=target) return "Copied • Press Ctrl + V to paste";
        Input[] keys = [new(17),new(86),new(86,true),new(17,true)];
        return SendInput(4,keys,Marshal.SizeOf<Input>())==4 ? "Paste sent • Text copied" : "Copied • Press Ctrl + V to paste";
    }
    static bool ModifiersDown() => Down(16)||Down(17)||Down(18)||Down(91)||Down(92);
    public void Dispose()
    {
        shortcutTimer.Stop();
        watchShortcut=false;
        ClearHold();
        bound=null;
        source.RemoveHook(Hook);
        UnregisterHotKey(handle,toggleId);
        UnregisterHotKey(handle,EscapeId);
    }
}
