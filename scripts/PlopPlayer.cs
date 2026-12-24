using System;
using Godot;

namespace GoodGulp;

/// <summary>Short synthesized plops: a falling-then-rising sine with a quick decay. Bigger toys sound lower.</summary>
public partial class PlopPlayer : AudioStreamPlayer
{
    private const int SampleRate = 22050;
    private const float Seconds = 0.16f;

    private AudioStreamWav _plop = null!;

    public bool Enabled { get; set; } = true;

    public override void _Ready()
    {
        _plop = Synthesize();
        Stream = _plop;
        VolumeDb = -14;
        MaxPolyphony = 6;
    }

    public void Play(int weight)
    {
        if (!Enabled)
            return;
        PitchScale = (float)GD.RandRange(0.94, 1.06) / Mathf.Pow(weight, 0.4f);
        Play();
    }

    private static AudioStreamWav Synthesize()
    {
        var samples = (int)(SampleRate * Seconds);
        var data = new byte[samples * 2];
        var phase = 0.0;
        for (var i = 0; i < samples; i++)
        {
            var t = i / (double)samples;
            var frequency = 620 - 380 * Math.Min(1, t * 3) + 260 * Math.Max(0, t - 0.35);
            phase += Math.Tau * frequency / SampleRate;
            var envelope = Math.Min(1, t * 25) * Math.Exp(-5 * t) * (1 - t);
            BitConverter.TryWriteBytes(data.AsSpan(i * 2), (short)(Math.Sin(phase) * envelope * 26000));
        }
        return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = SampleRate, Data = data };
    }
}
