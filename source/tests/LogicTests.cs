// Checks that need no sound hardware: signal shape, settings file, output choice, ladder.
using System;
using System.Collections.Generic;
using System.Linq;
namespace SoundbarAlive
{
    static class LogicTests
    {
        static int bad, count;
        static void Ok(bool pass, string what) { count++; if (!pass) { bad++; Console.WriteLine("FAIL " + what); } }

        static float[] Render(SignalSource s, double sec, double db, double boost)
        {
            int n = (int)(48000 * sec); var all = new float[n * 2]; var chunk = new float[960];
            for (int at = 0; at < n; at += 480) { s.Fill(chunk, 480, db, boost); Array.Copy(chunk, 0, all, at * 2, Math.Min(960, (n - at) * 2)); }
            return all.Where((v, i) => i % 2 == 0).ToArray();
        }
        static double Jump(float[] x) { double m = Math.Abs(x[0]); for (int i = 1; i < x.Length; i++) m = Math.Max(m, Math.Abs(x[i] - x[i - 1])); return m; }

        static int Main()
        {
            foreach (double hz in new double[] { 10, 20, 40, 440 })
            {
                var s = new SignalSource(SignalKind.Sine, hz, 0.5);
                float[] a = Render(s, 3, -40, 1); s.BeginStop(); float[] b = Render(s, 1, -40, 1);
                double peak = a.Skip(48000).Max(v => Math.Abs(v));
                Ok(Math.Abs(peak - 0.01) < 0.0002, hz + " Hz peak " + peak);
                int cross = 0; for (int i = 48001; i < a.Length; i++) if (a[i - 1] < 0 && a[i] >= 0) cross++;
                Ok(Math.Abs(cross - 2 * hz) <= 1, hz + " Hz crossings " + cross);
                Ok(Jump(a.Concat(b).ToArray()) <= 0.01 * 2 * Math.PI * hz / 48000 * 1.1, hz + " Hz has a click");
                Ok(s.Finished && b.Skip(30000).All(v => v == 0), hz + " Hz ends silent");
            }
            var glide = new SignalSource(SignalKind.Sine, 20, 0.5); Render(glide, 1, -60, 1);
            Ok(Jump(Render(glide, 1, -20, 1)) < 0.001, "level change clicks");
            Ok(Render(new SignalSource(SignalKind.Sine, 20, 0.5), 2, -20, 4).Max() <= 0.401, "boost limit");
            Ok(Render(new SignalSource(SignalKind.Zero, 20, 0.5), 1, -20, 1).All(v => v == 0), "zero is silent");
            float[] fl = Render(new SignalSource(SignalKind.Fluctuate, 50, 0.5), 1, -20, 1);
            Ok(fl.All(v => Math.Abs(Math.Abs(v) - 1f / 32768) < 1e-9), "fluctuate is one step");
            Ok(Render(new SignalSource(SignalKind.White, 20, 0.5), 2, -60, 1).All(v => Math.Abs(v) <= 0.001001), "noise peak");

            Ok(SignalSource.SafeLevel(SignalKind.Sine, 440, -16) == -30 && SignalSource.SafeLevel(SignalKind.White, 20, -20) == -30 && SignalSource.SafeLevel(SignalKind.Sine, 20, -16) == -16 && SignalSource.SafeLevel(SignalKind.Sine, 440, -50) == -50, "loudness limit");
            var row = TestResult.FromLine(new TestResult { When = new DateTime(2026, 12, 25, 9, 5, 0), Kind = SignalKind.White, Frequency = 20, LevelDb = -50, Heard = true, Reacted = null }.ToLine());
            Ok(row != null && row.Kind == SignalKind.White && row.LevelDb == -50 && row.Heard == true && row.Reacted == null && row.When.Hour == 9, "test result round trip");
            Ok(TestResult.FromLine("junk") == null && TestResult.FromLine("") == null, "damaged result line is skipped");
            var set = new Settings { Target = TargetMode.Digital, DeviceName = "A = B (HDMI)", Kind = SignalKind.White, Frequency = 33.5, LevelDb = -26, Steady = false, EveryMinutes = 7, ForSeconds = 9, RestWhenLocked = true, KeepScreensOn = true, Paused = true };
            Ok(Settings.FromText(set.ToText()).ToText() == set.ToText(), "settings round trip");
            Ok(Settings.FromText("").ToText() == new Settings().ToText(), "empty file gives defaults");
            string file = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "soundbar-alive-test-" + System.Diagnostics.Process.GetCurrentProcess().Id + ".txt");
            var one = new Settings { DeviceName = "Bar", Frequency = 33 }; one.Save(file); var two = one.Clone(); two.Frequency = 44; two.Save(file);
            Ok(Settings.Load(file).Frequency == 44, "saved and loaded");
            System.IO.File.WriteAllText(file, new string((char)0, 50)); Settings back = Settings.Load(file);
            Ok(back.Frequency == 33 && back.DeviceName == "Bar", "damaged settings fall back to the last good copy");
            using (new System.IO.FileStream(file + ".bak", System.IO.FileMode.Create)) { } Ok(Settings.Load(file).Target == TargetMode.Default, "nothing usable: follow Windows");
            two.Save(file); var hold = new System.IO.FileStream(file, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.None);
            new System.Threading.Thread(delegate() { System.Threading.Thread.Sleep(700); hold.Dispose(); }).Start(); Ok(Settings.Load(file).Frequency == 44, "waits for a file that is in use");
            System.IO.File.Delete(file); System.IO.File.Delete(file + ".bak");
            string home = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sa-home-" + Guid.NewGuid().ToString("N")), spare = home + "-spare"; System.IO.Directory.CreateDirectory(home);
            Ok(Settings.DataFolder(home, spare) == home && !System.IO.Directory.Exists(spare) && System.IO.Directory.GetFiles(home).Length == 0, "settings stay next to the program");
            var me = new System.Security.AccessControl.FileSystemAccessRule(System.Security.Principal.WindowsIdentity.GetCurrent().User, System.Security.AccessControl.FileSystemRights.CreateFiles, System.Security.AccessControl.AccessControlType.Deny);
            var acl = System.IO.Directory.GetAccessControl(home); acl.AddAccessRule(me); System.IO.Directory.SetAccessControl(home, acl);
            Ok(Settings.DataFolder(home, spare) == spare && System.IO.Directory.Exists(spare), "a protected folder uses the spare one");
            acl.RemoveAccessRule(me); System.IO.Directory.SetAccessControl(home, acl); System.IO.Directory.Delete(home); System.IO.Directory.Delete(spare);
            Settings odd = Settings.FromText("Frequency=NaN\nLevelDb=999\nEveryMinutes=-5\nKind=77\nTarget=junk\nForSeconds=abc\nSteady=maybe");
            Ok(odd.Frequency == 20 && odd.LevelDb == -16 && odd.EveryMinutes == 1 && odd.Kind == SignalKind.Sine && odd.Target == TargetMode.Chosen && odd.ForSeconds == 6 && odd.Steady, "damaged file is safe");

