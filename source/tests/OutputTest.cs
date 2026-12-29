// Runs the real engine on a real output and records what Windows sends there (loopback). All signals used are inaudible.
// Usage: OutputTest.exe <part of output name> <steady|pulse>
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
namespace SoundbarAlive
{
    [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioCaptureClient
    {
        [PreserveSig] int GetBuffer(out IntPtr data, out uint frames, out uint flags, out ulong a, out ulong b);
        [PreserveSig] int ReleaseBuffer(uint frames);
        [PreserveSig] int GetNextPacketSize(out uint frames);
    }
    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IRawClient
    {
        [PreserveSig] int Initialize(int mode, uint flags, long dur, long per, IntPtr fmt, IntPtr session);
        [PreserveSig] int a(); [PreserveSig] int b(); [PreserveSig] int c(); [PreserveSig] int d();
        [PreserveSig] int GetMixFormat(out IntPtr f); [PreserveSig] int e();
        [PreserveSig] int Start(); [PreserveSig] int Stop(); [PreserveSig] int Reset(); [PreserveSig] int g(IntPtr h);
        [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object s);
    }
    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISessions { [PreserveSig] int a(); [PreserveSig] int b(); [PreserveSig] int GetSessionEnumerator(out ISessionList l); }
    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISessionList { [PreserveSig] int GetCount(out int n); [PreserveSig] int GetSession(int i, [MarshalAs(UnmanagedType.IUnknown)] out object s); }
    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISession2 { int a(); int b(); int c(); int d(); int e(); int f(); int g(); int h(); int i(); [PreserveSig] int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string s); int k(); [PreserveSig] int GetProcessId(out uint pid); }

