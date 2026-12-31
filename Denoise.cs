using System;

namespace Clipper
{
    class Denoiser
    {
        const int Size = 512, Hop = 256, Bins = 257;
        static readonly float[] window = new float[Size], cosine = new float[Size / 2], sine = new float[Size / 2];
        static readonly int[] reverse = new int[Size];

        float[] last = new float[Hop], fresh = new float[Hop], tail = new float[Hop], ready = new float[Hop * 2];
        float[] real = new float[Size], imaginary = new float[Size], smooth = new float[Bins], noise = new float[Bins], gain = new float[Bins], raw = new float[Bins];
        int filled, head, count = Hop, frames, hold, echo;
        float gate = 1, before, spike;
        Voice voice;

        static Denoiser()
        {
            for (int i = 0; i < Size; i++)
            {
                window[i] = (float)Math.Sin(Math.PI * (i + 0.5) / Size);
                int bits = 0;
                for (int shift = 0; (1 << shift) < Size; shift++)
                    bits |= ((i >> shift) & 1) << (8 - shift);
                reverse[i] = bits;
            }
            for (int i = 0; i < Size / 2; i++)
            {
                cosine[i] = (float)Math.Cos(2 * Math.PI * i / Size);
                sine[i] = (float)Math.Sin(2 * Math.PI * i / Size);
            }
        }

        public void Reset()
        {
            Array.Clear(last, 0, Hop);
            Array.Clear(fresh, 0, Hop);
            Array.Clear(tail, 0, Hop);
            Array.Clear(ready, 0, ready.Length);
            Array.Clear(smooth, 0, Bins);
            Array.Clear(noise, 0, Bins);
            for (int k = 0; k < Bins; k++)
                gain[k] = 1;
            filled = 0;
            head = 0;
            count = Hop;
            frames = 0;
            hold = 0;
            echo = 0;
            gate = 1;
            before = 0;
            spike = 0;
        }

        public Denoiser()
        {
            Reset();
        }

        void Transform(bool inverse)
        {
            for (int i = 0; i < Size; i++)
            {
                int j = reverse[i];
                if (j > i)
                {
                    float swap = real[i];
                    real[i] = real[j];
                    real[j] = swap;
                    swap = imaginary[i];
                    imaginary[i] = imaginary[j];
                    imaginary[j] = swap;
                }
            }
            for (int length = 2; length <= Size; length <<= 1)
            {
                int half = length / 2, step = Size / length;
                for (int start = 0; start < Size; start += length)
                    for (int k = 0; k < half; k++)
                    {
                        float c = cosine[k * step], s = inverse ? sine[k * step] : -sine[k * step];
                        int a = start + k, b = a + half;
                        float tr = real[b] * c - imaginary[b] * s, ti = real[b] * s + imaginary[b] * c;
                        real[b] = real[a] - tr;
                        imaginary[b] = imaginary[a] - ti;
                        real[a] += tr;
                        imaginary[a] += ti;
                    }
            }
        }

        void Frame(float strength)
        {
            for (int i = 0; i < Hop; i++)
            {
                real[i] = last[i] * window[i];
                real[Hop + i] = fresh[i] * window[Hop + i];
            }
            Array.Clear(imaginary, 0, Size);
            Transform(false);
            float over = 1 + 2 * strength, floor = 0.5f - 0.42f * strength;
            for (int k = 0; k < Bins; k++)
            {
                float power = real[k] * real[k] + imaginary[k] * imaginary[k];
                smooth[k] = frames == 0 ? power : smooth[k] * 0.85f + power * 0.15f;
                noise[k] = frames == 0 || smooth[k] < noise[k] ? smooth[k] : noise[k] * 1.0015f;
                raw[k] = power < 1e-12f ? floor : Math.Max(floor, 1 - over * 1.5f * noise[k] / power);
            }
            frames++;
            float low = 0, lowQuiet = 0, total = 0, totalQuiet = 0;
            for (int k = 1; k < 140; k++)
            {
                float power = real[k] * real[k] + imaginary[k] * imaginary[k];
                total += power;
                totalQuiet += noise[k];
                if (k < 12)
                {
                    low += power;
                    lowQuiet += noise[k];
                }
            }
            bool click = false;
            if (total > before * 4 && total > totalQuiet * 8)
            {
                click = true;
                spike = total;
                echo = 3;
            }
            else if (echo > 0)
            {
                echo--;
                click = echo > 0 || total < spike * 0.3f;
            }
            before = total;
            if (low > lowQuiet * 5 && !click)
                hold = 25;
            else if (hold > 0)
                hold--;
            float shut = (float)Math.Pow(10, -1.75 * strength), thud = click ? (float)Math.Pow(10, -3 * strength) : 1;
            gate = (hold > 0 ? 1 : gate * 0.85f + shut * 0.15f) * thud;
            for (int k = 0; k < Bins; k++)
            {
                float wanted = (raw[Math.Max(0, k - 1)] + 2 * raw[k] + raw[Math.Min(Bins - 1, k + 1)]) / 4;
                gain[k] = wanted > gain[k] ? wanted : gain[k] * 0.5f + wanted * 0.5f;
                real[k] *= gain[k] * gate;
                imaginary[k] *= gain[k] * gate;
                if (k > 0 && k < Size / 2)
                {
                    real[Size - k] = real[k];
                    imaginary[Size - k] = -imaginary[k];
                }
            }
            Transform(true);
            for (int i = 0; i < Hop; i++)
            {
                ready[(head + count + i) % ready.Length] = tail[i] + real[i] / Size * window[i];
                tail[i] = real[Hop + i] / Size * window[Hop + i];
            }
            count += Hop;
            Array.Copy(fresh, last, Hop);
            filled = 0;
        }

        public void Process(short[] samples, int channel, int percent)
        {
            if (percent <= 0)
            {
                if (frames > 0)
                    Reset();
                return;
            }
            Neural.Prepare();
            float strength = Math.Min(100, percent) / 100f;
            for (int i = channel; i < samples.Length; i += 2)
            {
                fresh[filled++] = samples[i] / 32768f;
                float produced = count > 0 ? ready[head] : 0;
                if (count > 0)
                {
                    head = (head + 1) % ready.Length;
                    count--;
                }
                samples[i] = (short)Math.Max(short.MinValue, Math.Min(short.MaxValue, produced * 32768f));
                if (filled == Hop)
                    Frame(strength);
            }
            if (Neural.Ready)
                (voice = voice ?? new Voice()).Process(samples, channel, Math.Min(1f, percent / 60f));
        }
    }
}
