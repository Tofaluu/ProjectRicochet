using System.Collections.Generic;
using Ricochet.Client.Game;
using SharedLogic;
using UnityEngine;

namespace Ricochet.Client.Board
{
    /// <summary>Short sound effects synthesized at runtime (no audio assets yet).</summary>
    public static class BoardSounds
    {
        private const int Rate = 44100;

        private static AudioClip _thud;
        private static AudioClip _opponent;
        private static AudioClip _skip;
        private static AudioClip _notShorter;
        private static AudioClip _tick;
        private static AudioClip _start;
        private static AudioClip _boom;
        // How each sound is made (by name), so a reversed version can be made from the same recipe.
        private static readonly Dictionary<string, (float Seconds, System.Func<float, float> Sample)> Recipes =
            new Dictionary<string, (float, System.Func<float, float>)>();
        private static readonly Dictionary<string, AudioClip> ReversedClips = new Dictionary<string, AudioClip>();

        /// <summary>A robot stopping against a wall or another robot: a soft, low knock.</summary>
        public static AudioClip Thud => _thud != null ? _thud : (_thud = Create("Thud", 0.16f, t =>
        {
            float pitch = Mathf.Lerp(150f, 70f, Mathf.Clamp01(t / 0.08f));
            float body = Mathf.Sin(2f * Mathf.PI * pitch * t) * Mathf.Exp(-t * 28f);
            float click = (Random.value * 2f - 1f) * Mathf.Exp(-t * 400f) * 0.25f;
            return (body + click) * 0.9f;
        }));

        /// <summary>An opponent locked in a new best: a gentle two-note "ding-dong".</summary>
        public static AudioClip OpponentSolved => _opponent != null ? _opponent : (_opponent = Create("OpponentSolved", 1.3f, t =>
            Notes(t, 0.16f, 5f, 880f, 659.25f) * 0.24f));

        /// <summary>Skipping (a skip/done vote, or the board being skipped): a soft downward swoosh, unlike the notes.</summary>
        public static AudioClip Skip => _skip != null ? _skip : (_skip = Create("Skip", 0.32f, t =>
        {
            // Phase of a sine whose pitch glides from 620 Hz down to 260 Hz.
            float glide = 0.3f;
            float phase = 2f * Mathf.PI * (620f * t - (620f - 260f) * Mathf.Min(t, glide) * Mathf.Min(t, glide) / (2f * glide));
            float air = (Random.value * 2f - 1f) * 0.12f;
            return (Mathf.Sin(phase) + air) * Mathf.Exp(-t * 9f) * 0.35f;
        }));

        /// <summary>Countdown 3, 2, 1: a short, soft beep.</summary>
        public static AudioClip Tick => _tick != null ? _tick : (_tick = Create("Tick", 0.16f, t =>
            Mathf.Sin(2f * Mathf.PI * 660f * t) * Mathf.Exp(-t * 22f) * 0.3f));

        /// <summary>The board arrives after a countdown: the same beep an octave up, held a little longer.</summary>
        public static AudioClip Start => _start != null ? _start : (_start = Create("Start", 0.5f, t =>
            (Mathf.Sin(2f * Mathf.PI * 1320f * t) + 0.3f * Mathf.Sin(2f * Mathf.PI * 660f * t)) * Mathf.Exp(-t * 7f) * 0.25f));

        /// <summary>Under the big burst: a soft low boom (falling sine plus a puff of noise).</summary>
        public static AudioClip Boom => _boom != null ? _boom : (_boom = Create("Boom", 0.7f, BoomSample));

        /// <summary>
        /// <paramref name="clip"/> played backwards and <paramref name="speed"/> times as fast, like a tape rewinding (an
        /// undone landing: the thud, the success chime, the boom). Null for a clip this class didn't make.
        /// </summary>
        public static AudioClip Reversed(AudioClip clip, float speed)
        {
            string key = clip.name + "@" + speed;
            if (ReversedClips.TryGetValue(key, out AudioClip reversed))
                return reversed;
            if (!Recipes.TryGetValue(clip.name, out var recipe))
                return null;
            reversed = Create(clip.name + " Reversed", recipe.Seconds / speed, t => recipe.Sample(t * speed), reversed: true);
            ReversedClips[key] = reversed;
            return reversed;
        }

        // Wooden bars, by RobotColor: how fast they fade, a higher partial and its strength, the knock of the mallet, and a level
        // that makes them equally loud.
        private static (float Decay, float Partial, float Strength, float Knock, float Level) Wood(RobotColor robot)
        {
            switch (robot)
            {
                case RobotColor.Red: return (9f, 3f, 0.45f, 0.22f, 1.1f);
                case RobotColor.Blue: return (4f, 2f, 0.4f, 0.1f, 0.85f);
                case RobotColor.Green: return (13f, 5.4f, 0.3f, 0.3f, 1.4f);
                default: return (5f, 4f, 0.3f, 0.16f, 0.9f);
            }
        }

        private static readonly AudioClip[] NoteClips = new AudioClip[4 * (BoardScale.Highest - BoardScale.LowestBass + 1)];
        private static int _warmed;

