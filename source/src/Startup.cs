// The "Start with Windows" switch: the current user's Run list, the same one Task Manager shows.
using System;
using Microsoft.Win32;

namespace SoundbarAlive
{
    static class Startup
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        const string ValueName = "Soundbar Alive";

        static string Command { get { return "\"" + System.Windows.Forms.Application.ExecutablePath + "\" --tray"; } }

        public static bool IsOn
        {
            get
            {
                using (RegistryKey run = Registry.CurrentUser.OpenSubKey(RunKey))
                    if (run == null || !string.Equals(run.GetValue(ValueName) as string, Command, StringComparison.OrdinalIgnoreCase)) return false;
                // Task Manager switches an entry off by making the first byte odd.
                using (RegistryKey approved = Registry.CurrentUser.OpenSubKey(ApprovedKey))
                {
                    var state = approved == null ? null : approved.GetValue(ValueName) as byte[];
                    return state == null || state.Length == 0 || (state[0] & 1) == 0;
                }
            }
        }

        /// <summary>If the app's folder was moved, point the existing entry at its new place. Never adds one.</summary>
        public static void RepairAfterMove()
        {
            try
            {
                using (RegistryKey run = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    string old = run == null ? null : run.GetValue(ValueName) as string;
                    if (old == null || old.Length < 2 || old[0] != '"' || old.IndexOf('"', 1) < 0) return;
                    if (System.IO.File.Exists(old.Substring(1, old.IndexOf('"', 1) - 1))) return;
                    run.SetValue(ValueName, Command); Log.Write("Start with Windows now points to this folder.");
                }
            }
            catch (Exception e) { Log.Write("Could not check Start with Windows: " + e.Message); }
        }

        public static void Set(bool on)
        {
            using (RegistryKey run = Registry.CurrentUser.CreateSubKey(RunKey))
                if (on) run.SetValue(ValueName, Command); else run.DeleteValue(ValueName, false);
            using (RegistryKey approved = Registry.CurrentUser.OpenSubKey(ApprovedKey, true))
                if (approved != null) approved.DeleteValue(ValueName, false);
        }
    }
}
