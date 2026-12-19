using System;

namespace SpaceCompany.Core.Audio
{
    using Math = System.Math;

    /// <summary>
    /// Calm, never-ending space music made on the fly: slow pad chords drifting from one to the next over a low drone,
    /// sparse bell notes with echoes, a breath of filtered noise, all in a long reverb. Nothing is recorded, so the game
    /// ships no music files and every session plays something new. Pure C#: <see cref="Render(float[], int)"/> fills
    /// interleaved sample buffers and is meant to be called from the audio thread.
    /// </summary>
    public sealed class AmbientMusic
    {
        private const int TableSize = 4096;
        private const int TableMask = TableSize - 1;
        private const int Block = 64;
        private const int MaxPadVoices = 16;
        private const int MaxBells = 10;
        private const float MasterGain = 1.35f;

        private static readonly float[] SineTable = BuildTable(n => n == 1 ? 1 : 0);
        private static readonly float[] PadTable = BuildTable(n => n <= 14 ? (float)(Math.Pow(n, -1.5) * (n % 2 == 0 ? -1 : 1)) : 0);

        /// <summary>Chords on each step of the scale, as semitones from the key's root, voiced across two and a half octaves.</summary>
        private static readonly int[][] Degrees =
        {
            new[] { 0, 7, 11, 14, 16 },    // I     maj9
            new[] { -10, -3, 5, 12, 16 },  // ii    m9
            new[] { -8, 4, 11, 14, 19 },   // iii   m7
            new[] { -7, 0, 7, 9, 16 },     // IV    maj9
            new[] { -5, 2, 9, 12, 14 },    // V     sus4 add9
            new[] { -3, 4, 7, 12, 16 },    // vi    m7
            new[] { -2, 5, 12, 14, 19 },   // bVII  6/9
        };

        private static readonly string[] DegreeNames = { "I", "ii", "iii", "IV", "V", "vi", "bVII" };

        private static readonly int[][] Progressions =
        {
            new[] { 0, 5, 3, 4 },
            new[] { 0, 2, 3, 0 },
            new[] { 5, 3, 0, 4 },
            new[] { 3, 0, 1, 5 },
            new[] { 0, 6, 3, 0 },
            new[] { 1, 4, 0, 5 },
            new[] { 0, 3, 5, 4 },
        };

        private static readonly int[] Pentatonic = { 0, 2, 4, 7, 9 };
        private static readonly int[] Keys = { 48, 50, 52, 53, 55 }; // C, D, E, F, G (MIDI note of the key's root)
        private static readonly string[] NoteNames = { "C", "C#", "D", "Eb", "E", "F", "F#", "G", "Ab", "A", "Bb", "B" };

        private readonly int _rate;
        private readonly Random _random;
        private readonly PadVoice[] _pads = new PadVoice[MaxPadVoices];
        private readonly Bell[] _bells = new Bell[MaxBells];
        private readonly Drone[] _drones = { new Drone(), new Drone() };
        private readonly Svf _padFilterL = new Svf(), _padFilterR = new Svf(), _airFilterL = new Svf(), _airFilterR = new Svf();
        private readonly Reverb _reverb;
        private readonly float[] _delayL, _delayR;
        private int _delayWrite, _delayLength;
        private float _delayLpL, _delayLpR;
        private float _toneL, _toneR;
        private readonly float _toneCoefficient;
        private uint _noise = 0x9E3779B9u;

        private int _blockLeft;
        private long _frames;
        private double _time;
        private int _key;
        private int[] _progression;
        private int _chordInProgression = -1;
        private int _progressionsInKey;
        private int[] _chord = Degrees[0];
        private double _nextChordTime;
        private double _nextBellTime = 5;
        private readonly double[] _motifTimes = new double[6];
        private readonly int[] _motifNotes = new int[6];
        private readonly float[] _motifVelocities = new float[6];
        private int _motifCount;
        private float _lfoA, _lfoB, _activityPhase;
        private volatile bool _nextPieceRequested;

