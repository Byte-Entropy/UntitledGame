using System;
using System.Collections.Generic;
using Craftory.Simulation;
using Godot;

namespace Craftory.Audio;

public partial class IndustrialAudioManager : Node
{
    public static IndustrialAudioManager? Instance { get; private set; }

    private const int SampleRate = 16000;
    private const float MaxLoopDistance = 68.0f;

    private AudioStream _boilerLoop = null!;
    private AudioStream _minerLoop = null!;
    private AudioStream _turbineLoop = null!;
    private AudioStream _pumpLoop = null!;

    private AudioStreamWav _placeClank = null!;
    private AudioStreamWav _pipeFlush = null!;
    private AudioStreamWav _uiClick = null!;
    private AudioStreamWav _steamBoost = null!;
    private AudioStreamWav _dogBark = null!;
    private AudioStream _windLoop = null!;
    private AudioStreamWav _birdChirp = null!;
    private AudioStream _placeClankStream = null!;
    private AudioStream _pipeFlushStream = null!;
    private AudioStream _uiClickStream = null!;
    private AudioStream _steamBoostStream = null!;
    private AudioStream _dogBarkStream = null!;
    private AudioStream _animalHitStream = null!;

    private AudioStreamPlayer _sfxPlayer = null!;
    private AudioStreamPlayer _uiPlayer = null!;
    private AudioStreamPlayer _windPlayer = null!;
    private AudioStreamPlayer _birdPlayer = null!;
    private float _birdTimer = 5.5f;
    private readonly Dictionary<int, AudioStreamPlayer3D> _machinePlayers = new();

    public override void _Ready()
    {
        Instance = this;

        const string ovaniBase = "res://assets/external/Sound/Sound FX Starter Pack Vol. 1/";
        _boilerLoop = LoadExternalLoopOrFallback(ovaniBase + "Steampunk/Engine Loop.wav", BuildBoilerLoop());
        _minerLoop = LoadExternalLoopOrFallback(ovaniBase + "Steampunk/Mechanism Loop.wav", BuildMinerLoop());
        _turbineLoop = LoadExternalLoopOrFallback(ovaniBase + "Sci-Fi/Analog Shield Gen Loop.wav", BuildTurbineLoop());
        _pumpLoop = LoadExternalLoopOrFallback(ovaniBase + "Steampunk/Rails Loop.wav", BuildPumpLoop());

        _placeClank = BuildPlaceClank();
        _pipeFlush = BuildPipeFlush();
        _uiClick = BuildUiClick();
        _steamBoost = BuildSteamBoost();
        _dogBark = BuildDogBark();
        _windLoop = LoadExternalLoopOrFallback(ovaniBase + "Environment/Grassy Field Loop.wav", BuildWindAmbienceLoop());
        _birdChirp = BuildBirdChirp();

        _placeClankStream = LoadExternalOrFallback(ovaniBase + "Steampunk/Mechanism Open Close.wav", _placeClank);
        _pipeFlushStream = LoadExternalOrFallback(ovaniBase + "Steampunk/Steampunk Gas Ignite.wav", _pipeFlush);
        _uiClickStream = LoadExternalOrFallback(ovaniBase + "UI & Menus/Select.wav", _uiClick);
        _steamBoostStream = LoadExternalOrFallback(ovaniBase + "Steampunk/Steampunk Gas Ignite.wav", _steamBoost);
        _dogBarkStream = LoadExternalOrFallback(ovaniBase + "Community Requests/Dog Yap.wav", _dogBark);
        _animalHitStream = LoadExternalOrFallback(ovaniBase + "Community Requests/Animal Pain.wav", _placeClank);

        _sfxPlayer = new AudioStreamPlayer { Name = "IndustrialSfxPlayer", VolumeDb = -12.5f };
        AddChild(_sfxPlayer);

        _uiPlayer = new AudioStreamPlayer { Name = "IndustrialUiPlayer", VolumeDb = -14.5f };
        AddChild(_uiPlayer);

        _windPlayer = new AudioStreamPlayer { Name = "NatureWindAmbience", Stream = _windLoop, VolumeDb = -29.5f };
        AddChild(_windPlayer);
        _windPlayer.Play();

        _birdPlayer = new AudioStreamPlayer { Name = "NatureBirdChirp", Stream = _birdChirp, VolumeDb = -24.5f };
        AddChild(_birdPlayer);

        EnsureMasterBusCompressor();
    }

