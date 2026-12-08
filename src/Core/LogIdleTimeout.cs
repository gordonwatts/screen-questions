namespace ScreenQuestions.Core;

public sealed class LogIdleTimeout
{
    DateTimeOffset? hiddenSince;

    public void MarkHidden(DateTimeOffset now) => hiddenSince ??= now;

    public void MarkVisible() => hiddenSince = null;

    public bool TryExpire(DateTimeOffset now, int timeoutMinutes, bool keepActiveSession)
    {
        if (keepActiveSession || hiddenSince is not { } hidden || now - hidden < TimeSpan.FromMinutes(timeoutMinutes))
            return false;

        // A capture can start a fresh session while the main log stays hidden.
        hiddenSince = now;
        return true;
    }
}
