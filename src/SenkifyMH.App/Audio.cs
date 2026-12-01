using System;
using System.IO;
using System.Windows.Threading;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using NAudio.Vorbis;

namespace SenkifyMH.App;

internal sealed class Audio(Dispatcher dispatcher) : IDisposable
{
    private WaveStream? reader;
    private WaveOutEvent? output;
    private SampleChannel? samples;
    private double volume = .7;
    private bool active;
    public event Action<Exception?>? Finished;
    public double Duration => reader?.TotalTime.TotalSeconds ?? 0;
    public double Position => reader?.CurrentTime.TotalSeconds ?? 0;
    public bool Playing => output?.PlaybackState == PlaybackState.Playing;
    public double Volume { get => volume; set { volume = Math.Clamp(value, 0, 1); if (samples is not null) samples.Volume = (float)volume; } }

    public void Open(string path, double position, int device, bool play)
    {
        Dispose();
        try
        {
            reader = Path.GetExtension(path).ToLowerInvariant() switch
            {
                ".ogg" => new VorbisWaveReader(path),
                ".wav" or ".mp3" => new AudioFileReader(path),
                _ => new MediaFoundationReader(path)
            };
            output = new WaveOutEvent { DeviceNumber = device, DesiredLatency = 160 };
            samples = new SampleChannel(reader) { Volume = (float)volume };
            output.Init(samples.ToWaveProvider());
            output.PlaybackStopped += OnStopped;
            Seek(position);
            if (play) Play();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private void OnStopped(object? sender, StoppedEventArgs args) => dispatcher.BeginInvoke(() =>
    {
        if (ReferenceEquals(sender, output) && active) { active = false; Finished?.Invoke(args.Exception); }
    });

    public void Seek(double seconds)
    {
        if (reader is null) return;
        var playing = Playing;
        if (playing) output!.Pause();
        reader.CurrentTime = TimeSpan.FromSeconds(Math.Clamp(seconds, 0, Duration));
        if (playing) output!.Play();
    }

    public void Play() { if (output is not null) { active = true; output.Play(); } }
    public void Pause() => output?.Pause();

    public void Dispose()
    {
        active = false;
        if (output is not null)
        {
            output.PlaybackStopped -= OnStopped;
            output.Dispose();
            output = null;
        }
        reader?.Dispose();
        reader = null;
        samples = null;
    }
}
