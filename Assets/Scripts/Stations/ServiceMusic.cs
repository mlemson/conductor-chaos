using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ConductorChaos.Stations
{
    [DisallowMultipleComponent]
    public sealed class ServiceMusic : MonoBehaviour
    {
        internal const string MusicEnabledKey = "ChaosUI.MusicEnabled";
        internal const string MusicVolumeKey = "ChaosUI.MusicVolume";
        internal const float DefaultMusicVolume = .5f;

        private const float MusicGain = .7f;
        private const string Theme = "RustynailExpress2";
        private const string Results = "ChugChugAlong";
        private const string TrainTimeFirst = "TrainTime1";
        private const string TrainTimeSecond = "TrainTime2";
        private const float MenuTempo = .92f;
        private const float StartDelay = .65f, StartTempo = .87f, EndTempo = 1.18f;
        private const double TempoIncrease = EndTempo - (double)StartTempo;
        private const double AverageTempo = StartTempo + TempoIncrease / 2d;
        // Matching phrases in the source recording. The last minute is outside the loop.
        private const float LoopFrom = 42.690f, LoopAt = 147.841f, FadeLength = .64f;

        private readonly Dictionary<string, AudioClip> clips = new();
        private AudioSource source, incoming;
        private ServiceRun currentRun;
        private double currentStart;
        private bool fading, wasPaused;
        private float voiceStarted = float.NegativeInfinity;

        private void Awake()
        {
            source = AddVoice();
            incoming = AddVoice();
            WarmUp(Theme);
            WarmUp(Results);
            WarmUp(TrainTimeFirst);
            WarmUp(TrainTimeSecond);
        }

        private AudioSource AddVoice()
        {
            var voice = gameObject.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.spatialBlend = 0f;
            voice.priority = 128;
            return voice;
        }

        private void Update()
        {
            float volume = MusicGain * Mathf.Clamp01(PlayerPrefs.GetFloat(MusicVolumeKey, DefaultMusicVolume));
            source.mute = incoming.mute = PlayerPrefs.GetInt(MusicEnabledKey, 1) == 0;
            if (AudioListener.pause)
            {
                wasPaused = true;
                return;
            }

            var run = ServiceRun.Active;
            string sceneName = run ? run.gameObject.scene.name : SceneManager.GetActiveScene().name;
            if (sceneName != "TrainPlayground" && !ServiceRun.IsServiceScene(sceneName))
            {
                StopVoices();
                currentRun = null;
                return;
            }
            var network = NetworkManager.Singleton;
            if (!run || run.Introduction || !run.TimerRunning || !run.IsSpawned || !network || !network.IsListening ||
                run.MusicDuration <= 0)
            {
                PlayFull(ReadyClip(Theme), volume, MenuTempo);
                return;
            }
            if (run.Phase is ServiceRun.RunPhase.Won or ServiceRun.RunPhase.Failed)
            {
                PlayFull(ReadyClip(Results), volume);
                return;
            }

            int duration = run.MusicDuration;
            double timerElapsed = duration - run.TimeRemaining;
            if (timerElapsed >= duration)
            {
                PlayFull(ReadyClip(Theme), volume);
                return;
            }
            if (sceneName == ServiceRun.FirstLevelScene)
            {
                var first = ReadyClip(TrainTimeFirst);
                var second = ReadyClip(TrainTimeSecond);
                if (first && second)
                {
                    PlayFitted(run, timerElapsed, first, volume, second);
                    return;
                }
            }
            if (sceneName is ServiceRun.SecondLevelScene or ServiceRun.FourthLevelScene or ServiceRun.SixthLevelScene)
            {
                var chug = ReadyClip(Results);
                if (chug)
                {
                    PlayFitted(run, timerElapsed, chug, volume);
                    return;
                }
            }

            var theme = ReadyClip(Theme);
            if (!theme) return;
            double elapsed = network.ServerTime.Time - run.MusicStartedAt;
            if (elapsed < StartDelay)
            {
                StopVoices();
                currentRun = null;
                return;
            }
            float tempo = Mathf.Lerp(StartTempo, EndTempo, (float)(timerElapsed / duration));
            PlayTimed(run, theme, elapsed - StartDelay, tempo, volume);
        }

        private void PlayFitted(ServiceRun run, double elapsed, AudioClip first, float volume, AudioClip second = null)
        {
            int duration = run.MusicDuration;
            if (elapsed < 0d || elapsed >= duration)
            {
                StopVoices();
                return;
            }

            bool loop = !second;
            double firstLength = (double)first.samples / first.frequency;
            double length = loop
                ? firstLength * Math.Max(1, Math.Round(duration / firstLength))
                : firstLength + (double)second.samples / second.frequency;
            double progress = elapsed / duration;
            // Integrate the tempo ramp so the full programme ends exactly at the deadline.
            double scale = length / (duration * AverageTempo);
            double position = elapsed * scale * (StartTempo + TempoIncrease * progress / 2d);
            float tempo = (float)(scale * (StartTempo + TempoIncrease * progress));
            AudioClip clip = second && position >= firstLength ? second : first;
            double seek = loop ? position % firstLength : clip == first ? position : position - firstLength;
            double clipLength = (double)clip.samples / clip.frequency;
            if (!loop) volume *= Mathf.Clamp01((float)(Math.Min(seek, clipLength - seek) / .18d));
            if (source.clip != clip || RunChanged(run) || HasClockDrift(seek, clip, clipLength, loop))
                StartTimedVoice(run, clip, (float)seek, tempo, volume, loop);
            source.pitch = tempo;
            source.volume = volume;
        }

        private bool HasClockDrift(double seek, AudioClip clip, double length, bool loop)
        {
            // Let the voice settle after Play before correcting a clock jump (for example a time penalty).
            if (Time.unscaledTime - voiceStarted <= 1f) return false;
            double drift = Math.Abs((double)source.timeSamples / clip.frequency - seek);
            return (loop ? Math.Min(drift, length - drift) : drift) > .75d;
        }

        private void PlayTimed(ServiceRun run, AudioClip clip, double elapsed, float tempo, float volume)
        {
            bool hasLoop = clip.length > LoopAt + FadeLength;
            if (source.clip != clip || RunChanged(run))
            {
                double position = MusicalTime(elapsed, run.MusicDuration);
                float seek = hasLoop ? LoopPosition(position) : (float)(position % clip.length);
                StartTimedVoice(run, clip, seek, tempo, volume, !hasLoop);
            }

            source.pitch = incoming.pitch = tempo;
            float positionInClip = source.timeSamples / (float)clip.frequency;
            if (hasLoop && positionInClip >= LoopAt && !fading)
            {
                StartVoice(incoming, clip, LoopFrom + positionInClip - LoopAt, tempo, 0f);
                fading = true;
            }
            if (!fading)
            {
                source.volume = volume;
                return;
            }

            float fade = Mathf.Clamp01((positionInClip - LoopAt) / FadeLength);
            source.volume = volume * Mathf.Sqrt(1f - fade);
            incoming.volume = volume * Mathf.Sqrt(fade);
            if (fade < 1f) return;
            source.Stop();
            (source, incoming) = (incoming, source);
            fading = false;
        }

        private bool RunChanged(ServiceRun run) => currentRun != run || currentStart != run.MusicStartedAt || wasPaused || Stalled;

        private void StartTimedVoice(ServiceRun run, AudioClip clip, float seek, float tempo, float volume, bool loop)
        {
            voiceStarted = Time.unscaledTime;
            StopVoices();
            currentRun = run;
            currentStart = run.MusicStartedAt;
            wasPaused = false;
            StartVoice(source, clip, seek, tempo, volume, loop);
        }

        private static double MusicalTime(double elapsed, int limit)
        {
            double ramp = Math.Max(1d, limit - StartDelay);
            double within = Math.Min(elapsed, ramp);
            return within * (StartTempo + (EndTempo - StartTempo) * within / (2d * ramp)) + (elapsed - within) * EndTempo;
        }

        private static float LoopPosition(double position) => position < LoopAt
            ? (float)position
            : LoopFrom + (float)((position - LoopAt) % (LoopAt - LoopFrom));

        private void PlayFull(AudioClip clip, float volume, float tempo = 1f)
        {
            if (!clip) return;
            if (currentRun || source.clip != clip || !source.loop || Stalled)
            {
                voiceStarted = Time.unscaledTime;
                StopVoices();
                StartVoice(source, clip, 0f, tempo, volume, true);
            }
            currentRun = null;
            wasPaused = false;
            source.volume = volume;
        }

        private static void StartVoice(AudioSource voice, AudioClip clip, float seek, float pitch, float volume, bool loop = false)
        {
            voice.clip = clip;
            voice.loop = loop;
            voice.pitch = pitch;
            voice.volume = volume;
            voice.timeSamples = Mathf.Clamp(Mathf.RoundToInt(seek * clip.frequency), 0, clip.samples - 1);
            voice.Play();
        }

        private AudioClip ReadyClip(string name)
        {
            if (!clips.TryGetValue(name, out var clip) || !clip) return null;
            if (clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
            return clip.loadState == AudioDataLoadState.Loaded && clip.samples > 0 ? clip : null;
        }

        // isPlaying can lag a few frames after Play(); restarting on every such frame kept the music silent.
        private bool Stalled => !source.isPlaying && Time.unscaledTime - voiceStarted > 1f;

        private void WarmUp(string name)
        {
            var request = Resources.LoadAsync<AudioClip>("Music/" + name);
            request.completed += _ =>
            {
                if (!this || request.asset is not AudioClip clip) return;
                clips[name] = clip;
                if (clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
            };
        }

        private void StopVoices()
        {
            if (source) source.Stop();
            if (incoming) incoming.Stop();
            fading = false;
        }

        private void OnDestroy() => StopVoices();
    }
}
