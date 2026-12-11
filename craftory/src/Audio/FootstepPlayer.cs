using System;
using System.Collections.Generic;
using Craftory.Simulation;
using Godot;

namespace Craftory.Audio;

public partial class FootstepPlayer : Node
{
    [Export] public float VolumeDb { get; set; } = -6.0f;
    [Export] public float PitchJitter { get; set; } = 0.06f;

    private AudioStreamPlayer _stepPlayer = null!;
    private AudioStreamPlayer _sfxPlayer = null!;
    private AudioStream[] _plainsClips = Array.Empty<AudioStream>();
    private AudioStream[] _mountainClips = Array.Empty<AudioStream>();
    private AudioStream[] _saltClips = Array.Empty<AudioStream>();
    private AudioStream[] _volcanicClips = Array.Empty<AudioStream>();
    private AudioStream? _doubleJumpClip;
    private int _lastIndex = -1;

    public override void _Ready()
    {
        _stepPlayer = new AudioStreamPlayer
        {
            Name = "FootstepAudioStreamPlayer",
            VolumeDb = VolumeDb
        };
        AddChild(_stepPlayer);

        _sfxPlayer = new AudioStreamPlayer
        {
            Name = "MovementSfxPlayer",
            VolumeDb = VolumeDb
        };
        AddChild(_sfxPlayer);

        _plainsClips = LoadClipBank("plains", 4);
        _mountainClips = LoadClipBank("mountains", 4);
        _saltClips = LoadClipBank("saltflats", 4);
        _volcanicClips = LoadClipBank("volcanic", 4);

        const string djPath = "res://assets/audio/footsteps/double_jump.wav";
        if (ResourceLoader.Exists(djPath))
        {
            _doubleJumpClip = GD.Load<AudioStream>(djPath);
        }
    }

    public void PlayStep(TerrainBiome biome, bool isLanding = false)
    {
        AudioStream[] bank = biome switch
        {
            TerrainBiome.Mountains => _mountainClips,
            TerrainBiome.SaltFlats => _saltClips,
            TerrainBiome.Volcanic => _volcanicClips,
            _ => _plainsClips
        };

        if (bank.Length == 0) bank = _plainsClips;
        if (bank.Length == 0) return;

        int index = PickNonRepeatingIndex(bank.Length);
        _stepPlayer.Stream = bank[index];

        float jitter = (float)(Random.Shared.NextDouble() * 2.0 - 1.0) * PitchJitter;
        _stepPlayer.PitchScale = isLanding ? 0.88f + jitter * 0.5f : 1.0f + jitter;
        _stepPlayer.VolumeDb = isLanding ? VolumeDb + 2.5f : VolumeDb;
        _stepPlayer.Play();
    }

    public void PlayDoubleJump()
    {
        if (_doubleJumpClip == null) return;

        float jitter = (float)(Random.Shared.NextDouble() * 2.0 - 1.0) * 0.04f;
        _sfxPlayer.Stream = _doubleJumpClip;
        _sfxPlayer.PitchScale = 1.0f + jitter;
        _sfxPlayer.VolumeDb = VolumeDb + 1.0f;
        _sfxPlayer.Play();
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
