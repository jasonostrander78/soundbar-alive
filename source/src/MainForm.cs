using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SoundbarAlive
{
    sealed class MainForm : Form
    {
        sealed class Choice
        {
            public string Text; public object Value;
            public override string ToString() { return Text; }
        }

        [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
        [DllImport("user32.dll")] static extern IntPtr RegisterPowerSettingNotification(IntPtr window, ref Guid setting, int flags);
        [DllImport("user32.dll")] static extern bool UnregisterPowerSettingNotification(IntPtr handle);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);

        readonly string settingsPath;
        readonly Settings settings;
        readonly Engine engine;
        RegisteredWaitHandle showWait, quitWait;
        readonly NotifyIcon tray = new NotifyIcon();
        readonly ToolStripMenuItem pauseItem = new ToolStripMenuItem("Pause");
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 500 };
        readonly Dictionary<Color, Icon> icons = new Dictionary<Color, Icon>();
        readonly ToolTip tips = new ToolTip { AutoPopDelay = 20000 };
        IntPtr displayNotice;
        bool loading = true, quitting, locked;
        TestPage tester; TabControl pages;

        readonly Panel banner = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) };
        readonly Label headline = new Label { AutoSize = false, Dock = DockStyle.Top, ForeColor = Color.White, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
        readonly Label detail = new Label { AutoSize = false, Dock = DockStyle.Fill, ForeColor = Color.White, TextAlign = ContentAlignment.TopLeft };
        readonly ComboBox output = Drop(), kind = Drop(), timing = Drop();
        readonly NumericUpDown hertz = new NumericUpDown { DecimalPlaces = 0, Minimum = (decimal)Settings.MinHz, Maximum = (decimal)Settings.MaxHz, Width = 90 };
        readonly FlowLayoutPanel presets = Row();
        readonly TrackBar level = new TrackBar { Minimum = Settings.MinDb / 2, Maximum = Settings.MaxDb / 2, TickFrequency = 5, LargeChange = 3, Width = 250 };
        readonly Label levelText = Note(), hint = Note(), tryNote = Note();
        readonly NumericUpDown minutes = new NumericUpDown { Minimum = 1, Maximum = 60, Width = 60 }, seconds = new NumericUpDown { Minimum = 2, Maximum = 30, Width = 60 };
        readonly FlowLayoutPanel timingRow = Row();
        readonly CheckBox startup = Tick("Start with Windows"), keepScreens = Tick("Keep my screens on too"),
            restLocked = Tick("Rest while the PC is locked"), restScreens = Tick("Rest while the screens are off");
        readonly Button pause = Push("Pause"), asleep = Push("It fell asleep: try the next setting"), log = Push("Activity log"), help = Push("Help");

        static ComboBox Drop() { return new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 400 }; }
        static Label Note() { return new Label { AutoSize = true, MaximumSize = new Size(400, 0), ForeColor = Color.FromArgb(90, 90, 90), Margin = new Padding(3, 3, 3, 8) }; }
        static CheckBox Tick(string t) { return new CheckBox { Text = t, AutoSize = true, Margin = new Padding(3, 3, 3, 3) }; }
        static Button Push(string t) { return new Button { Text = t, AutoSize = true, Padding = new Padding(8, 3, 8, 3), Margin = new Padding(3, 3, 8, 3) }; }
        static FlowLayoutPanel Row() { return new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(0) }; }

        public MainForm(string path, EventWaitHandle show, EventWaitHandle stop)
        {
            settingsPath = path;
            bool firstRun = !File.Exists(path);
            settings = firstRun ? new Settings() : Settings.Load(path);
            if (firstRun)
            {
                // Keep the output in use today awake, even if you switch to a headset later.
                OutputInfo now = null;
                try { now = CoreAudio.ListOutputs().FirstOrDefault(o => o.IsDefault); } catch (COMException) { }
                if (now == null) settings.Target = TargetMode.Default;
                else { settings.DeviceId = now.Id; settings.DeviceName = now.Name; }
            }
            BuildWindow();
            engine = new Engine(settings);
            ShowSettings();
            BuildTray();
            SystemEvents.PowerModeChanged += OnPower;
            SystemEvents.SessionSwitch += OnSession;
            timer.Tick += delegate { OnTimer(); };
            timer.Start();
            if (firstRun) Save();
            ApplyScreens(); OnTimer();
            IntPtr make = Handle;   // the window must exist to hear Windows' messages, even in the tray
            showWait = ThreadPool.RegisterWaitForSingleObject(show, delegate { BeginInvoke((Action)Reveal); }, null, -1, false);
            quitWait = ThreadPool.RegisterWaitForSingleObject(stop, delegate { BeginInvoke((Action)Quit); }, null, -1, true);
        }

        void BuildWindow()
        {
            Font = new Font("Segoe UI", 9.75f);
            AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
            Text = "Soundbar Alive!"; BackColor = Color.White;
            FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;

            headline.Font = new Font("Segoe UI Semibold", 14f); headline.Height = 32;
            banner.Padding = new Padding(16, 10, 16, 8); banner.Height = 100; banner.MinimumSize = new Size(0, 100);
            banner.Controls.Add(detail); banner.Controls.Add(headline);

            foreach (int f in new[] { 10, 20, 30, 40, 60 })
            {
                int value = f; Button b = Push(f + " Hz");
                b.Padding = new Padding(2); b.Margin = new Padding(4, 1, 0, 1);
                b.Click += delegate { hertz.Value = value; };
                presets.Controls.Add(b);
            }
            presets.Controls.Add(hertz); presets.Controls.SetChildIndex(hertz, 0);
            timingRow.Controls.AddRange(new Control[] { seconds, Inline("seconds, every"), minutes, Inline("minutes") });
            var levelRow = Row(); levelRow.Controls.Add(level); levelRow.Controls.Add(levelText); levelText.Margin = new Padding(3, 8, 3, 3);
            var buttons = Row(); buttons.Controls.Add(pause); buttons.Controls.Add(help); buttons.Controls.Add(log);
            var ticks = Row(); ticks.FlowDirection = FlowDirection.TopDown;
            ticks.Controls.AddRange(new Control[] { startup, keepScreens, restLocked, restScreens });

            var grid = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, Padding = new Padding(14, 10, 14, 12) };
            Add(grid, "Keep awake", output); Add(grid, "Sound", kind); Add(grid, "Frequency", presets); Add(grid, "Strength", levelRow);
            Add(grid, "", hint); Add(grid, "When", timing); Add(grid, "", timingRow); Add(grid, "Still sleeping?", asleep); Add(grid, "", tryNote);
            Add(grid, "Options", ticks); Add(grid, "", buttons);

            var page = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Location = new Point(0, 0) };
            var tabs = new TabControl { Margin = new Padding(8) };
            var main = new TabPage("Keep awake") { BackColor = Color.White }; main.Controls.Add(grid);
            tester = new TestPage(settings, () => engine, UseTested);
            var second = new TabPage("Test sounds") { BackColor = Color.White }; second.Controls.Add(tester);
            tabs.TabPages.Add(main); tabs.TabPages.Add(second); pages = tabs;
            page.Controls.Add(banner); page.Controls.Add(tabs);
            Controls.Add(page);
            // Measure only now: the pages take over the window's font once they are part of it.
            page.PerformLayout();
            Size a = grid.GetPreferredSize(Size.Empty), b2 = tester.GetPreferredSize(Size.Empty);
            tabs.Size = new Size(Math.Max(a.Width, b2.Width) + 16, Math.Max(a.Height, b2.Height) + 76);
            main.AutoScroll = second.AutoScroll = true;

            Fill(kind, Pair("Steady tone (Sine): recommended", SignalKind.Sine), Pair("Tiny flicker (Fluctuate): the smallest possible sound", SignalKind.Fluctuate),
                Pair("White noise: a faint hiss, strongest", SignalKind.White), Pair("Silent stream (Zero): often not enough", SignalKind.Zero));
            Fill(timing, Pair("All the time: most reliable", true), Pair("A short signal now and then", false));

            tips.SetToolTip(keepScreens, "Windows drops the HDMI link to the soundbar when it turns the screens off,\nand no sound can get through then. This keeps the screens lit instead.");
            tips.SetToolTip(asleep, "Press this after the soundbar went to sleep. It moves to the next stronger setting and notes it in the log.");
            tips.SetToolTip(restLocked, "Lets the soundbar and the PC sleep while locked.");
            tips.SetToolTip(restScreens, "Lets the soundbar and the PC sleep once the screens turn off.");

            output.DropDown += delegate { bool was = loading; loading = true; FillOutputs(); loading = was; };
            output.SelectedIndexChanged += delegate { ReadControls(); };
            kind.SelectedIndexChanged += delegate { ReadControls(); };
            timing.SelectedIndexChanged += delegate { ReadControls(); };
            hertz.ValueChanged += delegate { ReadControls(); };
            level.ValueChanged += delegate { ReadControls(); };
            minutes.ValueChanged += delegate { ReadControls(); };
            seconds.ValueChanged += delegate { ReadControls(); };
            foreach (CheckBox c in new[] { keepScreens, restLocked, restScreens }) c.CheckedChanged += delegate { ReadControls(); };
            startup.CheckedChanged += delegate { if (!loading) SetStartup(); };
            pause.Click += delegate { TogglePause(); };
            asleep.Click += delegate { NextSetting(); };
            help.Click += delegate { OpenHelp(); };
            log.Click += delegate { if (File.Exists(Log.FilePath)) System.Diagnostics.Process.Start("notepad.exe", "\"" + Log.FilePath + "\""); };
        }

        static Label Inline(string t) { return new Label { Text = t, AutoSize = true, Margin = new Padding(3, 5, 6, 3) }; }
        static Choice Pair(string t, object v) { return new Choice { Text = t, Value = v }; }
        static void Fill(ComboBox box, params Choice[] items) { box.Items.Clear(); box.Items.AddRange(items); }
        static void Pick(ComboBox box, object value) { foreach (Choice c in box.Items) if (Equals(c.Value, value)) { box.SelectedItem = c; return; } }

        static void Add(TableLayoutPanel grid, string caption, Control control)
        {
            int row = grid.RowCount++;
            grid.Controls.Add(new Label { Text = caption, AutoSize = true, Margin = new Padding(3, 7, 14, 3) }, 0, row);
            grid.Controls.Add(control, 1, row);
        }

        void FillOutputs()
        {
            List<OutputInfo> list;
            try { list = CoreAudio.ListOutputs(); } catch (COMException) { list = new List<OutputInfo>(); }
            OutputInfo def = list.FirstOrDefault(o => o.IsDefault);
            var items = list.Select(o => Pair(o.Name, o.Id)).ToList();
            object selected = settings.Target;
            if (settings.Target == TargetMode.Chosen)
            {
                OutputInfo match = settings.Select(list).FirstOrDefault();
                if (match == null) items.Insert(0, Pair(settings.DeviceName + " (not connected)", settings.DeviceId));
                selected = match == null ? settings.DeviceId : match.Id;
            }
            items.Add(Pair("Whatever Windows is using" + (def == null ? "" : " (now " + def.Name + ")"), TargetMode.Default));
            items.Add(Pair("All digital outputs (HDMI and optical)", TargetMode.Digital));
            items.Add(Pair("All other outputs (speakers, USB, Bluetooth)", TargetMode.Analog));
            items.Add(Pair("Every output", TargetMode.All));
            Fill(output, items.ToArray()); Pick(output, selected);
        }

        void ShowSettings()
        {
            loading = true;
            FillOutputs(); Pick(kind, settings.Kind); Pick(timing, settings.Steady);
            hertz.Value = (decimal)Math.Round(settings.Frequency); level.Value = settings.LevelDb / 2;
            minutes.Value = settings.EveryMinutes; seconds.Value = settings.ForSeconds;
            keepScreens.Checked = settings.KeepScreensOn; restLocked.Checked = settings.RestWhenLocked; restScreens.Checked = settings.RestWhenScreensOff;
            startup.Checked = Startup.IsOn;
            loading = false; Refine();
        }

        void ReadControls()
        {
            if (loading) return;
            var where = output.SelectedItem as Choice;
            if (where != null)
            {
                if (where.Value is TargetMode) settings.Target = (TargetMode)where.Value;
                else if (settings.Target != TargetMode.Chosen || (string)where.Value != settings.DeviceId)
                { settings.Target = TargetMode.Chosen; settings.DeviceId = (string)where.Value; settings.DeviceName = where.Text; }
            }
            settings.Kind = (SignalKind)((Choice)kind.SelectedItem).Value;
            settings.Steady = (bool)((Choice)timing.SelectedItem).Value;
            settings.Frequency = (double)hertz.Value; settings.LevelDb = level.Value * 2;
            settings.EveryMinutes = (int)minutes.Value; settings.ForSeconds = (int)seconds.Value;
            settings.KeepScreensOn = keepScreens.Checked; settings.RestWhenLocked = restLocked.Checked; settings.RestWhenScreensOff = restScreens.Checked;
            Refine(); Commit();
        }

        void Commit() { Save(); engine.Apply(settings); ApplyScreens(); OnTimer(); }

        void Save()
        {
            try { settings.Save(settingsPath); }
            catch (IOException e) { Log.Write("Could not save settings: " + e.Message); }
            catch (UnauthorizedAccessException e) { Log.Write("Could not save settings: " + e.Message); }
        }

        /// <summary>Grey out what does not apply and explain the current choice in plain words.</summary>
        void Refine()
        {
            presets.Enabled = settings.Kind == SignalKind.Sine || settings.Kind == SignalKind.Fluctuate;
            level.Enabled = settings.Kind == SignalKind.Sine || settings.Kind == SignalKind.White;
            timingRow.Enabled = !settings.Steady;
            levelText.Text = level.Enabled ? SignalSource.SafeLevel(settings.Kind, settings.Frequency, settings.LevelDb) + " dB" : "fixed";
            hint.Text = Hint(settings);
        }

        internal static string Hint(Settings s)
        {
            if (s.Kind == SignalKind.Zero) return "Sends pure silence. It keeps the HDMI link open, but many soundbars still go to sleep.";
            if (s.Kind == SignalKind.Fluctuate) return "The smallest change the link can carry. You can't hear it, but some soundbars don't notice it.";
            if (s.Kind == SignalKind.White) return s.LevelDb > -50 ? "You will probably hear this as a hiss. Move Strength left to quieten it." : "A very faint hiss. You may notice it in a silent room.";
            if (s.Frequency <= 30) return "Too deep for you or your pets to hear.";
            if (s.Frequency <= 60) return "Very deep. You may just notice it at the stronger settings.";
            if (s.Frequency < 15000) return "You will probably hear this one. It is useful for testing.";
            return "Most adults can't hear this, but children, dogs and cats can. Many soundbars filter it out.";
        }

        /// <summary>Make a sound from the test page the one that keeps the soundbar awake.</summary>
        void UseTested(TestSound t)
        {
            settings.Kind = t.Kind; settings.Frequency = t.Frequency; settings.LevelDb = (int)t.LevelDb; settings.Steady = true; settings.Paused = false;
            ShowSettings(); Commit(); pages.SelectedIndex = 0;
            tryNote.Text = "Now using: " + settings.Describe() + ". To be sure, leave the PC silent for 15 minutes.";
        }

        void NextSetting()
        {
            Settings next = Ladder.Next(settings);
            if (next == null)
            {
                tryNote.Text = "That was the last one on the list. Move Strength to the right, or tick \"Keep my screens on too\" if it slept while your screens were off.";
                Log.Write("User says it fell asleep with: " + settings.Describe() + ". Nothing stronger left on the list.");
                return;
            }
            Log.Write("User says it fell asleep with: " + settings.Describe() + ". Trying: " + next.Describe());
            settings.Kind = next.Kind; settings.Frequency = next.Frequency; settings.LevelDb = next.LevelDb; settings.Steady = next.Steady; settings.Paused = false;
            ShowSettings(); Commit();
            tryNote.Text = "Now trying: " + settings.Describe() + ". Wait 15 minutes without other sound.";
        }

        void OpenHelp()
        {
            string guide = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "Help.html");
            try { System.Diagnostics.Process.Start(guide); }
            catch (Exception e) { MessageBox.Show(this, "The help guide could not be opened:\n" + guide + "\n\n" + e.Message, Text); }
        }

        void TogglePause() { settings.Paused = !settings.Paused; Commit(); }

        void SetStartup()
        {
            try { Startup.Set(startup.Checked); }
            catch (Exception e)
            {
                Log.Write("Could not change Start with Windows: " + e.Message);
                MessageBox.Show(this, "Windows would not change this setting.\n\n" + e.Message, Text);
            }
            loading = true; startup.Checked = Startup.IsOn; loading = false;
        }

        /// <summary>Hold the screens on only while the app is actually working.</summary>
        void ApplyScreens() { SetThreadExecutionState(settings.KeepScreensOn && !settings.Paused && !(settings.RestWhenLocked && locked) ? 0x80000003u : 0x80000000u); }

        void BuildTray()
        {
            var menu = new ContextMenuStrip();
            var open = new ToolStripMenuItem("Open") { Font = new Font(menu.Font, FontStyle.Bold) };
            open.Click += delegate { Reveal(); }; pauseItem.Click += delegate { TogglePause(); };
            var close = new ToolStripMenuItem("Quit"); close.Click += delegate { Quit(); };
            var guide = new ToolStripMenuItem("Help"); guide.Click += delegate { OpenHelp(); };
            menu.Items.AddRange(new ToolStripItem[] { open, pauseItem, guide, new ToolStripSeparator(), close });
            tray.ContextMenuStrip = menu; tray.MouseClick += (o, e) => { if (e.Button == MouseButtons.Left) Reveal(); };
            tray.Icon = MakeIcon(Color.Gray); tray.Visible = true;
        }

        public void Reveal()
        {
            ShowSettings(); Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate(); OnTimer();
        }

        void OnTimer()
        {
            int pace = Visible ? 500 : 3000;   // hidden: only the tray icon needs a look now and then
            if (timer.Interval != pace) timer.Interval = pace;
            Status s = engine.Status; string head, more; Color c;
            Words(s, settings, DateTime.UtcNow, out head, out more, out c);
            if (!engine.Responding)
            {
                head = "Windows sound is not responding"; c = Color.FromArgb(176, 92, 8);
                more = "The soundbar may fall asleep. If this doesn't clear up,\nrestart the PC.";
            }
            string tip = "Soundbar Alive! " + head;
            if (tray.Text != tip) tray.Text = tip;
            if (tray.Icon != MakeIcon(c)) tray.Icon = MakeIcon(c);
            pauseItem.Text = pause.Text = settings.Paused ? "Resume" : "Pause";
            if (!Visible) return;
            tester.Refresh(s);
            headline.Text = head; detail.Text = more; banner.BackColor = c; if (Icon != MakeIcon(c)) Icon = MakeIcon(c);
        }

        internal static void Words(Status s, Settings set, DateTime now, out string head, out string more, out Color c)
        {
            Color good = Color.FromArgb(24, 128, 78), idle = Color.FromArgb(96, 104, 116), warn = Color.FromArgb(176, 92, 8);
            string names = s.Names == "" ? "your output" : s.Names;
            switch (s.State)
            {
                case EngineState.Playing:
                    head = "Keeping your soundbar awake"; c = good;
                    more = names + "\n" + set.Describe() + (s.Peak > 0 ? ". Windows confirms it is going out." : ""); break;
                case EngineState.WaitingForNext:
                    head = "Keeping your soundbar awake"; c = good;
                    more = names + "\nNext signal in " + Math.Max(1, (int)Math.Ceiling((s.NextSignal - now).TotalMinutes)) + " min"; break;
                case EngineState.Testing:
                    head = "Playing a test sound"; c = Color.FromArgb(32, 92, 168); more = names + (s.TestMuted ? "\nWindows sound is muted, so nothing reaches the soundbar." : "\nThe normal signal waits until the test is over."); break;
                case EngineState.Muted:
                    head = "Windows sound is muted"; c = warn;
                    more = names + "\nNothing gets through until you unmute it (check the volume mixer too)."; break;
                case EngineState.TooQuiet:
                    head = "Windows volume is very low"; c = warn;
                    more = names + "\nThe signal may be too weak. Turn Windows up and the soundbar down instead."; break;
                case EngineState.Resting:
                    head = "Resting"; c = idle; more = "The PC is locked or the screens are off.\nIt starts again by itself."; break;
                case EngineState.Paused:
                    head = "Paused"; c = idle; more = "The soundbar will go to sleep as usual.\nPress Resume to keep it awake."; break;
                case EngineState.Problem:
                    head = "Trying again"; c = warn; more = s.Error; break;
                default:
                    head = "Waiting for your soundbar"; c = warn;
                    more = (set.Target == TargetMode.Chosen && set.DeviceName != "" ? set.DeviceName : "That output") + " is not connected right now.\nIt starts again by itself when it returns."; break;
            }
        }

        Icon MakeIcon(Color c)
        {
            Icon icon; if (icons.TryGetValue(c, out icon)) return icon;
            using (var b = new Bitmap(32, 32))
            using (Graphics g = Graphics.FromImage(b))
            using (var body = new SolidBrush(c))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.FillEllipse(body, 0, 0, 31, 31);
                g.FillRectangle(Brushes.White, 5, 17, 22, 7);
                using (var pen = new Pen(Color.White, 2.4f)) { g.DrawArc(pen, 11, 10, 10, 10, 200, 140); g.DrawArc(pen, 7, 5, 18, 18, 205, 130); }
                IntPtr h = b.GetHicon();
                using (Icon temp = Icon.FromHandle(h)) icon = (Icon)temp.Clone();
                DestroyIcon(h);
            }
            icons[c] = icon; return icon;
        }

        void OnPower(object o, PowerModeChangedEventArgs e) { if (e.Mode == PowerModes.Resume) engine.SignalNow(); }
        void OnSession(object o, SessionSwitchEventArgs e)
        {
            if (e.Reason != SessionSwitchReason.SessionLock && e.Reason != SessionSwitchReason.SessionUnlock) return;
            locked = e.Reason == SessionSwitchReason.SessionLock;
            engine.SetLocked(locked);
            BeginInvoke((Action)ApplyScreens);   // the request belongs to the window's own thread
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Guid display = new Guid("6fe69556-704a-47a0-8f24-c28d936fda47");   // console display state
            displayNotice = RegisterPowerSettingNotification(Handle, ref display, 0);
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (displayNotice != IntPtr.Zero) UnregisterPowerSettingNotification(displayNotice);
            displayNotice = IntPtr.Zero; base.OnHandleDestroyed(e);
        }

        protected override void WndProc(ref Message m)
        {
            // Minimize goes to the icon by the clock, like the X. Low four bits belong to Windows.
            if (m.Msg == 0x112 && ((long)m.WParam & 0xFFF0) == 0xF020) { Hide(); return; }
            // WM_POWERBROADCAST with PBT_POWERSETTINGCHANGE: the only setting asked for is the display state.
            if (m.Msg == 0x218 && (long)m.WParam == 0x8013 && engine != null) engine.SetScreensOff(Marshal.ReadInt32(m.LParam, 20) == 0);
            base.WndProc(ref m);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // The X only hides the window. Quit is in the tray menu.
            if (!quitting && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); return; }
            base.OnFormClosing(e);   // Windows may still cancel a shutdown, so nothing is stopped here
        }

        protected override void OnFormClosed(FormClosedEventArgs e) { base.OnFormClosed(e); Quit(); }

        void Quit()
        {
            if (quitting) return;
            quitting = true; timer.Stop(); showWait.Unregister(null); quitWait.Unregister(null); tray.Visible = false;
            SystemEvents.PowerModeChanged -= OnPower; SystemEvents.SessionSwitch -= OnSession;
            SetThreadExecutionState(0x80000000u);
            engine.Dispose(); tray.Dispose();
            Application.Exit();
        }
    }
}
