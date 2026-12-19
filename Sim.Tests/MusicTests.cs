using System;
using NUnit.Framework;
using SpaceCompany.Core.Audio;

namespace SpaceCompany.Tests
{
    public class MusicTests
    {
        private static float[] Play(AmbientMusic music, double seconds, int rate = 48000)
        {
            var buffer = new float[(int)(seconds * rate) * 2];
            // Ask in odd-sized chunks, the way an audio callback does.
            int frames = buffer.Length / 2, done = 0;
            var chunk = new float[1021 * 2];
            while (done < frames)
            {
                int n = Math.Min(1021, frames - done);
                music.Render(chunk, 0, n, 2);
                Array.Copy(chunk, 0, buffer, done * 2, n * 2);
                done += n;
            }
            return buffer;
        }

        private static double Rms(float[] samples, int from, int to)
        {
            double sum = 0;
            for (int i = from; i < to; i++) sum += samples[i] * samples[i];
            return Math.Sqrt(sum / Math.Max(1, to - from));
        }

        [Test]
        public void TheMusicIsCalmNeverClipsAndNeverFallsSilent()
        {
            var music = new AmbientMusic(48000, seed: 1);
            var samples = Play(music, 120);
            float peak = 0;
            foreach (float s in samples)
            {
                Assert.That(float.IsNaN(s) || float.IsInfinity(s), Is.False);
                peak = Math.Max(peak, Math.Abs(s));
            }
            Assert.That(peak, Is.LessThan(0.9f), "headroom");
            double rms = Rms(samples, 48000 * 10 * 2, samples.Length);
            Assert.That(20 * Math.Log10(rms), Is.InRange(-28.0, -15.0), "comfortable background level");

            // No dead air: every ten seconds after the fade-in has sound in it.
            for (int s = 10; s < 120; s += 10)
            {
                Assert.That(Rms(samples, s * 48000 * 2, (s + 10) * 48000 * 2), Is.GreaterThan(rms * 0.2), $"quiet at {s} s");
            }
        }

        [Test]
        public void TheMusicMovesThroughChordsKeysAndBells()
        {
            var music = new AmbientMusic(44100, seed: 2);
            Play(music, 150, 44100);
            Assert.That(music.Seconds, Is.EqualTo(150).Within(0.01));
            Assert.That(music.ChordsPlayed, Is.InRange(8, 13), "a new chord every 13 to 19 seconds");
            Assert.That(music.BellsPlayed, Is.GreaterThan(15));

            string key = music.KeyName;
            music.NextPiece();
            Play(music, 1, 44100);
            Assert.That(music.KeyName, Is.Not.EqualTo(key), "asking for the next piece changes key");
        }

        [Test]
        public void TheSameSeedPlaysTheSameMusic()
        {
            var a = Play(new AmbientMusic(32000, 9), 20, 32000);
            var b = Play(new AmbientMusic(32000, 9), 20, 32000);
            var c = Play(new AmbientMusic(32000, 10), 20, 32000);
            Assert.That(a, Is.EqualTo(b));
            Assert.That(a, Is.Not.EqualTo(c));
        }

        [Test]
        public void MonoAndSurroundBuffersAreFilledToo()
        {
            var mono = new float[4800];
            new AmbientMusic(48000, 3).Render(mono, 1);
            var six = new float[4800 * 6];
            var music = new AmbientMusic(48000, 3);
            Play(music, 5);
            music.Render(six, 6);
            for (int i = 0; i < six.Length; i += 6)
            {
                Assert.That(six[i + 2], Is.EqualTo(0));
                Assert.That(six[i + 5], Is.EqualTo(0));
            }
            Assert.That(Rms(six, 0, six.Length), Is.GreaterThan(0));
        }
    }
}
