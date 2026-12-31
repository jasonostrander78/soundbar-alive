// The user's choices, kept in a small text file next to the program.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace SoundbarAlive
{
    enum TargetMode { Chosen, Default, All, Digital, Analog }

    sealed class Settings
    {
        public const double MinHz = 1, MaxHz = 20000;
        public const int MinDb = -80, MaxDb = -16;

        public TargetMode Target = TargetMode.Chosen;
        public string DeviceId = "", DeviceName = "";
        public SignalKind Kind = SignalKind.Sine;
        public double Frequency = 20;
        public int LevelDb = -26;
        public bool Steady = true;
        public int EveryMinutes = 4, ForSeconds = 6;
        public bool RestWhenLocked, RestWhenScreensOff, KeepScreensOn, Paused;

        public Settings Clone() { return (Settings)MemberwiseClone(); }

        public string Describe()
        {
            double LevelDb = SignalSource.SafeLevel(Kind, Frequency, this.LevelDb);
            string what = Kind == SignalKind.Sine ? Frequency.ToString("0.#", CultureInfo.InvariantCulture) + " Hz tone at " + LevelDb + " dB"
                : Kind == SignalKind.White ? "white noise at " + LevelDb + " dB"
                : Kind == SignalKind.Fluctuate ? "tiny flicker, " + Frequency.ToString("0.#", CultureInfo.InvariantCulture) + " Hz" : "silent stream";
            return what + (Steady ? ", all the time" : ", " + ForSeconds + " s every " + EveryMinutes + " min");
        }

        public string ToText()
        {
            var c = CultureInfo.InvariantCulture;
            return string.Join("\r\n", new[] {
                "Target=" + Target, "DeviceId=" + DeviceId, "DeviceName=" + DeviceName, "Kind=" + Kind,
                "Frequency=" + Frequency.ToString(c), "LevelDb=" + LevelDb.ToString(c), "Steady=" + Steady,
                "EveryMinutes=" + EveryMinutes.ToString(c), "ForSeconds=" + ForSeconds.ToString(c),
                "RestWhenLocked=" + RestWhenLocked, "RestWhenScreensOff=" + RestWhenScreensOff,
                "KeepScreensOn=" + KeepScreensOn, "Paused=" + Paused, "" });
        }

        /// <summary>Unknown, missing or out-of-range values fall back to safe ones instead of failing.</summary>
        public static Settings FromText(string text)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string line in (text ?? "").Split('\n'))
            {
                int eq = line.IndexOf('=');
                if (eq > 0) map[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
            }
            var s = new Settings();
            s.Target = Pick(map, "Target", s.Target);
            s.Kind = Pick(map, "Kind", s.Kind);
            s.DeviceId = Text(map, "DeviceId"); s.DeviceName = Text(map, "DeviceName");
            s.Frequency = Number(map, "Frequency", s.Frequency, MinHz, MaxHz);
            s.LevelDb = (int)Number(map, "LevelDb", s.LevelDb, MinDb, MaxDb);
            s.EveryMinutes = (int)Number(map, "EveryMinutes", s.EveryMinutes, 1, 60);
            s.ForSeconds = (int)Number(map, "ForSeconds", s.ForSeconds, 2, 30);
            s.Steady = Flag(map, "Steady", s.Steady);
            s.RestWhenLocked = Flag(map, "RestWhenLocked", false);
            s.RestWhenScreensOff = Flag(map, "RestWhenScreensOff", false);
            s.KeepScreensOn = Flag(map, "KeepScreensOn", false);
            s.Paused = Flag(map, "Paused", false);
            return s;
        }

        static string Text(Dictionary<string, string> m, string k) { string v; return m.TryGetValue(k, out v) ? v : ""; }
        static bool Flag(Dictionary<string, string> m, string k, bool d) { bool b; return bool.TryParse(Text(m, k), out b) ? b : d; }
        static T Pick<T>(Dictionary<string, string> m, string k, T d) where T : struct
        {
            T v; return Enum.TryParse(Text(m, k), true, out v) && Enum.IsDefined(typeof(T), v) ? v : d;
        }
        static double Number(Dictionary<string, string> m, string k, double d, double min, double max)
        {
            double v;
            if (!double.TryParse(Text(m, k), NumberStyles.Float, CultureInfo.InvariantCulture, out v) || double.IsNaN(v)) return d;
            return Math.Max(min, Math.Min(max, v));
        }

        /// <summary>
        /// Settings live next to the program. If Windows doesn't allow that there (Program Files, for example),
        /// they go to the fallback folder, so choices are never lost.
        /// </summary>
        public static string DataFolder(string programFolder, string fallback)
        {
            string probe = Path.Combine(programFolder, "write-test-" + Guid.NewGuid().ToString("N") + ".tmp");
            try { using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 16, FileOptions.DeleteOnClose)) { } return programFolder; }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            Directory.CreateDirectory(fallback);
            return fallback;
        }

        public static Settings Load(string path)
        {
            string text = ReadPatiently(path);
            if (text == null || text.IndexOf("Target=", StringComparison.Ordinal) < 0)
            {
                Log.Write("The settings file could not be used, so the last good copy was loaded.");
                text = ReadPatiently(path + ".bak");
            }
            Settings s = FromText(text);
            // Without a named output nothing would ever play, so follow Windows instead.
            if (s.Target == TargetMode.Chosen && s.DeviceId == "" && s.DeviceName == "") s.Target = TargetMode.Default;
            return s;
        }

        /// <summary>Another program may be holding the file for a moment, for example a backup at sign-in.</summary>
        static string ReadPatiently(string path)
        {
            for (int tries = 0; File.Exists(path); tries++)
            {
                try { return File.ReadAllText(path); }
                catch (IOException) { if (tries >= 8) return null; System.Threading.Thread.Sleep(250); }
                catch (UnauthorizedAccessException) { return null; }
            }
            return null;
        }

        public void Save(string path)
        {
            string temp = path + ".new";
            byte[] bytes = System.Text.Encoding.UTF8.GetBytes(ToText());
            using (var f = new FileStream(temp, FileMode.Create)) { f.Write(bytes, 0, bytes.Length); f.Flush(true); }
            if (File.Exists(path)) File.Replace(temp, path, path + ".bak"); else File.Move(temp, path);
        }

        /// <summary>Which of the connected outputs should be kept awake.</summary>
        public List<OutputInfo> Select(List<OutputInfo> outputs)
        {
            switch (Target)
            {
                case TargetMode.All: return outputs.ToList();
                case TargetMode.Digital: return outputs.Where(o => o.IsDigital).ToList();
                case TargetMode.Analog: return outputs.Where(o => !o.IsDigital).ToList();
                case TargetMode.Default: return outputs.Where(o => o.IsDefault).ToList();
            }
            OutputInfo match = outputs.FirstOrDefault(o => o.Id == DeviceId);
            // Windows gives an HDMI output a new id when it moves to another port, so fall back to its name.
            if (match == null && DeviceName != "") match = outputs.FirstOrDefault(o => o.Name == DeviceName);
            return match == null ? new List<OutputInfo>() : new List<OutputInfo> { match };
        }
    }
}
