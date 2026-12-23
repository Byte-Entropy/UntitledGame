using System;
using System.Collections.Generic;
using Craftory.Simulation;
using Godot;

namespace Craftory.Audio;

/*
 * Manages biome-aware footstep audio, movement one-shot SFX (double jump, damage hit),
 * and a procedural looping scrape sound while sliding. Attached under PlayerController.
 */
public partial class FootstepPlayer : Node
{
	[Export] public float VolumeDb { get; set; } = -14.9f;
	[Export] public float PitchJitter { get; set; } = 0.07f;

	private AudioStreamPlayer _stepPlayer = null!;
	private AudioStreamPlayer _sfxPlayer = null!;
	private AudioStreamPlayer _slidePlayer = null!;
	private AudioStream[] _plainsClips = Array.Empty<AudioStream>();
	private AudioStream[] _mountainClips = Array.Empty<AudioStream>();
	private AudioStream[] _saltClips = Array.Empty<AudioStream>();
	private AudioStream[] _volcanicClips = Array.Empty<AudioStream>();
	private AudioStream? _doubleJumpClip;
	private AudioStream? _damageHitClip;
	private int _lastIndex = -1;

	/*
	 * Creates the three AudioStreamPlayer children (steps, one-shots, slide loop)
	 * and loads per-biome footstep clip banks and movement SFX from res://assets/audio/footsteps/.
	 */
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

		_slidePlayer = new AudioStreamPlayer
		{
			Name = "SlideScrapePlayer",
			Stream = BuildSlideScrapeWav(),
			VolumeDb = -16.0f
		};
		AddChild(_slidePlayer);

		_plainsClips = LoadClipBank("plains", 4);
		_mountainClips = LoadClipBank("mountains", 4);
		_saltClips = LoadClipBank("saltflats", 4);
		_volcanicClips = LoadClipBank("volcanic", 4);

		const string djPath = "res://assets/audio/footsteps/double_jump.wav";
		if (ResourceLoader.Exists(djPath))
		{
			_doubleJumpClip = GD.Load<AudioStream>(djPath);
		}

		const string dmgPath = "res://assets/audio/footsteps/damage_hit.wav";
		if (ResourceLoader.Exists(dmgPath))
		{
			_damageHitClip = GD.Load<AudioStream>(dmgPath);
		}
	}

	/*
	 * Plays a randomized non-repeating footstep clip for the given terrain biome.
	 * Called by PlayerController during grounded movement and landing impacts.
	 */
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

		// Landings play slightly deeper and louder than regular stride steps.
		float jitter = (float)(Random.Shared.NextDouble() * 2.0 - 1.0) * PitchJitter;
		_stepPlayer.PitchScale = isLanding ? 0.86f + jitter * 0.4f : 0.94f + jitter;
		_stepPlayer.VolumeDb = isLanding ? VolumeDb + 1.5f : VolumeDb;
		_stepPlayer.Play();
	}

	/*
	 * Starts, modulates, or stops the looping slide-scrape SFX based on slide state and speed ratio.
	 * Called each physics frame by PlayerController.Movement.
	 */
	public void SetSliding(bool sliding, float speedRatio)
	{
		if (sliding && speedRatio > 0.12f)
		{
			float clamped = Mathf.Clamp(speedRatio, 0.12f, 1.2f);
			_slidePlayer.VolumeDb = Mathf.Lerp(-24.0f, -12.0f, clamped);
			_slidePlayer.PitchScale = Mathf.Lerp(0.78f, 1.16f, clamped);
			if (!_slidePlayer.Playing) _slidePlayer.Play();
		}
		else if (_slidePlayer.Playing)
		{
			_slidePlayer.Stop();
		}
	}

	/*
	 * Plays the double-jump whoosh clip with slight pitch variation.
	 * Called by PlayerController when the player triggers an air jump.
	 */
	public void PlayDoubleJump()
	{
		if (_doubleJumpClip == null) return;

		float jitter = (float)(Random.Shared.NextDouble() * 2.0 - 1.0) * 0.04f;
		_sfxPlayer.Stream = _doubleJumpClip;
		_sfxPlayer.PitchScale = 1.0f + jitter;
		_sfxPlayer.VolumeDb = VolumeDb + 3.5f;
		_sfxPlayer.Play();
	}

	/*
	 * Plays the damage-impact hit sound with slight pitch variation.
	 * Called by PlayerController when taking fall or combat damage.
	 */
	public void PlayDamageHit()
	{
		if (_damageHitClip == null) return;

		float jitter = (float)(Random.Shared.NextDouble() * 2.0 - 1.0) * 0.05f;
		_sfxPlayer.Stream = _damageHitClip;
		_sfxPlayer.PitchScale = 1.18f + jitter;
		_sfxPlayer.VolumeDb = VolumeDb + 1.0f;
		_sfxPlayer.Play();
	}

	/*
	 * Synthesizes a 0.65s looping 16-bit mono WAV of band-passed, bit-crushed noise
	 * used as the ground-scrape audio during crouch slides.
	 */
	private static AudioStreamWav BuildSlideScrapeWav()
	{
		const int sampleRate = 11025;
		const int count = (int)(sampleRate * 0.65f);
		var bytes = new byte[count * 2];
		var rng = new Random(4207);

		float lp = 0.0f;
		float hpPrev = 0.0f;
		float hpOut = 0.0f;

		for (int i = 0; i < count; i++)
		{
			// Band-pass white noise via simple one-pole low-pass + high-pass filter.
			float white = (float)(rng.NextDouble() * 2.0 - 1.0);
			lp += (white - lp) * 0.24f;
			hpOut = 0.86f * (hpOut + lp - hpPrev);
			hpPrev = lp;

			// Quantize into 14 steps for gritty gravel texture, then encode little-endian PCM16.
			float grit = Mathf.Round(hpOut * 14.0f) / 14.0f;
			float sample = Mathf.Clamp(grit * 0.72f, -1.0f, 1.0f);
			short s16 = (short)(sample * 32767.0f);
			bytes[i * 2] = (byte)(s16 & 0xFF);
			bytes[i * 2 + 1] = (byte)((s16 >> 8) & 0xFF);
		}

		return new AudioStreamWav
		{
			Data = bytes,
			Format = AudioStreamWav.FormatEnum.Format16Bits,
			MixRate = sampleRate,
			Stereo = false,
			LoopMode = AudioStreamWav.LoopModeEnum.Forward,
			LoopBegin = 0,
			LoopEnd = count
		};
	}

	/*
	 * Picks a random clip index from [0, count) that avoids repeating _lastIndex.
	 */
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

	/*
	 * Loads numbered WAV files (`{prefix}_step_1..count.wav`) from the footsteps asset folder.
	 */
	private static AudioStream[] LoadClipBank(string prefix, int count)
	{
		var list = new List<AudioStream>(count);
		for (int i = 1; i <= count; i++)
		{
			string path = $"res://assets/audio/footsteps/{prefix}_step_{i}.wav";
			if (ResourceLoader.Exists(path))
			{
				AudioStream? stream = GD.Load<AudioStream>(path);
				if (stream != null) list.Add(stream);
			}
		}
		return list.ToArray();
	}
}
