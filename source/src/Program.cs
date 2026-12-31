using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Soundbar Alive!")]
[assembly: AssemblyProduct("Soundbar Alive!")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyInformationalVersion("1.0.0-beta.1")]

namespace SoundbarAlive
{
    static class Program
    {
        const string Name = @"Local\SoundbarAlive.";

        [STAThread]
        static int Main(string[] args)
        {
            string option = args.Length > 0 ? args[0].ToLowerInvariant() : "";
            if (option == "--startup-on") { Startup.Set(true); return Startup.IsOn ? 0 : 1; }
            if (option == "--startup-off") { Startup.Set(false); return 0; }

            bool first;
            using (var only = new Mutex(true, Name + "Running", out first))
            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, Name + "Show"))
            using (var stop = new EventWaitHandle(false, EventResetMode.AutoReset, Name + "Quit"))
            {
                if (option == "--quit") { if (!first) stop.Set(); return 0; }
                if (!first)
                {
                    show.Set();
                    Thread.Sleep(600);
                    if (!show.WaitOne(0)) return 0;   // the running copy opened its window
                    // Nobody answered: that copy is closing. Wait for it, then start normally.
                    try { if (!only.WaitOne(6000)) return 1; } catch (AbandonedMutexException) { }
                }
                stop.Reset();

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                string folder = Settings.DataFolder(Path.GetDirectoryName(Application.ExecutablePath),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Soundbar Alive"));
                Log.FilePath = Path.Combine(folder, "activity.log");
                Application.ThreadException += (o, e) => Log.Write("Window problem: " + e.Exception.Message);
                Log.Write("Started");
                Startup.RepairAfterMove();
                using (var form = new MainForm(Path.Combine(folder, "settings.txt"), show, stop))
                {
                    if (option != "--tray") form.Reveal();
                    Application.Run();
                }
                Log.Write("Closed");
                GC.KeepAlive(only);
                return 0;
            }
        }
    }
}