        public AmbientMusic(int sampleRate, int seed)
        {
            _rate = Math.Max(8000, sampleRate);
            _random = new Random(seed);
            for (int i = 0; i < _pads.Length; i++) _pads[i] = new PadVoice();
            for (int i = 0; i < _bells.Length; i++) _bells[i] = new Bell();
            _reverb = new Reverb(_rate, roomSize: 0.93f, damping: 0.45f);
            _delayL = new float[_rate * 2];
            _delayR = new float[_rate * 2];
            _delayLength = (int)(_rate * (0.42 + 0.2 * _random.NextDouble()));
            _lfoA = (float)_random.NextDouble();
            _lfoB = (float)_random.NextDouble();
            _activityPhase = (float)_random.NextDouble();
            _key = Keys[_random.Next(Keys.Length)];
            _progression = Progressions[_random.Next(Progressions.Length)];
            _drones[0].Start(Midi(_key - 12), _rate, 0.35f);
            _toneCoefficient = (float)(1 - Math.Exp(-2 * Math.PI * 8000 / _rate)); // gentle top end, about 8 kHz
        }

        public int SampleRate => _rate;

        /// <summary>Seconds of music made so far.</summary>
        public double Seconds => _time;

        /// <summary>The key now playing, such as "D".</summary>
        public string KeyName => NoteNames[_key % 12];

        /// <summary>The chord now playing, as a scale step such as "IV".</summary>
        public string ChordName { get; private set; } = "";

        /// <summary>How many chords have started, for telling that the music moves on.</summary>
        public int ChordsPlayed { get; private set; }

        /// <summary>How many bell notes have rung.</summary>
        public int BellsPlayed { get; private set; }

        /// <summary>Moves to a new key and chord sequence at the next moment. Safe to call from any thread.</summary>
        public void NextPiece() => _nextPieceRequested = true;

        /// <summary>Fills a whole interleaved buffer.</summary>
        public void Render(float[] buffer, int channels) => Render(buffer, 0, buffer.Length / Math.Max(1, channels), channels);

        /// <summary>Writes <paramref name="frames"/> frames of interleaved audio starting at <paramref name="offset"/>.</summary>
        public void Render(float[] buffer, int offset, int frames, int channels)
        {
            if (channels < 1) return;
            int written = 0;
            while (written < frames)
            {
                if (_blockLeft == 0)
                {
                    StartBlock();
                    _blockLeft = Block;
                }
                int n = Math.Min(_blockLeft, frames - written);
                for (int i = 0; i < n; i++)
                {
                    Sample(out float left, out float right);
                    int at = offset + (written + i) * channels;
                    if (channels == 1)
                    {
                        buffer[at] = 0.5f * (left + right);
                    }
                    else
                    {
                        buffer[at] = left;
                        buffer[at + 1] = right;
                        for (int c = 2; c < channels; c++) buffer[at + c] = 0;
                    }
                }
                _blockLeft -= n;
                written += n;
            }
        }

        // ------------------------------------------------------------------ the composer (runs once per block)

        private void StartBlock()
        {
            double blockSeconds = (double)Block / _rate;
            _time = (double)_frames / _rate;

            if (_nextPieceRequested)
            {
                _nextPieceRequested = false;
                ChangeKey();
                _nextChordTime = _time;
            }
            if (_time >= _nextChordTime) NextChord();
            ScheduleBells();

            _lfoA = Wrap(_lfoA + (float)(blockSeconds / 47));
            _lfoB = Wrap(_lfoB + (float)(blockSeconds / 29));
            _activityPhase = Wrap(_activityPhase + (float)(blockSeconds / 97));

            // The pads' brightness breathes slowly between about 800 and 2400 Hz.
            float sweep = 0.5f + 0.3f * Sin(_lfoA) + 0.2f * Sin(_lfoB);
            float cutoff = 800 * (float)Math.Pow(2, 1.6 * sweep);
            _padFilterL.Set(cutoff, 0.62f, _rate);
            _padFilterR.Set(cutoff * 1.03f, 0.62f, _rate);
            float airCentre = 1300 + 900 * (0.5f + 0.5f * Sin(_lfoB + 0.3f));
            _airFilterL.Set(airCentre, 0.8f, _rate);
            _airFilterR.Set(airCentre * 1.13f, 0.8f, _rate);

            foreach (var pad in _pads) if (pad.Active) pad.StartBlock(blockSeconds, _rate);
            foreach (var drone in _drones) if (drone.Active) drone.StartBlock(blockSeconds);
        }

