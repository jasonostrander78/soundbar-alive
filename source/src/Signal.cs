// Makes the quiet sound. No Windows calls in here, so it can be tested on its own.
using System;

namespace SoundbarAlive
{
    enum SignalKind { Sine, Fluctuate, White, Zero }

    sealed class SignalSource
    {
        public const int SampleRate = 48000;
        // One step of 16-bit sound: the smallest change every digital output can carry.
        const double OneStep = 1.0 / 32768;

        readonly SignalKind kind;
        readonly double step;
        readonly int fadeSamples, halfPeriod;
        readonly Random random = new Random();
        double phase, gain, envelope;
        bool gainSet, stopping;
        int counter; double flip = 1;

        public SignalSource(SignalKind kind, double frequency, double fadeSeconds)
        {
            this.kind = kind;
            step = 2 * Math.PI * frequency / SampleRate;
            halfPeriod = Math.Max(1, (int)Math.Round(SampleRate / frequency / 2));
            // Long, smooth fades: an abrupt start or stop is heard as a click.
            fadeSamples = Math.Max(1, (int)(SampleRate * fadeSeconds));
        }

        /// <summary>Sounds people hear easily are never played louder than -30 dB, whatever was asked for.</summary>
        public static double SafeLevel(SignalKind kind, double frequency, double db)
        {
            return kind == SignalKind.White || (kind == SignalKind.Sine && frequency > 100) ? Math.Min(db, -30) : db;
        }

        public static double ToLinear(double db) { return Math.Pow(10, db / 20); }

        /// <summary>Begin the fade-out. Finished turns true once it is silent.</summary>
        public void BeginStop() { stopping = true; }
        public bool Finished { get { return stopping && envelope <= 0; } }

        /// <summary>Fill interleaved stereo samples. boost makes up for a turned-down Windows volume,
        /// and the level glides so changes never click.</summary>
        public void Fill(float[] stereo, int frames, double levelDb, double boost)
        {
            double target = Math.Min(1.0, (kind == SignalKind.Fluctuate ? OneStep : ToLinear(levelDb)) * boost);
            if (!gainSet) { gain = target; gainSet = true; }
            for (int i = 0; i < frames; i++)
            {
                gain += (target - gain) * 0.0005;
                envelope += (stopping ? -1.0 : 1.0) / fadeSamples;
                if (envelope > 1) envelope = 1; else if (envelope < 0) envelope = 0;
                // Fading a single step would only round it away, so Fluctuate switches on and off as is.
                double shape = kind == SignalKind.Fluctuate ? (envelope > 0 ? 1 : 0) : 0.5 - 0.5 * Math.Cos(Math.PI * envelope);
                float s = kind == SignalKind.Zero ? 0f : (float)(Next() * gain * shape);
                stereo[2 * i] = s; stereo[2 * i + 1] = s;
            }
        }

        double Next()
        {
            switch (kind)
            {
                case SignalKind.White: return random.NextDouble() * 2 - 1;
                case SignalKind.Fluctuate:
                    if (++counter >= halfPeriod) { counter = 0; flip = -flip; }
                    return flip;
                default:
                    double v = Math.Sin(phase);
                    phase += step;
                    if (phase > 2 * Math.PI) phase -= 2 * Math.PI;
                    return v;
            }
        }
    }
}
