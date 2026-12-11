using System;
using System.Collections.Generic;
using Craftory.Simulation;
using Godot;

namespace Craftory.Audio;

public partial class FootstepPlayer : Node
{
    [Export] public float VolumeDb { get; set; } = -6.0f;
    [Export] public float PitchJitter { get; set; } = 0.06f;

    private AudioStreamPlayer _player = null!;
    private AudioStream[] _plainsClips = Array.Empty<AudioStream>();
    private AudioStream[] _mountainClips = Array.Empty<AudioStream>();
    private int _lastIndex = -1;

    public override void _Ready()
    {
        _player = new AudioStreamPlayer
        {
            Name = "FootstepAudioStreamPlayer",
            VolumeDb = VolumeDb
        };
        AddChild(_player);

        _plainsClips = LoadClipBank("plains", 4);
        _mountainClips = LoadClipBank("mountains", 4);
    }

    public void PlayStep(TerrainBiome biome, bool isLanding = false)
    {
        AudioStream[] bank = biome == TerrainBiome.Rock && _mountainClips.Length > 0
            ? _mountainClips
            : _plainsClips;

        if (bank.Length == 0) return;

        int index = PickNonRepeatingIndex(bank.Length);
        _player.Stream = bank[index];

        float jitter = (float)(Random.Shared.NextDouble() * 2.0 - 1.0) * PitchJitter;
        _player.PitchScale = isLanding ? 0.88f + jitter * 0.5f : 1.0f + jitter;
        _player.VolumeDb = isLanding ? VolumeDb + 2.5f : VolumeDb;
        _player.Play();
    }

    private int PickNonRepeatingIndex(int count)
    {
        if (count <= 1) return 0;

        int idx = Random.Shared.Next(count);
        if (idx == _lastIndex)
        {
            idx = (idx + 1) % count;
        }
        _lastIndex = idx;
        return idx;
    }

    private static AudioStream[] LoadClipBank(string prefix, int count)
    {
        var list = new List<AudioStream>(count);
        for (int i = 1; i <= count; i++)
        {
            string path = $"res://assets/audio/footsteps/{prefix}_step_{i}.wav";
            if (ResourceLoader.Exists(path))
            {
                var stream = GD.Load<AudioStream>(path);
                if (stream != null)
                {
                    list.Add(stream);
                }
            }
        }
        return list.ToArray();
    }
}