        private void NextChord()
        {
            _chordInProgression++;
            if (_chordInProgression >= _progression.Length)
            {
                _progressionsInKey++;
                if (_progressionsInKey >= 2) ChangeKey();
                else _progression = Progressions[_random.Next(Progressions.Length)];
                _chordInProgression = 0;
            }

            int degree = _progression[_chordInProgression];
            _chord = Degrees[degree];
            ChordName = DegreeNames[degree];
            ChordsPlayed++;

            foreach (var pad in _pads) if (pad.Active) pad.Release();
            for (int i = 0; i < _chord.Length; i++)
            {
                int note = _key + _chord[i];
                // Lower notes a touch louder, the top note a touch softer, so the chord sits warm.
                float gain = i == 0 ? 1.15f : (i == _chord.Length - 1 ? 0.8f : 1f);
                FreePad().Start(Midi(note), gain, _random, _rate);
            }
            _nextChordTime = _time + 13 + 6 * _random.NextDouble();
        }

        private void ChangeKey()
        {
            int[] moves = { 5, -5, 7, -7, 2, -2, 3, -3 };
            int key = _key + moves[_random.Next(moves.Length)];
            while (key < 48) key += 12;
            while (key > 55) key -= 12;
            _key = key;
            _progressionsInKey = 0;
            _chordInProgression = -1;
            _progression = Progressions[_random.Next(Progressions.Length)];
            // The old drone fades as the new one swells.
            var old = _drones[0].Active && !_drones[0].Releasing ? _drones[0] : _drones[1];
            var fresh = old == _drones[0] ? _drones[1] : _drones[0];
            old.Release();
            fresh.Start(Midi(_key - 12), _rate, (float)_random.NextDouble());
        }

        private void ScheduleBells()
        {
            // Pending notes of a little figure.
            for (int i = 0; i < _motifCount; i++)
            {
                if (_motifTimes[i] > _time) continue;
                Ring(_motifNotes[i], _motifVelocities[i]);
                _motifCount--;
                _motifTimes[i] = _motifTimes[_motifCount];
                _motifNotes[i] = _motifNotes[_motifCount];
                _motifVelocities[i] = _motifVelocities[_motifCount];
                i--;
            }
            if (_time < _nextBellTime) return;

            // Busier and quieter spells come and go every minute and a half or so.
            float activity = 0.5f + 0.5f * Sin(_activityPhase);
            double gap = 6.0 - 3.6 * activity;
            _nextBellTime = _time + gap * (0.5 + _random.NextDouble());
            if (activity < 0.12f) return; // a rest

            var notes = BellNotes();
            int index = PickBellNote(notes);
            float velocity = 0.35f + 0.45f * (float)_random.NextDouble();
            Ring(notes[index], velocity);

            if (_random.NextDouble() < 0.3 && _motifCount == 0)
            {
                int length = 2 + _random.Next(3);
                int step = _random.NextDouble() < 0.5 ? 1 : -1;
                double t = _time;
                for (int k = 0; k < length && _motifCount < _motifTimes.Length; k++)
                {
                    index = Math.Max(0, Math.Min(notes.Length - 1, index + step * (1 + (_random.NextDouble() < 0.3 ? 1 : 0))));
                    t += 0.42 + 0.25 * _random.NextDouble();
                    velocity *= 0.82f;
                    _motifTimes[_motifCount] = t;
                    _motifNotes[_motifCount] = notes[index];
                    _motifVelocities[_motifCount] = velocity;
                    _motifCount++;
                }
                _nextBellTime = Math.Max(_nextBellTime, t + 1.5);
            }
        }

        /// <summary>The key's pentatonic scale over an octave and a half, high up.</summary>
        private int[] BellNotes()
        {
            var notes = new int[Pentatonic.Length + 3];
            for (int i = 0; i < Pentatonic.Length; i++) notes[i] = _key + 24 + Pentatonic[i];
            notes[Pentatonic.Length] = _key + 36;
            notes[Pentatonic.Length + 1] = _key + 38;
            notes[Pentatonic.Length + 2] = _key + 40;
            return notes;
        }

