global using System;
global using System.Collections.Generic;
global using System.IO;
global using System.Linq;
global using System.Threading;
global using System.Threading.Tasks;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Murmur;

internal record Engine(string Provider, string Model, string Label)
{
    public static readonly Engine[] All =
    [
        new("Groq", "whisper-large-v3-turbo", "Whisper Large v3 Turbo"),
        new("Groq", "whisper-large-v3", "Whisper Large v3"),
        new("OpenAI", "gpt-transcribe", "GPT Transcribe")
    ];
    public bool Groq => Provider == "Groq";
    public string BaseUrl => Groq ? "https://api.groq.com/openai/v1/" : "https://api.openai.com/v1/";
    public string KeysUrl => Groq ? "https://console.groq.com/keys" : "https://platform.openai.com/api-keys";
    public string UsageUrl => Groq ? "https://console.groq.com/settings/limits" : "https://platform.openai.com/usage";
}

internal record Entry(DateTimeOffset At, string Text, double Seconds, string Provider, int Words, WritingMode? Mode=null);
internal record AudioClip(DateTimeOffset At, double Seconds);
internal record GroqLimits(int HourMinutes=30, int DayMinutes=120);
internal readonly record struct AudioBalance(int Minutes, double UsedSeconds)
{
    public double LeftSeconds => Math.Max(0,Minutes*60.0-UsedSeconds);
    public double Fraction => Minutes>0 ? Math.Clamp(LeftSeconds/(Minutes*60.0),0,1) : 0;
    public string Label
    {
        get
        {
            int seconds=(int)Math.Floor(LeftSeconds);
            if(seconds==0 && LeftSeconds>0)return "<1s left";
            if(seconds%60==0)return $"{seconds/60:N0} min left";
            return seconds<60 ? $"{seconds}s left" : $"{seconds/60:N0}m {seconds%60:00}s left";
        }
    }
}

internal sealed class Daily
{
    public double Seconds { get; set; }
    public int Requests { get; set; }
    public int Words { get; set; }
    public void Add(Daily other)
    {
        Seconds += other.Seconds;
        Requests += other.Requests;
        Words += other.Words;
    }
}

