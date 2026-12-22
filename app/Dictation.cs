namespace Murmur;

// Split the provider and delivery steps from the microphone and UI. Tests can
// run the same path with in-memory audio and an isolated destination.
internal sealed class Dictation(Transcriber provider, Func<string,IntPtr,CancellationToken,Task<string>> deliver)
{
    public static readonly Dictation Live = new(Transcriber.Live,Desktop.Deliver);

    public async Task<string> Run(Profile data, ArraySegment<byte> wave, double seconds, IntPtr target,
        Action<Entry> completed, CancellationToken token)
    {
        var e=data.Active;
        var text=await provider.Transcribe(e,data.Key(e),wave,data.Language,data.Vocabulary,
            count=>data.Limits[e.Model]=count, token);
        token.ThrowIfCancellationRequested();
        var output=Writing.Apply(data,text);
        var entry=data.Record(e,output,seconds,DateTimeOffset.Now);
        if (output.Length==0)return "";
        completed(entry);
        return await deliver(output,data.Paste?target:IntPtr.Zero,token);
    }
}