        /// <summary>Notes of the chord now playing are twice as likely.</summary>
        private int PickBellNote(int[] notes)
        {
            var weights = new double[notes.Length];
            double total = 0;
            for (int i = 0; i < notes.Length; i++)
            {
                bool inChord = false;
                foreach (int c in _chord) if (((_key + c) - notes[i]) % 12 == 0) inChord = true;
                weights[i] = inChord ? 2 : 1;
                total += weights[i];
            }
            double pick = _random.NextDouble() * total;
            for (int i = 0; i < notes.Length; i++)
            {
                pick -= weights[i];
                if (pick <= 0) return i;
            }
            return notes.Length - 1;
        }

        private void Ring(int note, float velocity)
        {
            Bell free = _bells[0];
            foreach (var b in _bells)
            {
                if (!b.Active) { free = b; break; }
                if (b.Amp < free.Amp) free = b; // steal the quietest
            }
            free.Start(Midi(note), velocity, (float)(_random.NextDouble() * 1.2 - 0.6), _rate);
            BellsPlayed++;
        }

        private PadVoice FreePad()
        {
            PadVoice quietest = _pads[0];
            foreach (var p in _pads)
            {
                if (!p.Active) return p;
                if (p.Level < quietest.Level) quietest = p;
            }
            return quietest;
        }

        // ------------------------------------------------------------------ the sound (runs once per sample)

        private void Sample(out float left, out float right)
        {
            _frames++;
            float padL = 0, padR = 0;
            foreach (var pad in _pads)
            {
                if (!pad.Active) continue;
                pad.Next(PadTable, out float l, out float r);
                padL += l;
                padR += r;
            }
            padL = _padFilterL.LowPass(padL + 1e-18f);
            padR = _padFilterR.LowPass(padR + 1e-18f);

            float drone = 0;
            foreach (var d in _drones) if (d.Active) drone += d.Next(SineTable);

            float bellL = 0, bellR = 0;
            foreach (var bell in _bells)
            {
                if (!bell.Active) continue;
                float b = bell.Next(SineTable);
                bellL += b * bell.PanL;
                bellR += b * bell.PanR;
            }

            // Ping-pong echo on the bells, darker on every repeat.
            int read = _delayWrite - _delayLength;
            if (read < 0) read += _delayL.Length;
            float echoL = _delayL[read], echoR = _delayR[read];
            _delayLpL += 0.35f * (echoL - _delayLpL);
            _delayLpR += 0.35f * (echoR - _delayLpR);
            _delayL[_delayWrite] = 0.5f * (bellL + bellR) + 0.42f * _delayLpR + 1e-18f;
            _delayR[_delayWrite] = 0.42f * _delayLpL + 1e-18f;
            if (++_delayWrite >= _delayL.Length) _delayWrite = 0;

            // A faint breath of high, filtered noise.
            float air = 0.5f + 0.5f * Sin(_lfoA * 2 + 0.25f);
            float airL = _airFilterL.BandPass(Noise() + 1e-18f) * 0.010f * air;
            float airR = _airFilterR.BandPass(Noise() + 1e-18f) * 0.010f * air;

            float sendL = 0.55f * padL + 0.15f * drone + 0.65f * bellL + 0.4f * echoL + airL;
            float sendR = 0.55f * padR + 0.15f * drone + 0.65f * bellR + 0.4f * echoR + airR;
            _reverb.Process(sendL, sendR, out float wetL, out float wetR);

            float outL = 0.5f * padL + 0.6f * drone + 0.4f * bellL + 0.35f * echoL + 0.3f * airL + wetL;
            float outR = 0.5f * padR + 0.6f * drone + 0.4f * bellR + 0.35f * echoR + 0.3f * airR + wetR;

            // Fade in at the start, round off the very top, and never clip.
            float fadeIn = _time < 4 ? (float)(_time / 4) : 1;
            outL *= MasterGain * fadeIn;
            outR *= MasterGain * fadeIn;
            _toneL += _toneCoefficient * (outL - _toneL);
            _toneR += _toneCoefficient * (outR - _toneR);
            left = SoftClip(_toneL);
            right = SoftClip(_toneR);
        }

