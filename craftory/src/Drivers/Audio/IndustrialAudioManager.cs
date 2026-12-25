using System;
using System.Collections.Generic;
using Craftory.Simulation;
using Godot;

namespace Craftory.Audio;

/*
 * Central audio singleton for factory machine 3D loops, nature ambience (wind/birds),
 * and one-shot industrial/UI/companion SFX. Prefers external WAV assets and falls back
 * to procedurally synthesized 16 kHz PCM clips.
 */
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
    private AudioStream _notificationStream = null!;
    private AudioStream _taskCompleteStream = null!;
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

    /*
     * Initializes the singleton, loads external audio packs with procedural fallbacks,
     * spawns dedicated SFX/UI/ambience AudioStreamPlayers, and attaches a master compressor.
     */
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
        _notificationStream = LoadExternalOrFallback("res://assets/audio/sfx/notification.wav", _uiClick);
        _taskCompleteStream = LoadExternalOrFallback("res://assets/audio/sfx/task_complete.wav", _uiClick);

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

    /*
     * Adds an AudioEffectCompressor to the Master bus (index 0) if one is not already present,
     * preventing clipping when many nearby 3D machine loops overlap.
     */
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

    /*
     * Advances the ambient bird-chirp countdown and plays a pitch-varied chirp every 6.5-15s
     * while the game is unpaused.
     */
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

    /*
     * Clears the static Instance reference when this node leaves the scene tree.
     */
    public override void _ExitTree()
    {
        if (ReferenceEquals(Instance, this)) Instance = null;
    }

    /*
     * Plays the metallic placement clank SFX; called by BuildController when placing buildings.
     */
    public static void PlayPlaceClank() => Instance?.PlayOneShot(Instance._placeClankStream, -10.0f, 0.94f, 1.06f);

    /*
     * Plays the pressurized pipe flush SFX; called when flushing or connecting fluid pipes.
     */
    public static void PlayPipeFlush() => Instance?.PlayOneShot(Instance._pipeFlushStream, -11.5f, 0.96f, 1.04f);

    /*
     * Plays a crisp UI click on the dedicated UI player; called by HUD/menu buttons.
     */
    public static void PlayUiClick() => Instance?.PlayUiOneShot(Instance._uiClickStream, -14.0f, 0.97f, 1.04f);

    /*
     * Plays the steam-boost whoosh SFX; called by PlayerController.SuitAbilities on jet/steam boost.
     */
    public static void PlaySteamBoost() => Instance?.PlayOneShot(Instance._steamBoostStream, -9.5f, 0.95f, 1.08f);

    /*
     * Plays a companion dog bark SFX; called by the pet dog controller.
     */
    public static void PlayDogBark() => Instance?.PlayOneShot(Instance._dogBarkStream, -13.0f, 0.92f, 1.12f);

    /*
     * Plays a notification chirp SFX; called when a notification is received.
     */
    public static void PlayNotificationChirp() => Instance?.PlayUiOneShot(Instance._notificationStream, -12.0f, 0.98f, 1.03f);

    /*
     * Plays a task complete SFX; called when a task is completed.
     */
    public static void PlayTaskComplete() => Instance?.PlayUiOneShot(Instance._taskCompleteStream, -11.0f, 0.98f, 1.02f);

    /*
     * Plays an animal impact/pain SFX; called when wildlife takes melee or projectile damage.
     */
    public static void PlayAnimalHit() => Instance?.PlayOneShot(Instance._animalHitStream, -14.5f, 0.92f, 1.08f);

    /*
     * Plays an animal impact/pain SFX modulated by a species base pitch multiplier,
     * volume in dB, and a relative per-call pitch jitter (e.g., 0.08f = +/-8%).
     */
    public static void PlayAnimalHit(float basePitch, float volumeDb = -14.5f, float jitter = 0.08f)
    {
        float minPitch = Mathf.Max(0.25f, basePitch * (1.0f - jitter));
        float maxPitch = Mathf.Min(3.0f, basePitch * (1.0f + jitter));
        Instance?.PlayOneShot(Instance._animalHitStream, volumeDb, minPitch, maxPitch);
    }

    /*
     * Loads an external AudioStream from path if present, otherwise returns the procedural fallback.
     */
    private static AudioStream LoadExternalOrFallback(string path, AudioStream fallback)
    {
        if (ResourceLoader.Exists(path) && GD.Load<AudioStream>(path) is AudioStream ext) return ext;
        return fallback;
    }

    /*
     * Loads an external AudioStream and forces forward looping on duplicated WAVs;
     * falls back to the procedural loop if the asset does not exist.
     */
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

    /*
     * Plays a world/gameplay one-shot clip on _sfxPlayer with a randomized pitch in [pMin, pMax].
     */
    private void PlayOneShot(AudioStream stream, float volDb, float pMin, float pMax)
    {
        _sfxPlayer.Stream = stream;
        _sfxPlayer.VolumeDb = volDb;
        _sfxPlayer.PitchScale = pMin + (float)Random.Shared.NextDouble() * (pMax - pMin);
        _sfxPlayer.Play();
    }

    /*
     * Plays a menu/HUD one-shot clip on _uiPlayer so UI clicks never interrupt gameplay SFX.
     */
    private void PlayUiOneShot(AudioStream stream, float volDb, float pMin, float pMax)
    {
        _uiPlayer.Stream = stream;
        _uiPlayer.VolumeDb = volDb;
        _uiPlayer.PitchScale = pMin + (float)Random.Shared.NextDouble() * (pMax - pMin);
        _uiPlayer.Play();
    }

    /*
     * Creates, positions, starts, or stops a 3D spatialized AudioStreamPlayer3D for a factory machine
     * based on its active state and squared distance to the player. Called by FactoryVisualManager.
     */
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

        // Lift emitter slightly above the machine base and offset pitch per ID to prevent phase flanging.
        player.GlobalPosition = worldPos + Vector3.Up * 1.8f;
        if (!player.Playing)
        {
            player.PitchScale = 0.96f + (machineId % 7) * 0.014f;
            player.Play();
        }
    }

    /*
     * Frees and unregisters the 3D audio loop node for a dismantled or cleared machine.
     * Called by BuildController / FactoryVisualManager on machine removal.
     */
    public void RemoveMachineLoop(int machineId)
    {
        if (_machinePlayers.TryGetValue(machineId, out AudioStreamPlayer3D? p))
        {
            if (IsInstanceValid(p)) p.QueueFree();
            _machinePlayers.Remove(machineId);
        }
    }

    /*
     * Returns true if the given MachineKind has an associated continuous operating sound loop.
     */
    private static bool HasLoopFor(MachineKind kind) => kind switch
    {
        MachineKind.WaterBoiler or MachineKind.ManualBloomery or MachineKind.Smelter => true,
        MachineKind.SteamMiner or MachineKind.ElectricMiner or MachineKind.LaserOpticMiner => true,
        MachineKind.SteamTurbine or MachineKind.ChemicalReactor or MachineKind.PcbAssembler => true,
        MachineKind.WaterPump => true,
        _ => false
    };

    /*
     * Maps a MachineKind to its corresponding looping AudioStream (boiler, miner, pump, or turbine).
     */
    private AudioStream GetLoopFor(MachineKind kind) => kind switch
    {
        MachineKind.WaterBoiler or MachineKind.ManualBloomery or MachineKind.Smelter => _boilerLoop,
        MachineKind.SteamMiner or MachineKind.ElectricMiner or MachineKind.LaserOpticMiner => _minerLoop,
        MachineKind.WaterPump => _pumpLoop,
        _ => _turbineLoop
    };

    /*
     * Synthesizes a 2s looping boiler/furnace sound combining filtered steam hiss and 56/112 Hz rumble.
     */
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

    /*
     * Synthesizes a 2s looping rhythmic 3.5 Hz mechanical thump and filtered chug for miners.
     */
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

    /*
     * Synthesizes a 2s looping harmonic hum (110/220/330 Hz) with 4 Hz amplitude flutter for turbines/reactors.
     */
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

    /*
     * Synthesizes a 2s looping 1.5 Hz piston clunk and water slosh for water pumps.
     */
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

    /*
     * Synthesizes a short 0.18s metallic clang with fast-decaying noise burst for building placement.
     */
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

    /*
     * Synthesizes a 0.42s sweeping low-pass noise whoosh for fluid pipe flushing.
     */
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

    /*
     * Synthesizes a 35ms two-tone high-frequency click (920/1840 Hz) for UI interactions.
     */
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

    /*
     * Synthesizes a 0.36s rising-pitch pressurized steam burst for suit boost abilities.
     */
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

    /*
     * Synthesizes a 4s looping two-stage low-pass wind ambience with a 0.25 Hz gust swell.
     */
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

    /*
     * Synthesizes a 0.22s downward pitch-gliding bark (540 -> 240 Hz) for the companion dog.
     */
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

    /*
     * Synthesizes a 0.34s two-syllable ambient bird chirp (rising note then trilled falling note).
     */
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

    /*
     * Converts a normalized float sample in [-1, 1] into little-endian 16-bit PCM bytes at index.
     */
    private static void WriteSample(byte[] data, int index, float sample)
    {
        short pcm = (short)Mathf.Clamp(sample * 32767.0f, -32768.0f, 32767.0f);
        int bi = index * 2;
        data[bi] = (byte)(pcm & 0xFF);
        data[bi + 1] = (byte)((pcm >> 8) & 0xFF);
    }

    /*
     * Wraps a raw 16-bit mono PCM byte buffer into a Godot AudioStreamWav configured at SampleRate.
     */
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
