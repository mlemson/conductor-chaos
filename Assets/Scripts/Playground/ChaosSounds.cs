using ConductorChaos.Stations;
using UnityEngine;
using Cue = ConductorChaos.CartoonFoley.Cue;

namespace ConductorChaos
{
    // Lives on the persistent menu alongside ServiceMusic. No gameplay decisions or extra listeners.
    internal sealed class ChaosSounds : MonoBehaviour
    {
        static ChaosSounds active;
        readonly AudioSource[] voices = new AudioSource[12];
        readonly System.Random variation = new(282);
        AudioClip[] clips;
        float[] cooldown;
        ServiceRun observed;
        ServiceRun.RunPhase phase;
        float metres, previousSpeed;
        bool rolling, doorsOpen;
        int penalty, remaining;
        int cursor;

        void Awake()
        {
            if (Application.isBatchMode) { enabled = false; return; }
            active = this;
            clips = new AudioClip[System.Enum.GetValues(typeof(Cue)).Length];
            cooldown = new float[clips.Length];
            for (int i=0; i<voices.Length; i++)
            {
                var voice = new GameObject("Foley " + i);
                voice.transform.SetParent(transform, false);
                var source = voices[i] = voice.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.dopplerLevel = 0;
                source.rolloffMode = AudioRolloffMode.Linear;
                source.minDistance = 2;
                source.maxDistance = 15;
            }
        }

        void Start()
        {
            if (!enabled) return;
            for (int i=0; i<clips.Length; i++) Clip((Cue)i);
        }

        AudioClip Clip(Cue cue)
        {
            int i = (int)cue;
            if (clips[i]) return clips[i];
            var samples = CartoonFoley.Render(cue);
            var clip = AudioClip.Create(cue.ToString(), samples.Length, 1, CartoonFoley.Rate, false);
            clip.SetData(samples, 0);
            return clips[i] = clip;
        }

        internal static void Play(Cue cue, float gain, Vector3? point = null, float pitch = 1)
        {
            if (!active || AudioListener.pause || AudioListener.volume <= 0) return;
            active.Emit(cue, gain, point, pitch);
        }

        void Emit(Cue cue, float gain, Vector3? point, float pitch)
        {
            int i = (int)cue;
            if (Time.unscaledTime < cooldown[i]) return;
            cooldown[i] = Time.unscaledTime + (cue == Cue.Toot ? .38f : cue == Cue.Bump ? .24f : .07f);
            var voice = voices[cursor++ % voices.Length];
            voice.Stop();
            voice.spatialBlend = point.HasValue ? 1 : 0;
            if (point.HasValue) voice.transform.position = point.Value;
            voice.clip = Clip(cue);
            voice.pitch = pitch * (.96f + .08f * (float)variation.NextDouble());
            voice.volume = gain;
            voice.Play();
        }

        void Update()
        {
            var run = ServiceRun.Active;
            if (!run || !run.IsSpawned || !run.Train || !run.Train.IsSpawned)
            {
                observed = null;
                return;
            }
            var train = run.Train;
            float speed = Mathf.Abs(train.ServiceSpeed);
            int seconds = run.TimerRunning ? run.TimeLeft : int.MaxValue;
            if (run != observed)
            {
                observed = run;
                phase = run.Phase;
                metres = 0;
                rolling = speed > .6f;
                previousSpeed = speed;
                doorsOpen = train.ServiceDoorOpened;
                penalty = run.PenaltySeconds;
                remaining = seconds;
                return;
            }

            if (phase != run.Phase)
            {
                phase = run.Phase;
                if (phase == ServiceRun.RunPhase.Won) Play(Cue.Won,.56f);
                if (phase == ServiceRun.RunPhase.Failed) Play(Cue.Failed,.56f);
            }
            if (phase is ServiceRun.RunPhase.Won or ServiceRun.RunPhase.Failed or ServiceRun.RunPhase.Loading) return;
            if (run.PenaltySeconds > penalty) Play(Cue.Wrong,.51f);
            else if (remaining > 10 && seconds <= 10 && seconds > 0) Play(Cue.Warning,.39f);
            remaining = seconds;
            penalty = run.PenaltySeconds;

            if (!doorsOpen && train.ServiceDoorOpened) { doorsOpen = true; Play(Cue.Slide,.38f); }
            else if (doorsOpen && train.ServiceDoorsClosed) { doorsOpen = false; Play(Cue.Latch,.42f); }
            if (!rolling && speed >= .75f)
            {
                rolling = true;
                Play(Cue.Toot,.32f,null,.77f);
            }
            if (rolling && speed < .24f)
            {
                rolling = false;
                metres = 0;
                Play(Cue.Brake,.39f);
            }
            if (rolling && !run.OffTrack)
            {
                metres += (speed + previousSpeed) * .5f * Time.deltaTime;
                if (metres >= 3.6f)
                {
                    metres %= 3.6f;
                    float ratio = Mathf.Clamp01(speed / 10f);
                    Play(Cue.Rails,.17f + ratio*.15f,null,.75f + ratio*.47f);
                }
            }
            previousSpeed = speed;
        }

        void OnDestroy()
        {
            if (active == this) active = null;
            if (clips == null) return;
            foreach (var clip in clips) if (clip) Destroy(clip);
        }
    }
}
