namespace Myria.Mono.Lib.Simulation;

/// <summary>
/// The world's time of day (light, sky, the night tag). On the Mono realm it's the server's clock,
/// sent to clients so everyone sees the same; offline the client runs its own.
/// <see cref="TimeOfDay"/> is in [0, 1): 0 = midnight, 0.25 = dawn, 0.5 = noon, 0.75 = dusk.
/// </summary>
public sealed class WorldClock
{
    public const float SecondsPerDay = 720f;  // 12 real minutes per game day

    /// <summary>Fraction of the day elapsed: 0 = midnight, 0.5 = noon.</summary>
    public float TimeOfDay { get; private set; }

    public WorldClock(float timeOfDay = 0.35f) => Set(timeOfDay);  // start near morning

    /// <summary>True between dusk (0.78) and dawn (0.22).</summary>
    public bool IsNight => TimeOfDay < 0.22f || TimeOfDay > 0.78f;

    public void Advance(float dt) => Set(TimeOfDay + dt / SecondsPerDay);

    /// <summary>Jumps to a time of day (the server's, online), wrapped into [0, 1).</summary>
    public void Set(float timeOfDay)
    {
        float t = timeOfDay % 1f;
        TimeOfDay = t < 0f ? t + 1f : t;
    }
}
