using System.Text;
using System.Text.RegularExpressions;

namespace Murmur;

internal enum WritingMode { Original, Clean, Notes }
internal sealed record Phrase(string Spoken,string Written);

internal static class Writing
{
    public static string Normalize(string phrase) => Regex.Replace(phrase.Trim(),@"\s+"," ");

    public static string Apply(Profile data,string raw) => Apply(data,raw,data.Mode);

    internal static string Apply(Profile data,string raw,WritingMode mode)
    {
        var text=Profile.Format(raw,mode!=WritingMode.Original);
        if(text.Length==0)return "";
        // A standalone spoken snippet should preserve its exact punctuation even if
        // the speech service automatically appended a full stop to the trigger.
        var spoken=Normalize(text);
        var exact=data.Snippets.FirstOrDefault(p=>p.Spoken.Equals(spoken,StringComparison.OrdinalIgnoreCase))
            ?? data.Snippets.FirstOrDefault(p=>p.Spoken.Equals(spoken.TrimEnd('.','!','?','。','！','？'),StringComparison.OrdinalIgnoreCase));
        if(exact!=null)return exact.Written;

        if(mode==WritingMode.Notes)
        {
            text=Regex.Replace(text,@"(?i),[ \t]+(?:new bullet(?: point)?|next point)\b[:,. \t]*(?=\w)","\n");
            var lines=Regex.Split(text,@"(?<=[.!?])\s+|(?<=[。！？।])\s*|[;\r\n•]+");
            text=string.Join("\r\n",lines.Select(line=>Regex.Replace(line.Trim(),@"^[-*]\s+",""))
                .Where(line=>line.Length>0).Select(line=>"• "+Profile.SentenceCase(line)));
        }
        if(data.Corrections.Count+data.Snippets.Count==0)return text;

        // Match literal whole phrases longest first, never treating user text as
        // a pattern or rescanning expansions. Keep replacements local to delivery.
        var lookup=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(var item in data.Corrections.Concat(data.Snippets))
            if(item.Spoken.Length>0)lookup[item.Spoken]=item.Written;
        if(lookup.Count==0)return text;
        var alternatives=lookup.Keys.OrderByDescending(k=>k.Length)
            .Select(k=>Regex.Escape(k).Replace(@"\ ",@"[ \t]+"));
        string pattern=@"(?<![\p{L}\p{M}\p{N}_])(?:"+string.Join("|",alternatives)+@")(?![\p{L}\p{M}\p{N}_])";
        var result=new StringBuilder();
        int cursor=0;
        foreach(Match match in Regex.Matches(text,pattern,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromSeconds(2)))
        {
            if(match.Index<cursor || !lookup.TryGetValue(Normalize(match.Value),out var replacement))continue;
            if(result.Length+replacement.Length>150000)
                throw new UserError("The expanded text is too long. Shorten the snippet or its trigger.");
            result.Append(text,cursor,match.Index-cursor);
            result.Append(replacement);
            cursor=match.Index+match.Length;
            if(cursor<text.Length && replacement.Length>0 && ".!?".Contains(text[cursor]) && text[cursor]==replacement[^1])
                cursor++;
        }
        return result.Append(text,cursor,text.Length-cursor).ToString();
    }
}