        // ------------------------------------------------------------------ parts

        private sealed class PadVoice
        {
            public bool Active;
            public float Level;
            private float _target, _attack, _release, _gain;
            private float _p1, _p2, _p3, _i1, _i2, _i3;
            private float _base1, _base2, _base3;
            private float _drift, _driftRate, _tremolo, _tremoloRate;
            private double _frequency;
            private float _from, _step;
            private bool _releasing;

            public void Start(double frequency, float gain, Random random, int rate)
            {
                // A voice taken over while still sounding starts from its current loudness, so there's no click.
                if (!Active) Level = 0;
                Active = true;
                _releasing = false;
                _target = 1;
                _gain = 0.05f * gain;
                _attack = 2.4f + (float)random.NextDouble() * 1.6f;
                _release = 2.6f + (float)random.NextDouble() * 1.0f;
                _frequency = frequency;
                _base1 = -6 - (float)random.NextDouble() * 3;
                _base2 = 0;
                _base3 = 6 + (float)random.NextDouble() * 3;
                _p1 = (float)random.NextDouble();
                _p2 = (float)random.NextDouble();
                _p3 = (float)random.NextDouble();
                _drift = (float)random.NextDouble();
                _driftRate = 0.05f + 0.07f * (float)random.NextDouble();
                _tremolo = (float)random.NextDouble();
                _tremoloRate = 1f / (7 + 6 * (float)random.NextDouble());
                StartBlock(0, rate);
            }

            public void Release()
            {
                _releasing = true;
                _target = 0;
            }

            public void StartBlock(double seconds, int rate)
            {
                float tau = _target > Level ? _attack : _release;
                float next = Level + (_target - Level) * (1 - (float)Math.Exp(-seconds / tau));
                _drift = Wrap(_drift + (float)(seconds * _driftRate));
                _tremolo = Wrap(_tremolo + (float)(seconds * _tremoloRate));
                float breathe = 1 + 0.12f * Sin(_tremolo);
                _from = Level * _gain * breathe;
                _step = (next * _gain * breathe - _from) / Block;
                Level = next;
                if (_releasing && Level < 0.002f) Active = false; // about -54 dB, under the reverb's tail

                float wobble = 1.5f * Sin(_drift);
                _i1 = (float)(_frequency * Math.Pow(2, (_base1 + wobble) / 1200) / rate);
                _i2 = (float)(_frequency * Math.Pow(2, (_base2 - 0.5f * wobble) / 1200) / rate);
                _i3 = (float)(_frequency * Math.Pow(2, (_base3 - wobble) / 1200) / rate);
            }

            public void Next(float[] table, out float left, out float right)
            {
                float a = _from;
                _from += _step;
                float o1 = Lookup(table, _p1), o2 = Lookup(table, _p2), o3 = Lookup(table, _p3);
                _p1 += _i1; if (_p1 >= 1) _p1 -= 1;
                _p2 += _i2; if (_p2 >= 1) _p2 -= 1;
                _p3 += _i3; if (_p3 >= 1) _p3 -= 1;
                // Three slightly detuned copies spread left, centre and right.
                left = a * (0.8f * o1 + 0.5f * o2 + 0.2f * o3);
                right = a * (0.2f * o1 + 0.5f * o2 + 0.8f * o3);
            }
        }

        private sealed class Drone
        {
            public bool Active;
            public bool Releasing;
            private float _level, _target, _from, _step;
            private float _p, _p2, _p3, _inc, _swell;

            public void Start(double frequency, int rate, float phase)
            {
                // A drone still fading out carries on from where it is, so there's no click.
                if (!Active)
                {
                    _level = 0;
                    _p = _p2 = _p3 = 0;
                }
                Active = true;
                Releasing = false;
                _target = 1;
                _inc = (float)(frequency / rate);
                _swell = phase;
            }

            public void Release()
            {
                Releasing = true;
                _target = 0;
            }

            public void StartBlock(double seconds)
            {
                float next = _level + (_target - _level) * (1 - (float)Math.Exp(-seconds / 6.0));
                _swell = Wrap(_swell + (float)(seconds / 19));
                float gain = 0.042f * (0.8f + 0.2f * Sin(_swell));
                _from = _level * gain;
                _step = (next * gain - _from) / Block;
                _level = next;
                if (Releasing && _level < 0.0005f) Active = false;
            }

