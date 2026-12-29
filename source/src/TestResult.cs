using System;
using System.Globalization;

namespace SoundbarAlive
{
    /// <summary>One tried sound and what the user noticed. Null means not answered.</summary>
    sealed class TestResult
    {
        public DateTime When; public SignalKind Kind; public double Frequency, LevelDb; public bool? Heard, Reacted;

        public string Sound { get { return Kind == SignalKind.White ? "White noise" : Kind == SignalKind.Fluctuate ? "Tiny flicker " + Frequency + " Hz" : Frequency + " Hz tone"; } }

        public string ToLine()
        {
            var c = CultureInfo.InvariantCulture;
            return string.Join("\t", new[] { When.ToString("yyyy-MM-dd HH:mm", c), Kind.ToString(), Frequency.ToString(c), LevelDb.ToString(c), Say(Heard), Say(Reacted) });
        }

        public static string Say(bool? v) { return v == null ? "?" : v.Value ? "yes" : "no"; }
        static bool? Read(string t) { return t == "yes" ? true : t == "no" ? false : (bool?)null; }

        public static TestResult FromLine(string line)
        {
            string[] p = (line ?? "").TrimEnd('\r', '\n').Split('\t'); var c = CultureInfo.InvariantCulture;
            var r = new TestResult();
            if (p.Length != 6 || !DateTime.TryParseExact(p[0], "yyyy-MM-dd HH:mm", c, DateTimeStyles.None, out r.When) || !Enum.TryParse(p[1], out r.Kind)
                || !double.TryParse(p[2], NumberStyles.Float, c, out r.Frequency) || !double.TryParse(p[3], NumberStyles.Float, c, out r.LevelDb)) return null;
            if (!Enum.IsDefined(typeof(SignalKind), r.Kind) || !(r.Frequency >= Settings.MinHz && r.Frequency <= Settings.MaxHz) || !(r.LevelDb >= Settings.MinDb && r.LevelDb <= Settings.MaxDb)) return null;
            r.Heard = Read(p[4]); r.Reacted = Read(p[5]);
            return r;
        }
    }
}