            var list = new List<OutputInfo> { new OutputInfo { Id = "1", Name = "Bar", IsDigital = true }, new OutputInfo { Id = "2", Name = "USB", IsDefault = true }, new OutputInfo { Id = "3", Name = "TV", IsDigital = true } };
            Func<Settings, string> pick = s => string.Join(",", s.Select(list).Select(o => o.Id).ToArray());
            Ok(pick(new Settings { DeviceId = "3", DeviceName = "Bar" }) == "3", "id wins over name");
            Ok(pick(new Settings { DeviceId = "old", DeviceName = "Bar" }) == "1", "new id found by name");
            Ok(pick(new Settings { DeviceId = "old", DeviceName = "Gone" }) == "", "missing output picks nothing");
            Ok(pick(new Settings { Target = TargetMode.Digital }) == "1,3" && pick(new Settings { Target = TargetMode.Analog }) == "2" && pick(new Settings { Target = TargetMode.All }) == "1,2,3" && pick(new Settings { Target = TargetMode.Default }) == "2", "target groups");

            Settings step = new Settings { Steady = false }; int steps = 0; var seen = new HashSet<string>();
            while (step != null && steps++ < 50) { Ok(seen.Add(step.Describe()), "ladder repeats " + step.Describe()); step = Ladder.Next(step); }
            Ok(step == null && steps > 8, "ladder ends, steps " + steps);
            Settings custom = Ladder.Next(new Settings { Frequency = 440, LevelDb = -20 });
            Ok(custom != null && custom.Kind == SignalKind.White, "ladder from a custom tone");
            Console.WriteLine(bad == 0 ? "ALL " + count + " PASSED" : bad + " of " + count + " FAILED"); return bad;
        }
    }
}