            public float Next(float[] sine)
            {
                float a = _from;
                _from += _step;
                float v = Lookup(sine, _p) + 0.4f * Lookup(sine, _p2) + 0.15f * Lookup(sine, _p3);
                _p += _inc; if (_p >= 1) _p -= 1;
                _p2 += 2 * _inc; if (_p2 >= 1) _p2 -= 1;
                _p3 += 3 * _inc; if (_p3 >= 1) _p3 -= 1;
                return a * v;
            }
        }

        /// <summary>A soft FM bell: a sine whose pitch is wobbled by another at three times its rate, fading out.</summary>
        private sealed class Bell
        {
            public bool Active;
            public float Amp;
            public float PanL, PanR;
            private float _pc, _pm, _ic, _im, _index, _ampDecay, _indexDecay, _attack, _attackStep;

            public void Start(double frequency, float velocity, float pan, int rate)
            {
                Active = true;
                Amp = 0.11f * velocity;
                _pc = 0;
                _pm = 0;
                _ic = (float)(frequency / rate);
                _im = (float)(frequency * 3.0 / rate);
                _index = 1.3f + 0.8f * velocity;
                _ampDecay = (float)Math.Exp(-1.0 / (rate * (2.2 + 1.2 * (1 - velocity))));
                _indexDecay = (float)Math.Exp(-1.0 / (rate * 0.55));
                _attack = 0;
                _attackStep = 1f / (0.006f * rate);
                PanL = (float)Math.Sqrt(0.5 * (1 - pan));
                PanR = (float)Math.Sqrt(0.5 * (1 + pan));
            }

            public float Next(float[] sine)
            {
                if (_attack < 1) _attack = Math.Min(1, _attack + _attackStep);
                float mod = Lookup(sine, _pm) * _index * 0.159f;
                float v = Lookup(sine, Frac(_pc + mod + 1)) * Amp * _attack;
                _pc += _ic; if (_pc >= 1) _pc -= 1;
                _pm += _im; if (_pm >= 1) _pm -= 1;
                Amp *= _ampDecay;
                _index *= _indexDecay;
                if (Amp < 0.00002f) Active = false;
                return v;
            }
        }

        /// <summary>State-variable filter (Zavalishin's trapezoidal form): stable at any setting.</summary>
        private sealed class Svf
        {
            private float _a1, _a2, _a3, _k, _ic1, _ic2;

            public void Set(float cutoff, float q, int rate)
            {
                float g = (float)Math.Tan(Math.PI * Math.Min(cutoff, rate * 0.45) / rate);
                _k = 1 / q;
                _a1 = 1 / (1 + g * (g + _k));
                _a2 = g * _a1;
                _a3 = g * _a2;
            }

            public float LowPass(float x)
            {
                Step(x, out _, out float low);
                return low;
            }

            public float BandPass(float x)
            {
                Step(x, out float band, out _);
                return band;
            }

            private void Step(float x, out float band, out float low)
            {
                float v3 = x - _ic2;
                float v1 = _a1 * _ic1 + _a2 * v3;
                float v2 = _ic2 + _a2 * _ic1 + _a3 * v3;
                _ic1 = 2 * v1 - _ic1;
                _ic2 = 2 * v2 - _ic2;
                band = v1;
                low = v2;
            }
        }

        /// <summary>A stereo hall reverb after Jezar's public-domain Freeverb: eight damped combs and four all-passes a side.</summary>
        private sealed class Reverb
        {
            private static readonly int[] CombTuning = { 1116, 1188, 1277, 1356, 1422, 1491, 1557, 1617 };
            private static readonly int[] AllPassTuning = { 556, 441, 341, 225 };
            private const int StereoSpread = 23;

            private readonly Comb[] _combL, _combR;
            private readonly AllPass[] _allL, _allR;

