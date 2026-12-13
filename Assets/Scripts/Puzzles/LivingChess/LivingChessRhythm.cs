using System;

internal sealed class LivingChessRhythm
{
    public const int PassingPointsPerRound = 65;
    public const float DeliveryGrace = 1f;
    public const int DefaultRounds = 5, DefaultArrowCount = 5;
    public const float DefaultRoundSeconds = 3.8f, DefaultTimingWindow = .32f;

    public readonly string[] Patterns;
    public readonly float RoundSeconds, BeatSeconds, TimingWindow;

    public LivingChessRhythm(int seed, int difficulty, int baseRounds = DefaultRounds,
        int baseArrowCount = DefaultArrowCount, float baseRoundSeconds = DefaultRoundSeconds, float baseTimingWindow = DefaultTimingWindow)
        : this(seed, baseRounds + (difficulty + 1) / 2, baseArrowCount + difficulty,
            baseRoundSeconds - difficulty * .12f, baseTimingWindow - difficulty * .04f)
    {
    }

    public LivingChessRhythm(int seed, int rounds, int arrowCount, float roundSeconds, float timingWindow)
    {
        var random = new Random(seed);
        Patterns = new string[Math.Max(1, Math.Min(20, rounds))];
        int length = Math.Max(1, Math.Min(16, arrowCount));
        RoundSeconds = Math.Max(1.7f, Math.Min(30f, roundSeconds));
        BeatSeconds = RoundSeconds - .55f;
        TimingWindow = Math.Max(.04f, Math.Min(.5f, timingWindow));
        for (int round = 0; round < Patterns.Length; round++)
        {
            var keys = new char[length];
            for (int i = 0; i < keys.Length; i++) keys[i] = (char)('0' + random.Next(4));
            Patterns[round] = new string(keys);
        }
    }

    public static int Difficulty(char rival, int previousWins)
    {
        int rank;
        switch (char.ToLowerInvariant(rival))
        {
            case 'n':
            case 'b': rank = 2; break;
            case 'r': rank = 3; break;
            case 'q':
            case 'k': rank = 4; break;
            default: rank = 0; break;
        }
        return Math.Min(5, rank + previousWins / 2);
    }

    public int MillisecondsUntilBeat => (int)Math.Round(BeatSeconds * 1000);
    public int Score(int round, string input, int elapsedMs)
    {
        if (round < 0 || round >= Patterns.Length || input != Patterns[round] || elapsedMs < 0 || elapsedMs >= RoundSeconds * 1000)
            return 0;
        float error = Math.Abs(elapsedMs - MillisecondsUntilBeat) / 1000f;
        if (error <= TimingWindow * .25f) return 100;
        if (error <= TimingWindow * .60f) return 75;
        return error <= TimingWindow ? 35 : 0;
    }

    public static int TotalScore(int[] rounds)
    {
        int total = 0, perfectStreak = 0;
        foreach (int points in rounds)
        {
            perfectStreak = points == 100 ? perfectStreak + 1 : 0;
            total += points + Math.Max(0, perfectStreak - 1) * 10;
        }
        return total;
    }

    public static string Grade(int score) => score == 100 ? "PERFECT" : score == 75 ? "GREAT" : score == 35 ? "GOOD" : "MISS";
}