    /// <summary>Measures every program's own level, so other people's sound is never mistaken for ours.</summary>
    sealed class Watcher
    {
        // The recorder is in this program too, and its session shows the whole mix, so it gets its own number.
        const uint Recorder = 0; const string EngineSession = "6f1f9d0e-5a0c-4c0e-9d1b-7a2f6b0c51e7";
        readonly Dictionary<uint, float> top = new Dictionary<uint, float>(); readonly Thread t; volatile bool stop;
        public Watcher(string id)
        {
            t = new Thread(delegate()
            {
                var m = CoreAudio.Activate<ISessions>(CoreAudio.OpenDevice(id));
                while (!stop)
                {
                    ISessionList l; int n; if (m.GetSessionEnumerator(out l) >= 0 && l.GetCount(out n) >= 0)
                        for (int i = 0; i < n; i++) { object s; if (l.GetSession(i, out s) < 0) continue; uint pid; float p; ((ISession2)s).GetProcessId(out pid); if (pid == Process.GetCurrentProcess().Id) { string name; ((ISession2)s).GetSessionIdentifier(out name); if (name.IndexOf(EngineSession, StringComparison.OrdinalIgnoreCase) < 0) pid = Recorder; } ((IAudioMeterInformation)s).GetPeakValue(out p); lock (top) { float was; top.TryGetValue(pid, out was); top[pid] = Math.Max(was, p); } CoreAudio.Release(s); }
                    CoreAudio.Release(l); Thread.Sleep(20);
                }
            }) { IsBackground = true }; t.SetApartmentState(ApartmentState.MTA); t.Start();
        }
        public void Reset() { lock (top) top.Clear(); }
        public float Mine { get { lock (top) { float v; top.TryGetValue((uint)Process.GetCurrentProcess().Id, out v); return v; } } }
        public float Mix { get { lock (top) { float v; top.TryGetValue(Recorder, out v); return v; } } }
        public bool OthersQuiet { get { lock (top) return top.Where(k => k.Key != Recorder && k.Key != Process.GetCurrentProcess().Id).All(k => k.Value < 1e-5); } }
        public string Others { get { lock (top) return string.Join(", ", top.Where(k => k.Key != Recorder && k.Key != Process.GetCurrentProcess().Id && k.Value > 1e-5).Select(k => { string n; try { n = Process.GetProcessById((int)k.Key).ProcessName; } catch { n = "pid " + k.Key; } return n + " " + (20 * Math.Log10(k.Value)).ToString("0") + " dB"; }).ToArray()); } }
        public void Stop() { stop = true; t.Join(500); }
    }
    sealed class Recorder
    {
        public int Channels, Rate; readonly IRawClient client; readonly IAudioCaptureClient cap;
        public Recorder(string id)
        {
            client = CoreAudio.Activate<IRawClient>(CoreAudio.OpenDevice(id)); IntPtr f; client.GetMixFormat(out f);
            Channels = Marshal.ReadInt16(f, 2); Rate = Marshal.ReadInt32(f, 4);
            int hr = client.Initialize(0, 0x20000, 20000000, 0, f, IntPtr.Zero); if (hr < 0) throw new COMException("loopback", hr);
            Guid g = typeof(IAudioCaptureClient).GUID; object o; client.GetService(ref g, out o); cap = (IAudioCaptureClient)o; client.Start();
        }
        public void Drain(List<float> into)
        {
            uint n; while (cap.GetNextPacketSize(out n) >= 0 && n > 0)
            {
                IntPtr p; uint fr, fl; ulong x, y; cap.GetBuffer(out p, out fr, out fl, out x, out y);
                var b = new float[fr * Channels]; if ((fl & 2) == 0) Marshal.Copy(p, b, 0, b.Length); cap.ReleaseBuffer(fr); if (into != null) into.AddRange(b);
            }
        }
        public float[][] Record(double sec)
        {
            Drain(null); var l = new List<float>(); var w = Stopwatch.StartNew(); while (w.Elapsed.TotalSeconds < sec) { Thread.Sleep(50); Drain(l); }
            return Enumerable.Range(0, Channels).Select(c => l.Where((v, i) => i % Channels == c).ToArray()).ToArray();
        }
    }
    static class OutputTest
    {
        static int bad;
        static void Ok(bool p, string w) { Console.WriteLine((p ? "pass " : "FAIL ") + w); if (!p) bad++; }
        static double Db(double v) { return v <= 0 ? -200 : 20 * Math.Log10(v); }
        static double ToneDb(float[] x, double hz, int rate)
        {
            double re = 0, im = 0, sum = 0; for (int i = 0; i < x.Length; i++) { double h = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / x.Length), a = 2 * Math.PI * hz * i / rate; re += x[i] * h * Math.Cos(a); im += x[i] * h * Math.Sin(a); sum += h; }
            return Db(2 * Math.Sqrt(re * re + im * im) / Math.Max(1, sum));
        }
        static string Peaks(float[][] r) { return string.Join(" ", r.Select(c => (c.Length == 0 ? -200 : Db(c.Max(v => Math.Abs(v)))).ToString("0")).ToArray()); }
        static int Main(string[] a)
        {
            OutputInfo o = CoreAudio.ListOutputs().First(x => x.Name.Contains(a[0])); var rec = new Recorder(o.Id);
            Console.WriteLine(o.Name + "  digital=" + o.IsDigital + "  " + rec.Channels + " ch " + rec.Rate + " Hz");
            float[][] before = rec.Record(1.5); bool quiet = before[0].Length == 0 || before[0].Max(v => Math.Abs(v)) < 1e-5;
            Console.WriteLine("other sound on this output before the test: " + (quiet ? "none" : "YES, levels " + Peaks(before)));
            var watch = new Watcher(o.Id); float loudest = 0;
            var s = new Settings { DeviceId = o.Id, DeviceName = o.Name };
            if (a[1] == "pulse") { s.Steady = false; s.EveryMinutes = 1; s.ForSeconds = 4; }
            var e = new Engine(s);
            if (a[1] == "steady")
            {
                Thread.Sleep(2000); watch.Reset(); float[][] r = rec.Record(4); quiet = watch.OthersQuiet; loudest = Math.Max(loudest, watch.Mine);
                if (!quiet) Console.WriteLine("NOTE: other programs were playing, so leftovers are not judged: " + watch.Others);
                Console.WriteLine("levels per channel dB: " + Peaks(r)); double t = ToneDb(r[0], 20, rec.Rate);
                Ok(Math.Abs(t + 26) < 1, "20 Hz tone arrives at " + t.ToString("0.0") + " dB (asked -26)");
                foreach (int h in new[] { 40, 60, 100, 1000 }) { double v = ToneDb(r[0], h, rec.Rate); Ok(!quiet || v < -80, h + " Hz leftover " + v.ToString("0") + " dB"); }
                Ok(e.Status.State == EngineState.Playing && e.Status.Peak > 0, "status " + e.Status.State + " peak " + e.Status.Peak.ToString("0.0000"));
                s.Frequency = 35; s.LevelDb = -40; e.Apply(s); Thread.Sleep(2500); r = rec.Record(3); t = ToneDb(r[0], 35, rec.Rate);
                Ok(Math.Abs(t + 40) < 1, "live change to 35 Hz -40 dB arrives at " + t.ToString("0.0")); 
                s.Kind = SignalKind.Fluctuate; s.Frequency = 50; e.Apply(s); Thread.Sleep(2500); watch.Reset(); r = rec.Record(2); quiet = watch.OthersQuiet; loudest = Math.Max(loudest, watch.Mine); double pk = Db(r[0].Max(v => Math.Abs(v)));
                Ok(!quiet || (pk > -95 && pk < -88), "tiny flicker arrives at " + pk.ToString("0.0") + " dB");
                s.Kind = SignalKind.Sine; s.Paused = true; e.Apply(s); Thread.Sleep(2500); watch.Reset(); r = rec.Record(1.5); quiet = watch.OthersQuiet; Ok(watch.Mine == 0, "this app sends nothing while paused");
                Ok(!quiet || r[0].Length == 0 || r[0].Max(v => Math.Abs(v)) == 0, "paused means silent, " + e.Status.State);
                s.Paused = false; s.RestWhenLocked = true; e.SetLocked(true); e.Apply(s); Thread.Sleep(1500); Ok(e.Status.State == EngineState.Resting, "locked: " + e.Status.State);
                e.SetLocked(false); Thread.Sleep(1500); Ok(e.Status.State == EngineState.Playing, "unlocked: " + e.Status.State);
                s.DeviceId = "gone"; s.DeviceName = "Unplugged bar"; e.Apply(s); Thread.Sleep(2000); Ok(e.Status.State == EngineState.NoOutput, "missing output: " + e.Status.State);
                s.DeviceName = o.Name; e.Apply(s); Thread.Sleep(2000); Ok(e.Status.State == EngineState.Playing, "found again by name: " + e.Status.State);
                s.LevelDb = -26; s.Frequency = 20; e.Apply(s); Thread.Sleep(1500);
                e.PlayTest(new TestSound { Kind = SignalKind.Sine, Frequency = 30, LevelDb = -34, Seconds = 5 }); Thread.Sleep(2600);
                watch.Reset(); r = rec.Record(2); loudest = Math.Max(loudest, watch.Mine); bool q2 = watch.OthersQuiet; t = ToneDb(r[0], 30, rec.Rate); double under = ToneDb(r[0], 20, rec.Rate);
                Ok(Math.Abs(t + 34) < 1 && (!q2 || under < -80), "test sound plays alone: 30 Hz at " + t.ToString("0.0") + ", normal signal " + under.ToString("0") + " dB, " + e.Status.State);
                Thread.Sleep(3500); Ok(e.Status.State == EngineState.Playing, "normal signal returns after the test: " + e.Status.State);
                e.PlayTest(new TestSound { Kind = SignalKind.Sine, Frequency = 20, LevelDb = -40, Seconds = 30 }); Thread.Sleep(2000); e.StopTest(); bool lost = false; for (int k = 0; k < 60; k++) { Thread.Sleep(50); if (e.Status.State == EngineState.NoOutput) lost = true; }
                Ok(!lost, "no false 'not connected' after a test");
                Ok(e.Status.State == EngineState.Playing, "Stop ends a test early: " + e.Status.State);
                Console.WriteLine("whole mix as the recorder saw it: " + Db(watch.Mix).ToString("0.0") + " dB"); Ok(loudest > 0.04 && loudest < 0.052, "loudest this app itself ever played: " + Db(loudest).ToString("0.0") + " dB (limit -26)");
                var p = Process.GetCurrentProcess(); p.Refresh(); TimeSpan c0 = p.TotalProcessorTime; var w = Stopwatch.StartNew(); Thread.Sleep(10000); p.Refresh();
                Console.WriteLine("processor use over 10 s: " + ((p.TotalProcessorTime - c0).TotalSeconds / w.Elapsed.TotalSeconds * 100).ToString("0.00") + "% of one core, memory " + p.WorkingSet64 / 1048576 + " MB");
            }
            else
            {
                var starts = new List<double>(); bool on = false; double onFor = 0; var w = Stopwatch.StartNew(); double last = 0;
                while (w.Elapsed.TotalSeconds < 68) { Thread.Sleep(100); bool now = e.Status.State == EngineState.Playing; double t = w.Elapsed.TotalSeconds; if (now && !on) starts.Add(t); if (now) onFor += t - last; last = t; on = now; }
                Console.WriteLine("signals started at " + string.Join(", ", starts.Select(x => x.ToString("0.0")).ToArray()) + " s, playing " + onFor.ToString("0.0") + " s in total");
                Ok(starts.Count == 2 && Math.Abs(starts[1] - starts[0] - 60) < 3, "one signal a minute"); Ok(onFor > 8 && onFor < 13, "each about 4 to 6 s");
                e.SignalNow(); Thread.Sleep(1500); Ok(e.Status.State == EngineState.Playing, "wake-up sends one at once");
            }
            watch.Stop();
            var q = Stopwatch.StartNew(); e.Dispose(); Ok(q.Elapsed.TotalSeconds < 3, "closes in " + q.Elapsed.TotalSeconds.ToString("0.0") + " s");
            Console.WriteLine(bad == 0 ? "ALL PASSED" : bad + " FAILED"); return bad;
        }
    }
}
