// "Test sounds": play one sound at a time and note whether you heard it and whether the soundbar reacted.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace SoundbarAlive
{
    sealed class TestPage : TableLayoutPanel
    {
        readonly Func<Engine> engine; readonly Action<TestSound> use;
        readonly List<TestResult> results = new List<TestResult>();
        readonly ComboBox kind = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
        readonly NumericUpDown hertz = new NumericUpDown { Minimum = (decimal)Settings.MinHz, Maximum = (decimal)Settings.MaxHz, Value = 20, Width = 90 };
        readonly NumericUpDown seconds = new NumericUpDown { Minimum = 2, Maximum = 60, Value = 5, Width = 60 };
        readonly TrackBar level = new TrackBar { Minimum = Settings.MinDb / 2, Maximum = Settings.MaxDb / 2, Value = -13, TickFrequency = 5, LargeChange = 3, Width = 250 };
        readonly Label levelText = Say(""), info = Say(""), question = Say("Play a sound first, then answer here.");
        readonly Button play = Push("Play"), heardYes = Push("Yes"), heardNo = Push("No"), reactYes = Push("Yes"), reactNo = Push("No"), useIt = Push("Use the selected sound"), clear = Push("Clear list");
        readonly ListView list = new ListView { View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false, Width = 470, Height = 150 };
        readonly FlowLayoutPanel pitch = Row();
        TestResult current; bool playing; DateTime pressed;

        static Label Say(string t) { return new Label { Text = t, AutoSize = true, MaximumSize = new Size(400, 0), ForeColor = Color.FromArgb(90, 90, 90), Margin = new Padding(3, 6, 3, 6) }; }
        static Button Push(string t) { return new Button { Text = t, AutoSize = true, Padding = new Padding(6, 2, 6, 2), Margin = new Padding(3, 2, 6, 2) }; }
        static FlowLayoutPanel Row(params Control[] c)
        {
            var r = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(0) };
            r.Controls.AddRange(c); return r;
        }

        static string ResultsPath { get { return Log.FilePath == null ? null : Path.Combine(Path.GetDirectoryName(Log.FilePath), "test-results.txt"); } }

        public TestPage(Settings start, Func<Engine> engine, Action<TestSound> use)
        {
            this.engine = engine; this.use = use;
            AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; ColumnCount = 2; Padding = new Padding(14, 10, 14, 12);
            kind.Items.AddRange(new object[] { "Tone", "White noise", "Tiny flicker" }); kind.SelectedIndex = 0;
            pitch.Controls.Add(hertz);
            foreach (int f in new[] { 20, 35, 50, 100, 440 })
            {
                int v = f; Button b = Push(f + " Hz"); b.Padding = new Padding(2); b.Margin = new Padding(4, 1, 0, 1);
                b.Click += delegate { hertz.Value = v; }; pitch.Controls.Add(b);
            }
            Add("", Say("Plays on the output chosen on the first page. Tip: 440 Hz is easy to hear, so start there to check that sound gets through."));
            Add("Sound", kind); Add("Frequency", pitch); Add("Strength", Row(level, levelText));
            Add("Length", Row(seconds, Say("seconds"), play)); Add("", info);
            Add("Did you hear it?", Row(heardYes, heardNo)); Add("Did the bar react?", Row(reactYes, reactNo)); Add("", question);
            list.Columns.Add("Time", 105); list.Columns.Add("Sound", 130); list.Columns.Add("Strength", 70); list.Columns.Add("Heard", 60); list.Columns.Add("Bar reacted", 85);
            Add("Results", list); Add("", Row(useIt, clear));

            EventHandler changed = delegate { Describe(); };
            kind.SelectedIndexChanged += changed; hertz.ValueChanged += changed; level.ValueChanged += changed;
            play.Click += delegate { if (playing) engine().StopTest(); else Play(); };
            heardYes.Click += delegate { Answer(true, null); }; heardNo.Click += delegate { Answer(false, null); };
            reactYes.Click += delegate { Answer(null, true); }; reactNo.Click += delegate { Answer(null, false); };
            list.SelectedIndexChanged += delegate { useIt.Enabled = list.SelectedItems.Count > 0; };
            useIt.Click += delegate
            {
                if (list.SelectedItems.Count == 0) return;
                var r = (TestResult)list.SelectedItems[0].Tag;
                use(new TestSound { Kind = r.Kind, Frequency = r.Frequency, LevelDb = r.LevelDb });
            };
            clear.Click += delegate { results.Clear(); current = null; Save(); Show(null); Describe(); };
            LoadResults(); Show(null); Describe(); useIt.Enabled = false;
        }

        void Add(string caption, Control c)
        {
            int row = RowCount++;
            Controls.Add(new Label { Text = caption, AutoSize = true, Margin = new Padding(3, 7, 14, 3) }, 0, row); Controls.Add(c, 1, row);
        }

        SignalKind Kind { get { return kind.SelectedIndex == 1 ? SignalKind.White : kind.SelectedIndex == 2 ? SignalKind.Fluctuate : SignalKind.Sine; } }
        double Level { get { return SignalSource.SafeLevel(Kind, (double)hertz.Value, level.Value * 2); } }

        void Describe()
        {
            pitch.Enabled = Kind != SignalKind.White; level.Enabled = Kind != SignalKind.Fluctuate;
            levelText.Text = Kind == SignalKind.Fluctuate ? "fixed" : Level + " dB" + (Level < level.Value * 2 ? " (limit for sounds you can hear)" : "");
            info.Text = MainForm.Hint(new Settings { Kind = Kind, Frequency = (double)hertz.Value, LevelDb = (int)Level });
            heardYes.Enabled = heardNo.Enabled = reactYes.Enabled = reactNo.Enabled = current != null;
            clear.Enabled = results.Count > 0;
        }

        void Play()
        {
            pressed = DateTime.UtcNow;
            current = new TestResult { When = DateTime.Now, Kind = Kind, Frequency = (double)hertz.Value, LevelDb = Level };
            results.Insert(0, current); if (results.Count > 100) results.RemoveRange(100, results.Count - 100);
            Save(); Show(current); Describe();
            question.Text = "Watch the soundbar's lights or display. If it was already awake it may show nothing, which is normal.";
            engine().PlayTest(new TestSound { Kind = current.Kind, Frequency = current.Frequency, LevelDb = current.LevelDb, Seconds = (int)seconds.Value });
        }

        void Answer(bool? heard, bool? reacted)
        {
            if (current == null) return;
            if (heard != null) current.Heard = heard; if (reacted != null) current.Reacted = reacted;
            Save(); Show(current);
            if (current.Heard == false && current.Reacted == true) question.Text = "That is what you want: the bar notices it and you don't. Press \"Use the selected sound\".";
            else if (current.Heard == true && current.Reacted != null) question.Text = "You can hear this one. Try a lower frequency or less strength.";
            else if (current.Heard == false && current.Reacted == false) question.Text = "Try more strength, or a slightly higher frequency.";
            else question.Text = current.Heard == null ? "And did you hear it?" : "And did the soundbar react?";
        }

        public void Refresh(Status s)
        {
            playing = s.State == EngineState.Testing;
            play.Text = playing ? "Stop" : "Play";
            if (!playing && current != null && pressed != DateTime.MinValue && (DateTime.UtcNow - pressed).TotalSeconds > 1.5)
            {
                pressed = DateTime.MinValue;
                if (s.TestError != "")
                {
                    results.Remove(current); current = null; Save(); Show(null); Describe();
                    question.Text = "That test did not play. " + s.TestError;
                }
            }
        }

        void Show(TestResult select)
        {
            list.BeginUpdate(); list.Items.Clear();
            foreach (TestResult r in results)
            {
                var i = new ListViewItem(new[] { r.When.ToString("MMM d, h:mm tt"), r.Sound, r.Kind == SignalKind.Fluctuate ? "fixed" : r.LevelDb + " dB", TestResult.Say(r.Heard), TestResult.Say(r.Reacted) }) { Tag = r };
                if (r.Heard == false && r.Reacted == true) i.BackColor = Color.FromArgb(220, 242, 228);
                list.Items.Add(i); if (r == select) i.Selected = true;
            }
            list.EndUpdate();
        }

        void LoadResults()
        {
            try { if (ResultsPath != null && File.Exists(ResultsPath)) results.AddRange(File.ReadAllLines(ResultsPath).Select(TestResult.FromLine).Where(r => r != null)); }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        void Save()
        {
            if (ResultsPath == null) return;
            try { File.WriteAllLines(ResultsPath, results.Select(r => r.ToLine()).ToArray()); }
            catch (IOException e) { Log.Write("Could not save test results: " + e.Message); }
            catch (UnauthorizedAccessException e) { Log.Write("Could not save test results: " + e.Message); }
        }
    }
}
