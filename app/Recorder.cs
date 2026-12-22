using System.Runtime.InteropServices;

namespace Murmur;

internal interface IRecording : IDisposable
{
    double Seconds { get; }
    double Level { get; }
    void Read();
    ArraySegment<byte> Finish();
}

// The opening worker owns the device until setup finishes. Only the UI
// thread reads, resets and closes a recorder after that handoff.
internal sealed class Recorder : IRecording
{
    public const int MaxSeconds = 12 * 60;
    const int BytesPerSecond = 32000;
    const int BufferSize = 1600;
    [StructLayout(LayoutKind.Sequential,Pack=2)]
    struct Format
    {
        public ushort Tag, Channels;
        public uint Rate, Bytes;
        public ushort Align, Bits, Extra;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Header
    {
        public IntPtr Data;
        public uint Size, Recorded;
        public UIntPtr User;
        public uint Flags, Loops;
        public IntPtr Next, Reserved;
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Capabilities
    {
        public ushort Maker, Product;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string Name;
        public uint Formats;
        public ushort Channels, Reserved;
    }
    [DllImport("winmm.dll")] static extern uint waveInGetNumDevs();
    [DllImport("winmm.dll")] static extern uint waveInGetDevCapsW(UIntPtr id, out Capabilities caps, int size);
    [DllImport("winmm.dll")] static extern uint waveInOpen(out IntPtr h, uint id, ref Format fmt, IntPtr cb, IntPtr user, uint flags);
    [DllImport("winmm.dll")] static extern uint waveInPrepareHeader(IntPtr h, IntPtr header, int size);
    [DllImport("winmm.dll")] static extern uint waveInAddBuffer(IntPtr h, IntPtr header, int size);
    [DllImport("winmm.dll")] static extern uint waveInStart(IntPtr h);
    [DllImport("winmm.dll")] static extern uint waveInReset(IntPtr h);
    [DllImport("winmm.dll")] static extern uint waveInUnprepareHeader(IntPtr h, IntPtr header, int size);
    [DllImport("winmm.dll")] static extern uint waveInClose(IntPtr h);

    static readonly int HeaderSize = Marshal.SizeOf<Header>();
    readonly List<IntPtr> buffers = new();
    const int WaveHeaderSize=44;
    readonly MemoryStream audio = BeginWave();
    readonly byte[] block = new byte[BufferSize];
    IntPtr device;
    bool stopped;
    int next;
    public double Level { get; private set; }
    public double Peak { get; private set; }
    public double Seconds => (audio.Length-WaveHeaderSize)/(double)BytesPerSecond;
    public static IEnumerable<(uint Id,string Name)> Inputs()
    {
        var names = new HashSet<string>();
        for (uint i=0;i<waveInGetNumDevs();i++)
            if (waveInGetDevCapsW(i,out var caps,Marshal.SizeOf<Capabilities>())==0)
            {
                string name = caps.Name;
                if (!names.Add(name)) name += $" ({i+1})";
                yield return (i,name);
            }
    }

    static void Check(uint error)
    {
        if (error != 0)
            throw new UserError("Microphone unavailable. Check your input and Windows microphone permissions.");
    }
    public Recorder(string input,CancellationToken token=default)
    {
        uint id = uint.MaxValue;
        if (input.Length!=0)
            id = Inputs().Where(x=>x.Name==input).Select(x=>x.Id).DefaultIfEmpty(uint.MaxValue-1).First();
        if (id==uint.MaxValue-1) throw new UserError("That microphone is disconnected. Select another input.");
        var format = new Format { Tag=1, Channels=1, Rate=16000, Bytes=BytesPerSecond, Align=2, Bits=16 };
        token.ThrowIfCancellationRequested();
        Check(waveInOpen(out device,id,ref format,IntPtr.Zero,IntPtr.Zero,0));
        try
        {
            for (int i=0;i<32;i++)
            {
                token.ThrowIfCancellationRequested();
                var ptr = Marshal.AllocHGlobal(HeaderSize+BufferSize);
                buffers.Add(ptr);
                Marshal.StructureToPtr(new Header { Data=ptr+HeaderSize,Size=BufferSize },ptr,false);
                Check(waveInPrepareHeader(device,ptr,HeaderSize));
                Check(waveInAddBuffer(device,ptr,HeaderSize));
                // Start with 200 ms queued. Prepare the other buffers while capturing.
                if(i==3)
                {
                    token.ThrowIfCancellationRequested();
                    Check(waveInStart(device));
                }
            }
        }
        catch { Dispose(); throw; }
    }

    public void Read() => Read(false);
    void Read(bool ending)
    {
        Level *= .80;
        for (int n=0;n<buffers.Count;n++)
        {
            var ptr = buffers[next];
            var header = Marshal.PtrToStructure<Header>(ptr);
            if ((header.Flags & 1)==0) break; // WHDR_DONE
            int len=(int)Math.Min(header.Recorded,BufferSize);
            if (len>0)
            {
                Marshal.Copy(header.Data,block,0,len);
                audio.Write(block,0,len);
                double sum=0;
                foreach (short sample in MemoryMarshal.Cast<byte,short>(block.AsSpan(0,len)))
                    sum += sample*(double)sample;
                var rms=Math.Sqrt(sum*2/len)/32768;
                Peak=Math.Max(Peak,rms);
                Level=Math.Max(Level,Math.Min(1,Math.Sqrt(rms*5)));
            }
            if (!ending) Check(waveInAddBuffer(device,ptr,HeaderSize));
            next=(next+1)%buffers.Count;
        }
    }

    public ArraySegment<byte> Finish()
    {
        Check(waveInReset(device));
        stopped=true;
        Read(true);
        return FinishWave(audio,Peak);
    }

    internal static MemoryStream BeginWave()
    {
        var stream=new MemoryStream();
        stream.SetLength(WaveHeaderSize);
        stream.Position=WaveHeaderSize;
        return stream;
    }

    // The HTTP content keeps a reference to the recording buffer. Fill its
    // reserved header in place and expose only the recorded bytes.
    internal static ArraySegment<byte> FinishWave(MemoryStream stream,double peak)
    {
        // A tap or silent hold ends quietly and never reaches the provider.
        if (stream.Length-WaveHeaderSize<.35*BytesPerSecond || peak<.001)return default;
        // Trim only nearly silent edges. Keep 200 ms on each side, every
        // interior pause, and the original audio when the signal is faint.
        var samples=MemoryMarshal.Cast<byte,short>(stream.GetBuffer().AsSpan(WaveHeaderSize,(int)stream.Length-WaveHeaderSize));
        int first=0,last=samples.Length;
        while(first<last && samples[first] is >= -16 and <= 16)first++;
        while(last>first && samples[last-1] is >= -16 and <= 16)last--;
        if(last>first)
        {
            first=Math.Max(0,first-3200);
            last=Math.Min(samples.Length,last+3200);
            if(first>0)samples[first..last].CopyTo(samples);
            stream.SetLength(WaveHeaderSize+(last-first)*2);
        }
        int length=checked((int)stream.Length);
        stream.Position=0;
        using var writer=new BinaryWriter(stream,System.Text.Encoding.UTF8,leaveOpen:true);
        writer.Write("RIFF"u8); writer.Write(length-8);
        writer.Write("WAVEfmt "u8); writer.Write(16);
        writer.Write((short)1); writer.Write((short)1); writer.Write(16000); writer.Write(BytesPerSecond);
        writer.Write((short)2); writer.Write((short)16);
        writer.Write("data"u8); writer.Write(length-WaveHeaderSize);
        return new(stream.GetBuffer(),0,length);
    }
    public void Dispose()
    {
        if (device==IntPtr.Zero) return;
        if(!stopped)waveInReset(device);
        foreach (var ptr in buffers)
        {
            if (waveInUnprepareHeader(device,ptr,HeaderSize)!=33) Marshal.FreeHGlobal(ptr);
        }
        waveInClose(device);
        device=IntPtr.Zero;
        buffers.Clear();
        audio.Dispose();
    }
}