internal sealed class Profile
{
    public string Model { get; set; } = Engine.All[0].Model;
    public Dictionary<string, string> Keys { get; set; } = new();
    public Dictionary<string, Limit> Limits { get; set; } = new();
    public Dictionary<string, int> MonthlyMinutes { get; set; } = new();
    public GroqLimits GroqLimits { get; set; } = new();
    public List<AudioClip>? GroqAudio { get; set; }
    public Dictionary<string, Daily> Usage { get; set; } = new();
    public List<Entry> History { get; set; } = new();
    public string Vocabulary { get; set; } = "";
    public List<Phrase> Corrections { get; set; } = new();
    public List<Phrase> Snippets { get; set; } = new();
    public string Language { get; set; } = "";
    public string Microphone { get; set; } = "";
    public int Shortcut { get; set; }
    public Desktop.Combo? CustomShortcut { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public Desktop.Combo Hotkey => CustomShortcut is { } custom && custom.Problem()==null
        ? custom : Desktop.Shortcuts[(uint)Shortcut<Desktop.Shortcuts.Length?Shortcut:0];
    public bool Hold { get; set; }
    public bool Paste { get; set; } = true;
    public bool KeepHistory { get; set; } = true;
    public bool CleanUp { get; set; }
    public WritingMode? WritingStyle { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public WritingMode Mode => WritingStyle ?? (CleanUp ? WritingMode.Clean : WritingMode.Original);
    public bool Tray { get; set; } = true;

    [System.Text.Json.Serialization.JsonIgnore]
    public Engine Active => Engine.All.FirstOrDefault(e => e.Model == Model) ?? Engine.All[0];

    public string Key(Engine e) => Keys.GetValueOrDefault(e.Provider,"");
    public void SetKey(Engine e, string key)
    {
        if (Key(e) != key)
            foreach (var choice in Engine.All.Where(a => a.Provider == e.Provider)) Limits.Remove(choice.Model);
        if (string.IsNullOrEmpty(key)) Keys.Remove(e.Provider);
        else Keys[e.Provider] = key;
    }

    private static string DayKey(DateTime d, string provider) => d.ToString("yyyyMMdd",CultureInfo.InvariantCulture) + provider;
    public Daily Day(DateTime d, string provider) => Usage.GetValueOrDefault(DayKey(d,provider)) ?? new();
    public Daily Month(DateTime d, string provider)
    {
        Daily total = new();
        for (int i=0; i<d.Day; i++) total.Add(Day(d.AddDays(-i),provider));
        return total;
    }
    // Only legacy profiles need to seed the rolling counters from saved history.
    // Once initialized, this list is independent of transcript retention.
    internal List<AudioClip> RecentGroqAudio(DateTimeOffset now)
    {
        GroqAudio ??= History.Where(h=>h.Provider=="Groq").Select(h=>new AudioClip(h.At,h.Seconds)).ToList();
        var cutoff=now.AddHours(-24);
        GroqAudio.RemoveAll(c=>c.At<=cutoff || c.Seconds<=0 || !double.IsFinite(c.Seconds));
        return GroqAudio;
    }

    public (AudioBalance Hour, AudioBalance Day) GroqRemaining(DateTimeOffset now)
    {
        double hour=0,day=0;
        var cutoff=now.AddHours(-1);
        foreach(var clip in RecentGroqAudio(now))
        {
            if(clip.At>now)continue;
            day+=clip.Seconds;
            if(clip.At>cutoff)hour+=clip.Seconds;
        }
        return (new(GroqLimits.HourMinutes,hour),new(GroqLimits.DayMinutes,day));
    }

    public Entry Record(Engine engine, string text, double seconds, DateTimeOffset at)
    {
        int words = Regex.Count(text,@"[\p{L}\p{N}]+(?:['’\-][\p{L}\p{N}]+)*");
        var key = DayKey(at.LocalDateTime, engine.Provider);
        if (!Usage.TryGetValue(key,out var day)) Usage[key] = day = new();
        day.Requests++;
        day.Seconds += seconds;
        day.Words += words;
        if(engine.Groq && seconds>0)RecentGroqAudio(at).Add(new(at,seconds));
        var result = new Entry(at, text, seconds, engine.Provider, words,Mode);
        if (KeepHistory && text.Length > 0)
        {
            History.Insert(0,result);
            if (History.Count>100) History.RemoveRange(100,History.Count-100);
        }
        return result;
    }

    public static string Format(string text, bool cleanUp)
    {
        if (!cleanUp) return text.Trim();
        // Keep this opt-in and conservative. Never send a transcript to another model.
        text = Regex.Replace(text,@"(?m)^[ \t]*(?:[Uu]h+|[Uu]m+|[Ee]rm+|[Uu]mm+h+)[,.…]+[ \t]+(?=\S)","", RegexOptions.CultureInvariant);
        text = Regex.Replace(text,@"(?i),[ \t]+new[ \t]+(line|paragraph)\b[,. \t]*(?=\w)",m =>
            m.Groups[1].Value.Equals("line",StringComparison.OrdinalIgnoreCase) ? "\r\n" : "\r\n\r\n");
        text=Regex.Replace(Regex.Replace(text,@"[ \t]+"," "),@" +([.,!?;:])","$1").Trim();
        text=Regex.Replace(text,@"(?<![\w./@])i(?=\s|$|[!?.,]|['’](?:m|ll|d|ve)\b)","I");
        return SentenceCase(text);
    }

    internal static string SentenceCase(string text) =>
        Regex.Replace(text,@"(?m)(?:^|(?<=[.!?])\s+)[a-z](?![A-Z])",
            match=>match.Value.ToUpperInvariant());
}

internal sealed class Vault(string path)
{
    public static Vault Local() => new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Murmur","profile.dat"));

    public Profile Load()
    {
        if (!File.Exists(path)) return new();
        byte[] bytes = ProtectedData.Unprotect(File.ReadAllBytes(path),null, DataProtectionScope.CurrentUser);
        try
        {
            var profile=JsonSerializer.Deserialize<Profile>(bytes) ?? throw new InvalidDataException();
            profile.RecentGroqAudio(DateTimeOffset.Now);
            return profile;
        }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    public void Save(Profile value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        value.RecentGroqAudio(DateTimeOffset.Now);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value);
        try
        {
            var encrypted = ProtectedData.Protect(bytes,null,DataProtectionScope.CurrentUser);
            File.WriteAllBytes(path+".tmp",encrypted);
            File.Move(path+".tmp",path,true);
        }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }
}
