using System.Diagnostics;

namespace Windows11ContextMenuManager.Controls;

internal readonly struct ScalarAnimation(double from, double to, long startTimestamp, double durationSeconds)
{
    public bool IsActive { get; } = durationSeconds > 0;

    public static ScalarAnimation Start(double from, double to, long now, double durationSeconds) =>
        new(from, to, now, durationSeconds);

    public ScalarAnimation ShiftBy(double delta) =>
        IsActive ? new(from + delta, to + delta, startTimestamp, durationSeconds) : default;

    public double Evaluate(long now)
    {
        if (!IsActive)
            return to;

        var progress = GetProgress(now);
        var eased = 1.0 - Math.Pow(1.0 - progress, 3);
        return from + (to - from) * eased;
    }

    public bool IsCompleted(long now) => !IsActive || GetProgress(now) >= 1.0;

    private double GetProgress(long now)
    {
        var elapsed = Stopwatch.GetElapsedTime(startTimestamp, now).TotalSeconds;
        return Math.Clamp(elapsed / durationSeconds, 0.0, 1.0);
    }
}
