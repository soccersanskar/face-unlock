using System.Text.Json;

namespace FaceUnlock;

/// <summary>What enrolment keeps: number vectors, never pictures.</summary>
public sealed class Templates
{
    public int Version { get; set; } = 2;
    public CameraChoice Camera { get; set; } = new(0, "DSHOW");
    public List<float[]> Front { get; set; } = [];
    public List<float[]> Left { get; set; } = [];
    public List<float[]> Right { get; set; } = [];
    /// <summary>Angles between looking ahead and a full turn. Faces saved before 0.4 have none.</summary>
    public List<float[]> LeftHalf { get; set; } = [];
    public List<float[]> RightHalf { get; set; } = [];
    /// <summary>What the owner looked like at the lock screen since setup, newest last. See Learn.</summary>
    public List<float[]> Learned { get; set; } = [];
    /// <summary>What the owner calls this face.</summary>
    public string Name { get; set; } = "";
    /// <summary>Other faces that open the same account. Kept inside the first one, so there is one file for an account.</summary>
    public List<Templates> Others { get; set; } = [];
    public double YawFront { get; set; }
    /// <summary>Face.Width when looking ahead.</summary>
    public double WidthFront { get; set; }

    /// <summary>Nose shift a turn must reach during setup, about 25 degrees.</summary>
    public const double TurnNeeded = 0.20;

    /// <summary>
    /// How real the owner looks on their own webcam (see FaceEngine.Live): what three quarters of the
    /// frames during setup reached, and what nine in ten did. Null for faces saved before 0.4.
    /// </summary>
    public double? LiveUsual { get; set; }
    public double? LiveLow { get; set; }

    public bool IsComplete => Version == 2 && Front.Count > 0 && Left.Count > 0 && Right.Count > 0 && WidthFront > 0;

    public double ScoreFront(float[] v) => Best(Front, v);
    /// <summary>The best match from any angle, with what it learned since.</summary>
    public double Score(float[] v) => Math.Max(ScoreSetup(v), Best(Learned, v));
    /// <summary>The best match with the setup alone.</summary>
    public double ScoreSetup(float[] v) => new[] { Front, LeftHalf, RightHalf, Left, Right }.Max(set => Best(set, v));

    /// <summary>
    /// After someone was let in, keeps the few pictures of the same uninterrupted look that matched worst, so that
    /// this light, these glasses or this angle match at once next time. They must still resemble the setup itself,
    /// so that what it learns can't drift towards someone else.
    /// </summary>
    /// <returns>True when there was something worth keeping.</returns>
    public bool Learn(IEnumerable<float[]> look)
    {
        var worst = look.Where(v => Score(v) < LearnBelow && ScoreSetup(v) >= LearnFrom).OrderBy(Score).Take(3).ToList();
        if (worst.Count < 3) return false;
        Learned.AddRange(worst);
        if (Learned.Count > MaxLearned) Learned.RemoveRange(0, Learned.Count - MaxLearned);
        return true;
    }
    public const double LearnBelow = 0.60, LearnFrom = 0.40;
    const int MaxLearned = 24;
    // Average of the three closest samples, so that one odd sample can't decide alone.
    static double Best(List<float[]> set, float[] v) =>
        set.Select(t => Dot(t, v)).OrderDescending().Take(3).DefaultIfEmpty(-1).Average();

    public static double Dot(float[] a, float[] b)
    {
        double s = 0;
        for (int i = 0; i < a.Length; i++) s += a[i] * b[i];
        return s;
    }

    /// <summary>What several pictures of one face have in common.</summary>
    public static float[] Mean(IEnumerable<float[]> pictures)
    {
        float[]? sum = null;
        foreach (var v in pictures)
        {
            sum ??= new float[v.Length];
            for (int i = 0; i < v.Length; i++) sum[i] += v[i];
        }
        return Normalise(sum ?? []);
    }

    public static float[] Normalise(float[] v)
    {
        double n = Math.Sqrt(v.Sum(x => (double)x * x));
        return n < 1e-9 ? v : [.. v.Select(x => (float)(x / n))];
    }

    public byte[] ToBytes() => JsonSerializer.SerializeToUtf8Bytes(this);
    public static Templates? FromBytes(byte[] b) => JsonSerializer.Deserialize<Templates>(b);
}

/// <param name="Name">What Windows calls it, when the person picked it from the list.</param>
public sealed record CameraChoice(int Index, string Backend, string? Name = null);
