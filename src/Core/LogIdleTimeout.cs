namespace ScreenQuestions.Core;

public sealed class LogIdleTimeout
{
    static readonly TimeSpan Timeout = TimeSpan.FromHours(8);
    DateTimeOffset? hiddenSince;

    public void MarkHidden(DateTimeOffset now) => hiddenSince ??= now;

    public void MarkVisible() => hiddenSince = null;

    public bool TryExpire(DateTimeOffset now, bool keepActiveSession)
    {
        if (keepActiveSession || hiddenSince is not { } hidden || now - hidden < Timeout)
            return false;

        // A capture can start a fresh session while the main log stays hidden.
        hiddenSince = now;
        return true;
    }
}