    private static void EnsureMasterBusCompressor()
    {
        int count = AudioServer.GetBusEffectCount(0);
        for (int i = 0; i < count; i++)
        {
            if (AudioServer.GetBusEffect(0, i) is AudioEffectCompressor) return;
        }
        AudioServer.AddBusEffect(0, new AudioEffectCompressor
        {
            Threshold = -14.0f,
            Ratio = 3.0f,
            AttackUs = 12000.0f,
            ReleaseMs = 140.0f,
            Gain = 1.5f
        });
    }

    public override void _Process(double delta)
    {
        if (GetTree().Paused) return;
        _birdTimer -= (float)delta;
        if (_birdTimer <= 0.0f)
        {
            _birdTimer = 6.5f + (float)Random.Shared.NextDouble() * 8.5f;
            _birdPlayer.PitchScale = 0.85f + (float)Random.Shared.NextDouble() * 0.35f;
            _birdPlayer.Play();
        }
    }

    public override void _ExitTree()
    {
        if (ReferenceEquals(Instance, this)) Instance = null;
    }

    public static void PlayPlaceClank() => Instance?.PlayOneShot(Instance._placeClankStream, -10.0f, 0.94f, 1.06f);

    public static void PlayPipeFlush() => Instance?.PlayOneShot(Instance._pipeFlushStream, -11.5f, 0.96f, 1.04f);

    public static void PlayUiClick() => Instance?.PlayUiOneShot(Instance._uiClickStream, -14.0f, 0.97f, 1.04f);

    public static void PlaySteamBoost() => Instance?.PlayOneShot(Instance._steamBoostStream, -9.5f, 0.95f, 1.08f);

    public static void PlayDogBark() => Instance?.PlayOneShot(Instance._dogBarkStream, -13.0f, 0.92f, 1.12f);

    public static void PlayAnimalHit() => Instance?.PlayOneShot(Instance._animalHitStream, -14.5f, 0.92f, 1.08f);

    private static AudioStream LoadExternalOrFallback(string path, AudioStream fallback)
    {
        if (ResourceLoader.Exists(path) && GD.Load<AudioStream>(path) is AudioStream ext) return ext;
        return fallback;
    }

    private static AudioStream LoadExternalLoopOrFallback(string path, AudioStream fallback)
    {
        if (ResourceLoader.Exists(path) && GD.Load<AudioStream>(path) is AudioStream ext)
        {
            if (ext is AudioStreamWav rawWav)
            {
                var wav = (AudioStreamWav)rawWav.Duplicate();
                wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
                wav.LoopBegin = 0;
                int totalFrames = (int)(wav.GetLength() * wav.MixRate);
                if (totalFrames > 0) wav.LoopEnd = totalFrames;
                return wav;
            }
            return ext;
        }
        return fallback;
    }

    private void PlayOneShot(AudioStream stream, float volDb, float pMin, float pMax)
    {
        _sfxPlayer.Stream = stream;
        _sfxPlayer.VolumeDb = volDb;
        _sfxPlayer.PitchScale = pMin + (float)Random.Shared.NextDouble() * (pMax - pMin);
        _sfxPlayer.Play();
    }

    private void PlayUiOneShot(AudioStream stream, float volDb, float pMin, float pMax)
    {
        _uiPlayer.Stream = stream;
        _uiPlayer.VolumeDb = volDb;
        _uiPlayer.PitchScale = pMin + (float)Random.Shared.NextDouble() * (pMax - pMin);
        _uiPlayer.Play();
    }