        /// <summary>One of the board's notes (<see cref="BoardScale"/>), in <paramref name="robot"/>'s own wooden sound.</summary>
        public static AudioClip Note(int note, RobotColor robot)
        {
            int index = NoteIndex(note, robot);
            if (NoteClips[index] != null)
                return NoteClips[index];
            float frequency = (float)BoardScale.Frequency(note);
            (float decay, float partial, float strength, float knock, float level) = Wood(robot);
            level = Level(level, frequency);
            return NoteClips[index] = Create("Note " + note + " " + robot, 0.7f, t => level * (
                Mathf.Sin(2f * Mathf.PI * frequency * t) * Mathf.Exp(-t * decay * (0.8f + frequency / 900f))
                + strength * Mathf.Sin(2f * Mathf.PI * frequency * partial * t) * Mathf.Exp(-t * 32f)
                + knock * (Random.value * 2f - 1f) * Mathf.Exp(-t * 260f)
                + 0.35f * Mathf.Sin(2f * Mathf.PI * 110f * t) * Mathf.Exp(-t * 45f)));
        }

        private static int NoteIndex(int note, RobotColor robot) => (note - BoardScale.LowestBass) * 4 + (int)robot;

        // High notes sound much louder than low ones at the same strength (at most what still doesn't distort).
        private static float Level(float level, float frequency) => 0.42f * Mathf.Min(1.6f, level * Mathf.Max(0.58f, 0.83f * Mathf.Pow(392f / frequency, 0.75f)));

        private static readonly AudioClip[] RingingClips = new AudioClip[NoteClips.Length];

        /// <summary>The same note left to sound on.</summary>
        public static AudioClip RingingNote(int note, RobotColor robot)
        {
            WarmRinging(note, robot);
            return RingingClips[NoteIndex(note, robot)];
        }

        /// <summary>Makes a ringing note ahead of time; false when it was there already.</summary>
        public static bool WarmRinging(int note, RobotColor robot)
        {
            int index = NoteIndex(note, robot);
            if (RingingClips[index] != null)
                return false;
            float frequency = (float)BoardScale.Frequency(note);
            (_, float partial, float strength, float knock, float level) = Wood(robot);
            level = Level(level, frequency);
            RingingClips[index] = Create("Ringing " + note + " " + robot, 2.6f, t => level * (
                Mathf.Sin(2f * Mathf.PI * frequency * t) * Mathf.Exp(-t * (1.5f + frequency / 1400f))
                + strength * Mathf.Sin(2f * Mathf.PI * frequency * partial * t) * Mathf.Exp(-t * 32f)
                + 0.12f * Mathf.Sin(4f * Mathf.PI * frequency * t) * Mathf.Exp(-t * 3f)
                + knock * (Random.value * 2f - 1f) * Mathf.Exp(-t * 260f)
                + 0.35f * Mathf.Sin(2f * Mathf.PI * 110f * t) * Mathf.Exp(-t * 45f)));
            return true;
        }

        public static bool IsNote(AudioClip clip) => System.Array.IndexOf(NoteClips, clip) >= 0;

        /// <summary>Makes one note a frame ahead of time: a long slide needs several at once, which would stutter.</summary>
        public static void WarmNotes()
        {
            if (_warmed >= 4 * (BoardScale.Highest - BoardScale.Lowest + 1))
                return;
            Note(BoardScale.Lowest + _warmed / 4, (RobotColor)(_warmed % 4));
            _warmed++;
        }

        private static float BoomSample(float t)
        {
            float pitch = Mathf.Lerp(110f, 45f, Mathf.Clamp01(t / 0.35f));
            float body = Mathf.Sin(2f * Mathf.PI * pitch * t) * Mathf.Exp(-t * 6f);
            float puff = (Random.value * 2f - 1f) * Mathf.Exp(-t * 18f) * 0.35f;
            return (body + puff) * 0.6f;
        }

        /// <summary>Reached the target, but not in fewer moves than the best: a low, falling "uh-uh".</summary>
        public static AudioClip NotShorter => _notShorter != null ? _notShorter : (_notShorter = Create("NotShorter", 0.45f, t =>
        {
            float first = Mathf.Sin(2f * Mathf.PI * 311f * t) * Mathf.Exp(-t * 12f) * Mathf.Clamp01((0.15f - t) / 0.03f);
            float local = t - 0.13f;
            float second = local >= 0f ? Mathf.Sin(2f * Mathf.PI * 233f * local) * Mathf.Exp(-local * 9f) : 0f;
            return (first + second) * 0.3f;
        }));

        // Sine notes starting <paramref name="gap"/> apart, each fading out at <paramref name="decay"/>.
        private static float Notes(float t, float gap, float decay, params float[] frequencies)
        {
            float sum = 0f;
            for (int i = 0; i < frequencies.Length; i++)
            {
                float local = t - i * gap;
                if (local < 0f)
                    break;
                sum += Mathf.Sin(2f * Mathf.PI * frequencies[i] * local) * Mathf.Exp(-local * decay);
            }
            return sum;
        }

        private static AudioClip Create(string name, float seconds, System.Func<float, float> sample, bool reversed = false)
        {
            if (!reversed)
                Recipes[name] = (seconds, sample);
            int count = Mathf.CeilToInt(seconds * Rate);
            var data = new float[count];
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)Rate;
                // A tiny fade-in so clips never pop, and a smooth fade over the last fifth so tails die out
                // gently instead of being cut.
                float fadeOut = Mathf.Clamp01((seconds - t) / (seconds * 0.2f));
                float fade = Mathf.Clamp01(t / 0.003f) * fadeOut * fadeOut;
                data[i] = Mathf.Clamp(sample(t) * fade, -1f, 1f);
            }
            if (reversed)
                System.Array.Reverse(data); // the fades swap ends too, so it still never pops
            AudioClip clip = AudioClip.Create(name, count, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
