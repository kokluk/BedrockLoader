using System.Runtime.InteropServices;
using System.Text;

namespace KoklukBedrockModloader;

public sealed partial class MainForm
{
    internal enum ClickSound { Button, Tab, On, Off, Launch }

    static bool clickSoundsEnabled;
    static readonly Dictionary<ClickSound, byte[]> ClickWaves = [];

    [DllImport("winmm.dll", EntryPoint = "PlaySoundW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool PlayWave(nint wave, nint module, uint flags);

    static void PlayClick(ClickSound sound) { if (clickSoundsEnabled) PlayClickSample(sound); }

    static void PlayClickSample(ClickSound sound)
    {
        if (!ClickWaves.TryGetValue(sound, out var wave)) ClickWaves[sound] = wave = CreateClickWave(sound);
        // Asynchronous playback from memory; the buffer is pinned and kept for the life of the app.
        PlayWave(Marshal.UnsafeAddrOfPinnedArrayElement(wave, 0), 0, 0x0007);
    }

    // The game's own sounds belong to Mojang, so these are generated: a short wooden tick for every control,
    // a rising or falling pair for switches and three soft notes for the PLAY button.
    internal static byte[] CreateClickWave(ClickSound sound)
    {
        var (seconds, peak, voice) = sound switch
        {
            ClickSound.Tab => (.05, .20, t => Tick(t, 1.35)),
            ClickSound.On => (.13, .24, t => Tick(t, 1) + Tick(t - .055, 1.5)),
            ClickSound.Off => (.13, .24, t => Tick(t, 1.5) + Tick(t - .055, 1)),
            ClickSound.Launch => (.55, .30, t => 1.2 * Tick(t, .8) + Note(t - .02, 392) + Note(t - .09, 523.25) + Note(t - .16, 783.99)),
            _ => (.07, .30, (Func<double, double>)(t => Tick(t, 1)))
        };
        const int sampleRate = 44100;
        int samples = (int)(sampleRate * seconds);
        var values = new double[samples];
        for (int i = 0; i < samples; i++)
            // The last few milliseconds fade out so the sound never ends in a crackle.
            values[i] = voice(i / (double)sampleRate) * Math.Min(1, (samples - 1 - i) / 220d);
        double gain = peak * short.MaxValue / values.Max(value => Math.Abs(value));

        using var wave = new MemoryStream();
        using (var writer = new BinaryWriter(wave, Encoding.ASCII, leaveOpen: true))
        {
            writer.Write("RIFF"u8); writer.Write(36 + samples * 2); writer.Write("WAVEfmt "u8);
            writer.Write(16); writer.Write((short)1); writer.Write((short)1); writer.Write(sampleRate);
            writer.Write(sampleRate * 2); writer.Write((short)2); writer.Write((short)16);
            writer.Write("data"u8); writer.Write(samples * 2);
            foreach (double value in values) writer.Write((short)(value * gain));
        }
        var pinned = GC.AllocateUninitializedArray<byte>((int)wave.Length, pinned: true);
        wave.GetBuffer().AsSpan(0, pinned.Length).CopyTo(pinned);
        return pinned;

        static double Tick(double t, double pitch) => t < 0 ? 0 : Math.Min(1, t / .0006) *
            (.55 * Math.Sin(Math.Tau * 640 * pitch * t) * Math.Exp(-t * 130) +
             .45 * Math.Sin(Math.Tau * 1370 * pitch * t) * Math.Exp(-t * 240) +
             .30 * Math.Sin(Math.Tau * 3100 * pitch * t) * Math.Exp(-t * 700));
        static double Note(double t, double frequency) => t < 0 ? 0 : .5 * Math.Min(1, t / .004) * Math.Exp(-t * 9) *
            (Math.Sin(Math.Tau * frequency * t) + .3 * Math.Sin(Math.Tau * frequency * 2 * t) * Math.Exp(-t * 12));
    }
}