            public Reverb(int rate, float roomSize, float damping)
            {
                double scale = rate / 44100.0;
                float feedback = roomSize * 0.28f + 0.7f;
                float damp = damping * 0.4f;
                _combL = new Comb[CombTuning.Length];
                _combR = new Comb[CombTuning.Length];
                for (int i = 0; i < CombTuning.Length; i++)
                {
                    _combL[i] = new Comb((int)(CombTuning[i] * scale), feedback, damp);
                    _combR[i] = new Comb((int)((CombTuning[i] + StereoSpread) * scale), feedback, damp);
                }
                _allL = new AllPass[AllPassTuning.Length];
                _allR = new AllPass[AllPassTuning.Length];
                for (int i = 0; i < AllPassTuning.Length; i++)
                {
                    _allL[i] = new AllPass((int)(AllPassTuning[i] * scale));
                    _allR[i] = new AllPass((int)((AllPassTuning[i] + StereoSpread) * scale));
                }
            }

            public void Process(float inL, float inR, out float outL, out float outR)
            {
                float input = (inL + inR) * 0.015f + 1e-18f;
                float l = 0, r = 0;
                for (int i = 0; i < _combL.Length; i++)
                {
                    l += _combL[i].Process(input);
                    r += _combR[i].Process(input);
                }
                for (int i = 0; i < _allL.Length; i++)
                {
                    l = _allL[i].Process(l);
                    r = _allR[i].Process(r);
                }
                outL = l;
                outR = r;
            }

            private sealed class Comb
            {
                private readonly float[] _buffer;
                private readonly float _feedback, _damp1, _damp2;
                private float _store;
                private int _index;

                public Comb(int length, float feedback, float damp)
                {
                    _buffer = new float[Math.Max(1, length)];
                    _feedback = feedback;
                    _damp1 = damp;
                    _damp2 = 1 - damp;
                }

                public float Process(float input)
                {
                    float output = _buffer[_index];
                    _store = output * _damp2 + _store * _damp1;
                    _buffer[_index] = input + _store * _feedback;
                    if (++_index >= _buffer.Length) _index = 0;
                    return output;
                }
            }

            private sealed class AllPass
            {
                private readonly float[] _buffer;
                private int _index;

                public AllPass(int length) => _buffer = new float[Math.Max(1, length)];

                public float Process(float input)
                {
                    float buffered = _buffer[_index];
                    _buffer[_index] = input + buffered * 0.5f;
                    if (++_index >= _buffer.Length) _index = 0;
                    return buffered - input;
                }
            }
        }

        // ------------------------------------------------------------------ helpers

        private static double Midi(int note) => 440.0 * Math.Pow(2, (note - 69) / 12.0);

        private float Noise()
        {
            _noise ^= _noise << 13;
            _noise ^= _noise >> 17;
            _noise ^= _noise << 5;
            return (_noise & 0xFFFFFF) / 8388608f - 1f;
        }

        private static float Lookup(float[] table, float phase)
        {
            float x = phase * TableSize;
            int i = (int)x;
            float f = x - i;
            i &= TableMask;
            return table[i] + (table[i + 1] - table[i]) * f;
        }

        private static float Sin(float cycles) => Lookup(SineTable, Frac(cycles));

        private static float Frac(float x) => x - (float)Math.Floor(x);

        private static float Wrap(float x) => x >= 1 ? x - 1 : x;

        /// <summary>Smooth saturation (a rational fit of tanh): transparent when quiet, never past ±1.</summary>
        private static float SoftClip(float x)
        {
            if (x > 3) return 1;
            if (x < -3) return -1;
            float x2 = x * x;
            return x * (27 + x2) / (27 + 9 * x2);
        }

        /// <summary>One cycle of a waveform from harmonic amplitudes, with a guard sample so lookups never wrap.</summary>
        private static float[] BuildTable(Func<int, float> harmonic)
        {
            var table = new float[TableSize + 1];
            double peak = 0;
            for (int i = 0; i < TableSize; i++)
            {
                double x = 2 * Math.PI * i / TableSize, v = 0;
                for (int n = 1; n <= 16; n++) v += harmonic(n) * Math.Sin(n * x);
                table[i] = (float)v;
                peak = Math.Max(peak, Math.Abs(v));
            }
            for (int i = 0; i < TableSize; i++) table[i] = (float)(table[i] / peak);
            table[TableSize] = table[0];
            return table;
        }
    }
}
