// Plays the quiet sound on its own thread and survives outputs coming and going.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace SoundbarAlive
{
    enum EngineState { Playing, WaitingForNext, NoOutput, Muted, Resting, Paused, Problem, Testing, TooQuiet }

    sealed class Status
    {
        public EngineState State = EngineState.NoOutput;
        public string Names = "", Error = "", TestError = "";
        public DateTime LastSignal = DateTime.MinValue, NextSignal = DateTime.MinValue;
        public bool TestMuted;
        public float Peak;   // loudest level Windows measured on the output in the last moments
    }

    static class Log
    {
        public static string FilePath = null;
        static readonly object gate = new object();
        public static void Write(string text)
        {
            if (FilePath == null) return;
            lock (gate)
            {
                try
                {
                    var f = new FileInfo(FilePath);
                    if (f.Exists && f.Length > 200000)
                    {
                        string[] lines = File.ReadAllLines(FilePath);
                        File.WriteAllLines(FilePath, lines.Skip(lines.Length / 2).ToArray());
                    }
                    File.AppendAllText(FilePath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  " + text + "\r\n");
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    /// <summary>One open sound stream on one output.</summary>
    sealed class Player : IDisposable
    {
        const uint ConvertFormat = 0x80000000, GoodResampler = 0x08000000;
        static Guid session = new Guid("6f1f9d0e-5a0c-4c0e-9d1b-7a2f6b0c51e7");

        public readonly string Id, Name;
        public readonly SignalKind Kind;
        public readonly double Frequency;
        public double LevelDb;
        public DateTime StopAt = DateTime.MaxValue;
        public bool Muted { get; private set; }
        public float Peak { get; private set; }

        readonly SignalSource source;
        IMMDevice device; IAudioClient client; IAudioRenderClient render;
        IAudioEndpointVolume volume; IAudioMeterInformation meter; ISimpleAudioVolume own;
        uint bufferFrames; float[] samples;
        double boost = 1; DateTime nextVolumeCheck, lastProgress, finishedAt; bool drained;
        public float VolumeDb { get; private set; }

        public Player(OutputInfo output, SignalKind kind, double frequency, double fadeSeconds, double levelDb)
        {
            Id = output.Id; Name = output.Name; Kind = kind; Frequency = frequency; LevelDb = levelDb;
            source = new SignalSource(kind, frequency, fadeSeconds);
            try { Open(levelDb); } catch { Dispose(); throw; }
        }

        static void Check(int hr, string what) { if (hr < 0) throw new COMException(what, hr); }

        void Open(double levelDb)
        {
            device = CoreAudio.OpenDevice(Id);
            client = CoreAudio.Activate<IAudioClient>(device);
            volume = CoreAudio.Activate<IAudioEndpointVolume>(device);
            meter = CoreAudio.Activate<IAudioMeterInformation>(device);
            // Always hand Windows plain stereo. It places that on front left and right of any layout, Atmos included.
            var f = new WaveFormatEx { FormatTag = 3, Channels = 2, SamplesPerSec = SignalSource.SampleRate, BitsPerSample = 32, BlockAlign = 8, AvgBytesPerSec = SignalSource.SampleRate * 8 };
            Check(client.Initialize(0, ConvertFormat | GoodResampler, 10000000, 0, ref f, ref session), "Windows would not open this output");
            Check(client.GetBufferSize(out bufferFrames), "No sound buffer");
            samples = new float[bufferFrames * 2];
            Guid iid = typeof(IAudioRenderClient).GUID; object o;
            Check(client.GetService(ref iid, out o), "No sound writer");
            render = (IAudioRenderClient)o;
            // Someone may have turned this app down in the volume mixer, which Windows remembers.
            iid = typeof(ISimpleAudioVolume).GUID;
            if (client.GetService(ref iid, out o) >= 0)
            {
                Guid none = Guid.Empty; own = (ISimpleAudioVolume)o;
                own.SetMasterVolume(1, ref none); own.SetMute(0, ref none);
            }
            lastProgress = DateTime.UtcNow;
            Pump(levelDb);
            Check(client.Start(), "Windows would not start the sound");
        }

        public bool Stopping { get; private set; }
        public void BeginStop() { Stopping = true; source.BeginStop(); }
        /// <summary>True once the fade-out has been played to the end.</summary>
        public bool Done { get { return drained; } }

        public void Pump(double levelDb)
        {
            DateTime now = DateTime.UtcNow;
            if (now >= StopAt) BeginStop();
            if (now >= nextVolumeCheck || nextVolumeCheck > now.AddSeconds(5)) CheckVolume(now);
            uint padding; Check(client.GetCurrentPadding(out padding), "The sound output went away");
            uint free = bufferFrames - padding;
            if (source.Finished)
            {
                // The buffer holds one second, so three is plenty. An output that stalls here must not block the next sound.
                if (finishedAt == DateTime.MinValue) finishedAt = now;
                drained = padding == 0 || Math.Abs((now - finishedAt).TotalSeconds) > 3;
                return;
            }
            if (free > 0) lastProgress = now;
            else if ((now - lastProgress).TotalSeconds > 3) throw new COMException("The sound output stopped responding", unchecked((int)0x88890004));
            float peak; if (meter.GetPeakValue(out peak) >= 0) Peak = Math.Max(peak, Peak * 0.8f);
            if (free == 0) return;
            bool easyToHear = Kind == SignalKind.White || (Kind == SignalKind.Sine && Frequency > 100);
            source.Fill(samples, (int)free, SignalSource.SafeLevel(Kind, Frequency, levelDb), easyToHear ? 1 : boost);
            IntPtr data; Check(render.GetBuffer(free, out data), "The sound output went away");
            Marshal.Copy(samples, 0, data, (int)free * 2);
            Check(render.ReleaseBuffer(free, 0), "The sound output went away");
        }

        void CheckVolume(DateTime now)
        {
            nextVolumeCheck = now.AddSeconds(1);
            float db, level; int mute, ownMute = 0;
            // Make up for a low Windows volume, but never by more than 12 dB.
            if (volume.GetMasterVolumeLevel(out db) >= 0) { VolumeDb = db; boost = Math.Max(1, Math.Min(4, SignalSource.ToLinear(-db))); }
            // Silent if the output is muted, or if this app alone was muted in the volume mixer.
            bool ownSilent = own != null && ((own.GetMute(out ownMute) >= 0 && ownMute != 0) || (own.GetMasterVolume(out level) >= 0 && level < 0.05f));
            if (volume.GetMute(out mute) >= 0) Muted = mute != 0 || ownSilent;
        }

        public void Dispose()
        {
            if (client != null) client.Stop();
            foreach (object o in new object[] { render, own, meter, volume, client, device }) CoreAudio.Release(o);
            render = null; own = null; meter = null; volume = null; client = null; device = null;
        }
    }

    sealed class TestSound
    {
        public SignalKind Kind = SignalKind.Sine; public double Frequency = 20, LevelDb = -40; public int Seconds = 5;
    }

    sealed class Engine : IDisposable
    {
        readonly Thread thread;
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly List<Player> players = new List<Player>(), tests = new List<Player>();
        readonly Dictionary<string, DateTime> due = new Dictionary<string, DateTime>(), retry = new Dictionary<string, DateTime>();
        List<OutputInfo> outputs = new List<OutputInfo>();
        readonly Dictionary<string, string> problems = new Dictionary<string, string>();
        readonly Dictionary<string, KeyValuePair<bool, float>> volumes = new Dictionary<string, KeyValuePair<bool, float>>();
        DateTime nextLook; string lastSummary = ""; volatile string testError = ""; volatile int heartbeat = Environment.TickCount;
        DateTime lastSignal = DateTime.MinValue;
        volatile Settings settings; volatile Status status = new Status();
        volatile bool quit, locked, screensOff, kick, stopTest;
        volatile TestSound test;

        public Engine(Settings s)
        {
            settings = s.Clone();
            thread = new Thread(Run) { IsBackground = true, Name = "Keep awake sound" };
            thread.SetApartmentState(ApartmentState.MTA);
            thread.Start();
        }

        public Status Status { get { return status; } }
        /// <summary>False when Windows' sound system has left the sound thread hanging.</summary>
        public bool Responding { get { return unchecked(Environment.TickCount - heartbeat) < 15000; } }
        public void Apply(Settings s) { settings = s.Clone(); wake.Set(); }
        public void SetLocked(bool value) { locked = value; wake.Set(); }
        public void SetScreensOff(bool value) { screensOff = value; if (!value) kick = true; wake.Set(); }
        /// <summary>Send a signal right away, for example after the PC wakes up.</summary>
        public void SignalNow() { kick = true; wake.Set(); }
        /// <summary>Play one test sound on its own. The normal signal steps aside until it is over.</summary>
        public void PlayTest(TestSound t) { stopTest = false; testError = ""; test = t; wake.Set(); }
        public void StopTest() { stopTest = true; wake.Set(); }

        void Run()
        {
            while (!quit)
            {
                try { Tick(); }
                catch (Exception e)
                {
                    nextLook = DateTime.UtcNow.AddSeconds(3); Report("Problem: " + e.Message);
                    status = new Status { State = EngineState.Problem, Error = e.Message, LastSignal = lastSignal, TestError = testError };
                }
                heartbeat = Environment.TickCount;
                // The sound buffer holds a full second, so a steady sound only needs topping up now and then.
                bool brisk = tests.Count > 0 || test != null || players.Any(p => p.Stopping || p.StopAt != DateTime.MaxValue);
                wake.WaitOne(brisk ? 100 : players.Count > 0 ? 400 : 1000);
            }
            foreach (Player p in players.Concat(tests)) p.BeginStop();
            DateTime limit = DateTime.UtcNow.AddSeconds(2);
            while (players.Count + tests.Count > 0 && DateTime.UtcNow < limit) { PumpAll(settings, DateTime.UtcNow); Thread.Sleep(50); }
            foreach (Player p in players.Concat(tests)) p.Dispose();
        }

        void Report(string summary) { if (summary != lastSummary) { lastSummary = summary; Log.Write(summary); } }

        void Tick()
        {
            Settings s = settings; DateTime now = DateTime.UtcNow;
            if (kick) { kick = false; due.Clear(); retry.Clear(); nextLook = now; }
            if (now >= nextLook || nextLook > now.AddSeconds(10))
            {
                outputs = CoreAudio.ListOutputs(); nextLook = now.AddSeconds(players.Count > 0 ? 5 : 2);
                // An output that vanished gets a signal as soon as it returns.
                foreach (string id in due.Keys.Where(k => outputs.All(o => o.Id != k)).ToList()) { due.Remove(id); retry.Remove(id); }
                foreach (string id in problems.Keys.Where(k => outputs.All(o => o.Id != k)).ToList()) problems.Remove(id);
                volumes.Clear();
                foreach (OutputInfo o in s.Select(outputs))
                    try { bool m; float db; CoreAudio.ReadVolume(o.Id, out m, out db); volumes[o.Id] = new KeyValuePair<bool, float>(m, db); }
                    catch (Exception) { }   // opening the output reports the real problem
            }
            bool resting = (s.RestWhenLocked && locked) || (s.RestWhenScreensOff && screensOff);
            List<OutputInfo> chosen = s.Select(outputs);
            if (stopTest) { stopTest = false; test = null; foreach (Player p in tests) p.BeginStop(); }
            bool testing = test != null || tests.Count > 0;
            List<OutputInfo> wanted = s.Paused || resting || testing ? new List<OutputInfo>() : chosen;

            foreach (Player p in players)
                if (wanted.All(o => o.Id != p.Id) || p.Kind != s.Kind || p.Frequency != s.Frequency || (p.StopAt == DateTime.MaxValue) != s.Steady) p.BeginStop();

            foreach (OutputInfo o in wanted)
            {
                if (players.Any(p => p.Id == o.Id)) continue;
                DateTime t;
                if (retry.TryGetValue(o.Id, out t) && now < t && t < now.AddSeconds(10)) continue;
                if (!s.Steady && due.TryGetValue(o.Id, out t) && now < t && t <= now.AddMinutes(s.EveryMinutes)) continue;
                try
                {
                    var p = new Player(o, s.Kind, s.Frequency, 0.5, s.LevelDb);
                    if (!s.Steady) p.StopAt = now.AddSeconds(s.ForSeconds);
                    players.Add(p); retry.Remove(o.Id); problems.Remove(o.Id);
                    due[o.Id] = now.AddMinutes(s.EveryMinutes);
                }
                catch (Exception e) { Fail(o.Id, o.Name, e, now); }
            }

            TestSound t2 = test;
            if (t2 != null && players.Count == 0)
            {
                test = null; if (chosen.Count == 0) testError = "The chosen output is not connected.";
                foreach (Player old in tests) old.Dispose();
                tests.Clear();
                foreach (OutputInfo o in chosen)
                    try { tests.Add(new Player(o, t2.Kind, t2.Frequency, 0.3, t2.LevelDb) { StopAt = now.AddSeconds(t2.Seconds) }); }
                    catch (Exception e) { Fail(o.Id, o.Name, e, now); testError = e.Message; }
                if (tests.Count > 0) Log.Write("Test sound: " + t2.Kind + " " + t2.Frequency.ToString(CultureInfo.InvariantCulture) + " Hz at " + SignalSource.SafeLevel(t2.Kind, t2.Frequency, t2.LevelDb) + " dB");
            }
            PumpAll(s, now);
            bool wasTesting = testing;
            testing = test != null || tests.Count > 0;
            if (wasTesting && !testing) wake.Set();   // bring the normal signal back straight away
            Publish(s, resting, testing, chosen, wanted, now);
        }

        void Fail(string id, string name, Exception e, DateTime now)
        {
            problems[id] = name + ": " + e.Message + " (0x" + Marshal.GetHRForException(e).ToString("X8") + ")";
            retry[id] = now.AddSeconds(3); due.Remove(id); nextLook = now.AddSeconds(1);
        }

        void PumpAll(Settings s, DateTime now)
        {
            foreach (List<Player> list in new[] { players, tests })
                foreach (Player p in list.ToList())
                {
                    bool remove;
                    try { p.Pump(list == tests ? p.LevelDb : s.LevelDb); remove = p.Done; }
                    catch (Exception e) { Fail(p.Id, p.Name, e, now); if (list == tests) testError = e.Message; remove = true; }
                    if (remove) { list.Remove(p); p.Dispose(); }
                }
        }

        static string Join(List<OutputInfo> list) { return string.Join(", ", list.Select(o => o.Name).ToArray()); }

        void Publish(Settings s, bool resting, bool testing, List<OutputInfo> chosen, List<OutputInfo> wanted, DateTime now)
        {
            if (players.Count > 0) lastSignal = now;
            var st = new Status { LastSignal = lastSignal, TestError = testError };
            // Look at every output on its own: one that works must not hide another that doesn't.
            List<OutputInfo> failed = wanted.Where(o => problems.ContainsKey(o.Id) && players.All(p => p.Id != o.Id)).ToList();
            List<OutputInfo> muted = new List<OutputInfo>(), quiet = new List<OutputInfo>();
            foreach (OutputInfo o in wanted)
            {
                Player p = players.FirstOrDefault(x => x.Id == o.Id); KeyValuePair<bool, float> v; volumes.TryGetValue(o.Id, out v);
                if (p != null ? p.Muted : v.Key) muted.Add(o);
                else if ((p != null ? p.VolumeDb : v.Value) < (s.Kind == SignalKind.Fluctuate ? -18 : -24)) quiet.Add(o);
            }
            st.Error = string.Join("; ", failed.Select(o => problems[o.Id]).ToArray());
            st.Names = Join(chosen);
            if (players.Count + tests.Count > 0) st.Peak = players.Concat(tests).Max(p => p.Peak);
            st.TestMuted = tests.Count > 0 && tests.All(p => p.Muted);
            DateTime[] next = wanted.Where(o => due.ContainsKey(o.Id)).Select(o => due[o.Id]).ToArray();
            if (next.Length > 0) st.NextSignal = next.Min();
            st.State = testing ? EngineState.Testing : s.Paused ? EngineState.Paused : resting ? EngineState.Resting
                : chosen.Count == 0 ? EngineState.NoOutput
                : failed.Count > 0 ? EngineState.Problem
                : muted.Count > 0 ? EngineState.Muted
                : quiet.Count > 0 && s.Kind != SignalKind.Zero ? EngineState.TooQuiet
                : players.Count > 0 ? EngineState.Playing : EngineState.WaitingForNext;
            if (st.State == EngineState.Muted) st.Names = Join(muted); else if (st.State == EngineState.TooQuiet) st.Names = Join(quiet);
            status = st;
            if (testing) return;
            string label = st.State == EngineState.WaitingForNext ? "Playing" : st.State.ToString();
            Report(label + (st.Names == "" ? "" : " | " + st.Names) + " | " + s.Describe() + (st.State == EngineState.Problem ? " | " + st.Error : ""));
        }

        public void Dispose() { quit = true; wake.Set(); thread.Join(4000); }
    }
}
