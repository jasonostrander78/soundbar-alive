// The order of settings to try when the soundbar still falls asleep, gentlest first.
// Based on what people report working: some soundbars ignore very deep tones, so the pitch climbs too.
namespace SoundbarAlive
{
    static class Ladder
    {
        static readonly double[,] tones = { { 20, -26 }, { 20, -20 }, { 35, -26 }, { 35, -20 }, { 35, -16 }, { 100, -40 }, { 100, -34 } };

        /// <summary>The next setting to try, or null when there is nothing stronger left on the list.</summary>
        public static Settings Next(Settings now)
        {
            Settings s = now.Clone();
            s.Paused = false;
            if (!s.Steady) { s.Steady = true; return s; }   // a constant sound is the biggest single improvement
            if (s.Kind == SignalKind.White) return null;
            if (s.Kind != SignalKind.Sine) { s.Kind = SignalKind.Sine; s.Frequency = 20; s.LevelDb = -26; return s; }
            for (int i = 0; i < tones.GetLength(0); i++)
                if (tones[i, 0] > now.Frequency || (tones[i, 0] == now.Frequency && tones[i, 1] > now.LevelDb))
                { s.Frequency = tones[i, 0]; s.LevelDb = (int)tones[i, 1]; return s; }
            s.Kind = SignalKind.White; s.LevelDb = -56;
            return s;
        }
    }
}
