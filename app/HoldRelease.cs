namespace Murmur;

// All input and timing decisions run on the window dispatcher. A press owns
// the shortcut until release, even when recording has already been cancelled.
internal sealed class HoldRelease(int key, bool rawKeyboard, Action<bool> completed)
{
    internal int Key => key;
    internal bool RawKeyboard => rawKeyboard;
    internal bool IsMouse => key is 1 or 2;
    internal bool Active => finish!=null;
    Action<bool>? finish=completed;
    long? upAt, missingSince;
    bool observed,sampledDown;

    internal void Cancel() => finish=null;

    internal void Input(int inputKey,bool up,long now)
    {
        if(inputKey!=key)return;
        observed=true;
        if(up)
        {
            upAt??=now;
            missingSince??=now;
        }
        else upAt=missingSince=null;
    }

    internal bool Released(bool down,long now)
    {
        if(down)
        {
            sampledDown=observed=true;
            missingSince=null;
            return false;
        }
        missingSince??=now;
        // Some keyboards send break/make pairs during repeat. Give the
        // matching down event a chance to retract the tentative key-up.
        if(upAt is long up)return IsMouse || now-Math.Max(up,missingSince.Value)>=48;

        // GetAsyncKeyState can report zero for a registered hotkey. When
        // raw input is available, allow even the slowest first repeat to
        // arrive before treating silence as a missed key-up.
        int fallback=sampledDown ? 100 : rawKeyboard ? 1250 : 180;
        return now-missingSince>=fallback;
    }

    internal void Complete()
    {
        var callback=finish;
        finish=null;
        // A tap released before we could observe it must never upload the
        // audio collected while waiting for the missed-release timeout.
        callback?.Invoke(observed);
    }
}