    public void SyncMachineLoop(int machineId, MachineKind kind, Vector3 worldPos, bool working, float distSq)
    {
        bool shouldPlay = working && distSq <= MaxLoopDistance * MaxLoopDistance && HasLoopFor(kind);
        if (!shouldPlay)
        {
            if (_machinePlayers.TryGetValue(machineId, out AudioStreamPlayer3D? existing) && existing.Playing)
            {
                existing.Stop();
            }
            return;
        }

        if (!_machinePlayers.TryGetValue(machineId, out AudioStreamPlayer3D? player) || !IsInstanceValid(player))
        {
            player = new AudioStreamPlayer3D
            {
                Name = $"MachineLoop_{machineId}",
                Stream = GetLoopFor(kind),
                MaxDistance = 72.0f,
                UnitSize = 18.0f,
                VolumeDb = -13.5f,
                MaxDb = -11.5f,
                AttenuationFilterCutoffHz = 3600.0f,
                AttenuationFilterDb = -14.0f,
                AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance
            };
            AddChild(player);
            _machinePlayers[machineId] = player;
        }

        player.GlobalPosition = worldPos + Vector3.Up * 1.8f;
        if (!player.Playing)
        {
            player.PitchScale = 0.96f + (machineId % 7) * 0.014f;
            player.Play();
        }
    }

    public void RemoveMachineLoop(int machineId)
    {
        if (_machinePlayers.TryGetValue(machineId, out AudioStreamPlayer3D? p))
        {
            if (IsInstanceValid(p)) p.QueueFree();
            _machinePlayers.Remove(machineId);
        }
    }

    private static bool HasLoopFor(MachineKind kind) => kind switch
    {
        MachineKind.WaterBoiler or MachineKind.ManualBloomery or MachineKind.Smelter => true,
        MachineKind.SteamMiner or MachineKind.ElectricMiner or MachineKind.LaserOpticMiner => true,
        MachineKind.SteamTurbine or MachineKind.ChemicalReactor or MachineKind.PcbAssembler => true,
        MachineKind.WaterPump => true,
        _ => false
    };

    private AudioStream GetLoopFor(MachineKind kind) => kind switch
    {
        MachineKind.WaterBoiler or MachineKind.ManualBloomery or MachineKind.Smelter => _boilerLoop,
        MachineKind.SteamMiner or MachineKind.ElectricMiner or MachineKind.LaserOpticMiner => _minerLoop,
        MachineKind.WaterPump => _pumpLoop,
        _ => _turbineLoop
    };

