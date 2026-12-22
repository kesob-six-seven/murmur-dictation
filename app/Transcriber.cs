using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Murmur;

internal sealed record Limit(long? Left, long? Total, DateTimeOffset Seen, DateTimeOffset? Resets)
{
    public bool Current(DateTimeOffset now) => Left.HasValue && now >= Seen && now < (Resets ?? Seen.AddMinutes(5));
    public static Limit Read(HttpResponseMessage response, DateTimeOffset now)
    {
        string? Header(string suffix) => response.Headers.TryGetValues("x-ratelimit-"+suffix+"-requests", out var vals)
            ? vals.FirstOrDefault() : null;
        long? Count(string suffix) => long.TryParse(Header(suffix),out long n) && n>=0 ? n : null;
        var delay = Duration(Header("reset"));
        return new(Count("remaining"), Count("limit"), now, delay.HasValue ? now.Add(delay.Value) : null);
    }

    // Providers return durations such as 2m59.56s, 1d3h or 340ms.
    internal static TimeSpan? Duration(string? input)
    {
        if (string.IsNullOrWhiteSpace(input) || input.Length > 80) return null;
        double seconds = 0;
        var cursor = 0;
        foreach (Match m in Regex.Matches(input,@"(\d{1,10}(?:\.\d+)?)(ms|s|m|h|d)"))
        {
            if (m.Index!=cursor) return null;
            cursor+=m.Length;
            seconds+=double.Parse(m.Groups[1].Value,CultureInfo.InvariantCulture)*
                (m.Groups[2].Value switch {"ms"=>0.001,"m"=>60,"h"=>3600,"d"=>86400,_=>1});
        }
        return cursor==input.Length && seconds<=31*86400 ? TimeSpan.FromSeconds(seconds) : null;
    }
}

internal sealed class UserError(string message) : Exception(message);

internal sealed class Transcriber(HttpClient client)
{
    internal static readonly Transcriber Live = new(new HttpClient(new SocketsHttpHandler {
        AllowAutoRedirect=false, PooledConnectionIdleTimeout=TimeSpan.FromMinutes(10)
    })
        { Timeout = TimeSpan.FromSeconds(120) });

    string? warmOrigin;
    long nextWarmup;
    internal async Task Prepare(Engine engine)
    {
        if(warmOrigin==engine.BaseUrl && Environment.TickCount64<nextWarmup)return;
        warmOrigin=engine.BaseUrl;
        nextWarmup=Environment.TickCount64+240000;
        // No authentication or audio. Even an HTTP error can leave a
        // reusable TLS connection. Never wait for this on the upload path.
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(4));
        using var head=new HttpRequestMessage(HttpMethod.Head,engine.BaseUrl){
            Version=HttpVersion.Version20, VersionPolicy=HttpVersionPolicy.RequestVersionOrLower
        };
        try { using var response=await client.SendAsync(head,timeout.Token); }
        catch(HttpRequestException){nextWarmup=0;}
        catch(OperationCanceledException){nextWarmup=0;}
    }

    internal static void Validate(Engine engine, string key)
    {
        if (key.Length==0 || key.Any(c=>c<=32 || c>=127))
            throw new UserError("Enter a valid API key without spaces.");
        if ((engine.Groq && key.StartsWith("sk-",StringComparison.Ordinal)) ||
            (!engine.Groq && key.StartsWith("gsk_",StringComparison.Ordinal)))
            throw new UserError($"This looks like a key for another provider. Check your {engine.Provider} key.");
    }

    static HttpRequestMessage Request(Engine engine, string key, string path, HttpMethod method)
    {
        Validate(engine,key);
        var request = new HttpRequestMessage(method,engine.BaseUrl+path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        return request;
    }

    static void Check(HttpResponseMessage response, string provider)
    {
        if (response.IsSuccessStatusCode) return;
        var retry = response.Headers.RetryAfter?.Delta;
        throw new UserError(response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => $"{provider} rejected the API key. Replace it in API keys.",
            HttpStatusCode.Forbidden => $"This key lacks access. Check your {provider} project permissions.",
            HttpStatusCode.TooManyRequests => retry.HasValue
                ? $"{provider} reached a limit. Try again in {Math.Ceiling(retry.Value.TotalSeconds)} seconds."
                : $"{provider} reached a limit. Check usage and billing on your account.",
            HttpStatusCode.NotFound => $"Model unavailable. Check your {provider} model access.",
            HttpStatusCode.RequestEntityTooLarge => "This recording is too long. Try a shorter dictation.",
            HttpStatusCode.BadRequest => $"Check your model, language and dictionary in {provider}. The request was rejected.",
            _ => $"{provider} returned error {(int)response.StatusCode}. Please try again later."
        });
    }

    public async Task Verify(Engine engine, string key, CancellationToken token)
    {
        using var request = Request(engine,key,"models/"+engine.Model,HttpMethod.Get);
        using var response = await client.SendAsync(request,token);
        Check(response,engine.Provider);
    }

    public async Task<string> Transcribe(Engine engine, string key, ArraySegment<byte> wave, string language,
        string vocabulary, Action<Limit> update, CancellationToken token)
    {
        using var request = Request(engine,key,"audio/transcriptions",HttpMethod.Post);
        request.Version=HttpVersion.Version20;
        request.VersionPolicy=HttpVersionPolicy.RequestVersionOrLower;
        request.Headers.ExpectContinue=false;
        var body = new MultipartFormDataContent();
        request.Content = body;
        body.Add(new StringContent(engine.Model),"model");
        if (language.Length > 0) body.Add(new StringContent(language),engine.Groq ? "language" : "languages[]");
        var terms = vocabulary.Split(['\r','\n'],StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
        if (terms.Length>0) body.Add(new StringContent(string.Join(", ",terms)), "prompt");
        var file = new ByteArrayContent(wave.Array!,wave.Offset,wave.Count);
        file.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
        body.Add(file,"file","dictation.wav");
        using var response = await client.SendAsync(request,token);
        if (response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.TooManyRequests)
            update(Limit.Read(response,DateTimeOffset.Now));
        Check(response,engine.Provider);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
        if (!json.RootElement.TryGetProperty("text",out var text) || text.ValueKind!=JsonValueKind.String)
            throw new UserError("The provider did not return a transcript.");
        return text.GetString()!.Trim();
    }
}