    private static AudioStreamWav BuildBoilerLoop()
    {
        int count = SampleRate * 2;
        byte[] data = new byte[count * 2];
        var rng = new Random(101);
        float lp = 0.0f;
        float hpPrev = 0.0f;
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)SampleRate;
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (n - lp) * 0.16f;
            float hiss = (lp - hpPrev) * 0.55f;
            hpPrev = lp * 0.72f;
            float rumble = Mathf.Sin(t * Mathf.Tau * 56.0f) * 0.22f + Mathf.Sin(t * Mathf.Tau * 112.0f) * 0.10f;
            float s = Mathf.Clamp((hiss + rumble) * 0.42f, -1.0f, 1.0f);
            WriteSample(data, i, s);
        }
        return WrapWav(data, loop: true);
    }

    private static AudioStreamWav BuildMinerLoop()
    {
        int count = SampleRate * 2;
        byte[] data = new byte[count * 2];
        var rng = new Random(202);
        float lp = 0.0f;
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)SampleRate;
            float beat = (t * 3.5f) % 1.0f;
            float env = Mathf.Exp(-beat * 6.5f);
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (n - lp) * 0.24f;
            float thump = Mathf.Sin(t * Mathf.Tau * 84.0f) * env * 0.48f;
            float chug = lp * env * 0.42f + Mathf.Sin(t * Mathf.Tau * 145.0f) * 0.08f;
            float s = Mathf.Clamp((thump + chug) * 0.50f, -1.0f, 1.0f);
            WriteSample(data, i, s);
        }
        return WrapWav(data, loop: true);
    }

    private static AudioStreamWav BuildTurbineLoop()
    {
        int count = SampleRate * 2;
        byte[] data = new byte[count * 2];
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)SampleRate;
            float flutter = 0.88f + 0.12f * Mathf.Sin(t * Mathf.Tau * 4.0f);
            float h = Mathf.Sin(t * Mathf.Tau * 110.0f) * 0.34f
                    + Mathf.Sin(t * Mathf.Tau * 220.0f) * 0.16f
                    + Mathf.Sin(t * Mathf.Tau * 330.0f) * 0.07f;
            float s = Mathf.Clamp(h * flutter * 0.42f, -1.0f, 1.0f);
            WriteSample(data, i, s);
        }
        return WrapWav(data, loop: true);
    }

    private static AudioStreamWav BuildPumpLoop()
    {
        int count = SampleRate * 2;
        byte[] data = new byte[count * 2];
        var rng = new Random(404);
        float lp = 0.0f;
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)SampleRate;
            float beat = (t * 1.5f) % 1.0f;
            float clunkEnv = Mathf.Exp(-beat * 14.0f);
            float sloshEnv = Mathf.Sin(beat * Mathf.Pi);
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (n - lp) * 0.12f;
            float clunk = Mathf.Sin(t * Mathf.Tau * 132.0f) * clunkEnv * 0.44f;
            float slosh = lp * sloshEnv * 0.36f;
            float s = Mathf.Clamp((clunk + slosh) * 0.48f, -1.0f, 1.0f);
            WriteSample(data, i, s);
        }
        return WrapWav(data, loop: true);
    }

    private static AudioStreamWav BuildPlaceClank()
    {
        int count = (int)(SampleRate * 0.18f);
        byte[] data = new byte[count * 2];
        var rng = new Random(505);
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)SampleRate;
            float env = Mathf.Exp(-t * 24.0f);
            float clang = Mathf.Sin(t * Mathf.Tau * 260.0f) * 0.38f
                        + Mathf.Sin(t * Mathf.Tau * 610.0f) * 0.24f
                        + Mathf.Sin(t * Mathf.Tau * 1080.0f) * 0.14f;
            float grit = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.22f * Mathf.Exp(-t * 48.0f);
            float s = Mathf.Clamp((clang + grit) * env * 0.75f, -1.0f, 1.0f);
            WriteSample(data, i, s);
        }
        return WrapWav(data, loop: false);
    }

    private static AudioStreamWav BuildPipeFlush()
    {
        int count = (int)(SampleRate * 0.42f);
        byte[] data = new byte[count * 2];
        var rng = new Random(606);
        float lp = 0.0f;
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)SampleRate;
            float env = Mathf.Sin(Mathf.Min(1.0f, t / 0.06f) * Mathf.Pi * 0.5f) * Mathf.Exp(-t * 5.5f);
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (n - lp) * Mathf.Lerp(0.35f, 0.10f, t / 0.42f);
            float s = Mathf.Clamp(lp * env * 0.72f, -1.0f, 1.0f);
            WriteSample(data, i, s);
        }
        return WrapWav(data, loop: false);
    }

    private static AudioStreamWav BuildUiClick()
    {
        int count = (int)(SampleRate * 0.035f);
        byte[] data = new byte[count * 2];
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)SampleRate;
            float env = Mathf.Exp(-t * 110.0f);
            float tone = Mathf.Sin(t * Mathf.Tau * 920.0f) * 0.45f + Mathf.Sin(t * Mathf.Tau * 1840.0f) * 0.28f;
            WriteSample(data, i, Mathf.Clamp(tone * env * 0.7f, -1.0f, 1.0f));
        }
        return WrapWav(data, loop: false);
    }

    private static AudioStreamWav BuildSteamBoost()
    {
        int count = (int)(SampleRate * 0.36f);
        byte[] data = new byte[count * 2];
        var rng = new Random(707);
        float lp = 0.0f;
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)SampleRate;
            float env = Mathf.Sin(Mathf.Min(1.0f, t / 0.05f) * Mathf.Pi * 0.5f) * Mathf.Exp(-t * 6.0f);
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (n - lp) * 0.30f;
            float whoosh = lp * 0.65f + Mathf.Sin(t * Mathf.Tau * (180.0f + t * 420.0f)) * 0.20f;
            WriteSample(data, i, Mathf.Clamp(whoosh * env * 0.75f, -1.0f, 1.0f));
        }
        return WrapWav(data, loop: false);
    }

    private static AudioStreamWav BuildWindAmbienceLoop()
    {
        int count = SampleRate * 4;
        byte[] data = new byte[count * 2];
        var rng = new Random(808);
        float lp1 = 0.0f;
        float lp2 = 0.0f;
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)SampleRate;
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            float swell = 0.55f + 0.45f * Mathf.Sin(t * Mathf.Tau * 0.25f);
            float cutoff = 0.025f + swell * 0.035f;
            lp1 += (n - lp1) * cutoff;
            lp2 += (lp1 - lp2) * 0.08f;
            WriteSample(data, i, Mathf.Clamp(lp2 * 2.4f * swell, -1.0f, 1.0f));
        }
        return WrapWav(data, loop: true);
    }

    private static AudioStreamWav BuildDogBark()
    {
        int count = (int)(SampleRate * 0.22f);
        byte[] data = new byte[count * 2];
        var rng = new Random(909);
        float lp = 0.0f;
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)SampleRate;
            float u = t / 0.22f;
            float env = Mathf.Sin(Mathf.Min(1.0f, u / 0.18f) * Mathf.Pi * 0.5f) * Mathf.Exp(-u * 4.2f);
            float freq = Mathf.Lerp(540.0f, 240.0f, u);
            float n = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (n - lp) * 0.22f;
            float voice = (Mathf.Sin(t * Mathf.Tau * freq) * 0.52f + Mathf.Sin(t * Mathf.Tau * freq * 1.98f) * 0.24f + lp * 0.30f);
            WriteSample(data, i, Mathf.Clamp(voice * env * 0.78f, -1.0f, 1.0f));
        }
        return WrapWav(data, loop: false);
    }

    private static AudioStreamWav BuildBirdChirp()
    {
        int count = (int)(SampleRate * 0.34f);
        byte[] data = new byte[count * 2];
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)SampleRate;
            float s = 0.0f;
            if (t < 0.11f)
            {
                float u = t / 0.11f;
                float env = Mathf.Sin(u * Mathf.Pi);
                float freq = Mathf.Lerp(2450.0f, 3350.0f, u);
                s = Mathf.Sin(t * Mathf.Tau * freq) * env * 0.38f;
            }
            else if (t > 0.16f && t < 0.30f)
            {
                float u = (t - 0.16f) / 0.14f;
                float env = Mathf.Sin(u * Mathf.Pi);
                float freq = Mathf.Lerp(3200.0f, 2250.0f, u) + Mathf.Sin(u * Mathf.Tau * 3.0f) * 140.0f;
                s = Mathf.Sin(t * Mathf.Tau * freq) * env * 0.34f;
            }
            WriteSample(data, i, Mathf.Clamp(s, -1.0f, 1.0f));
        }
        return WrapWav(data, loop: false);
    }

    private static void WriteSample(byte[] data, int index, float sample)
    {
        short pcm = (short)Mathf.Clamp(sample * 32767.0f, -32768.0f, 32767.0f);
        int bi = index * 2;
        data[bi] = (byte)(pcm & 0xFF);
        data[bi + 1] = (byte)((pcm >> 8) & 0xFF);
    }

    private static AudioStreamWav WrapWav(byte[] data, bool loop)
    {
        return new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = SampleRate,
            Stereo = false,
            LoopMode = loop ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled,
            LoopEnd = data.Length / 2,
            Data = data
        };
    }
}
