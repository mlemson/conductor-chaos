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
        const string LocalFolder = "LocalRailFoley/";
        AudioClip[] clips;
        bool[] generated;
        AudioSource carriage;
        AudioClip fallbackLoop;
        AudioClip lockClick;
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
            generated = new bool[clips.Length];
            carriage=gameObject.AddComponent<AudioSource>();
            carriage.playOnAwake=false;
            carriage.loop=true;
            carriage.volume=0;
            carriage.spatialBlend=0;
            carriage.clip=Resources.Load<AudioClip>(LocalFolder+"Railbed");
            if (!carriage.clip)
            {
                float[] pcm=CartoonFoley.Rolling();
                fallbackLoop=AudioClip.Create("Rolling carriage",pcm.Length,1,CartoonFoley.Rate,false);
                fallbackLoop.SetData(pcm,0);
                carriage.clip=fallbackLoop;
            }
            lockClick=Resources.Load<AudioClip>(LocalFolder+"Lock");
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
            // Imported one-shots may have Preload Audio Data off. Decode once in the
            // menu so the first impact does not synchronously load during a ride.
            for (int i = 0; i < clips.Length; i++)
            {
                var clip = Clip((Cue)i);
                if (!generated[i] && clip.loadState == AudioDataLoadState.Unloaded)
                    clip.LoadAudioData();
            }
        }

        AudioClip Clip(Cue cue)
        {
            int i = (int)cue;
            if (clips[i]) return clips[i];
            if (cue is Cue.Pop or Cue.Slide or Cue.Latch or Cue.Bump or Cue.Points or Cue.Wrench or Cue.Ignite)
            {
                // Older local builds may still contain the cartoon Bump.wav. Use cloth instead.
                string key = cue == Cue.Bump ? "Coat" : cue.ToString();
                var recording = Resources.Load<AudioClip>(LocalFolder + key);
                if (recording) return clips[i]=recording;
            }
            if (cue==Cue.Locked && lockClick) return clips[i]=lockClick;
            generated[i]=true;
            var samples = CartoonFoley.Render(cue);
            var clip = AudioClip.Create(cue.ToString(), samples.Length, 1, CartoonFoley.Rate, false);
            clip.SetData(samples, 0);
            return clips[i] = clip;
        }

        // Each nozzle follows its own tool. The pressure loop is shared and owned here.
        internal static AudioSource CreateSpraySource(GameObject nozzle)
        {
            if (!active) return null;
            var source = nozzle.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.clip = active.Clip(Cue.Spray);
            source.spatialBlend = 1f;
            source.dopplerLevel = 0;
            source.minDistance = 2f;
            source.maxDistance = 12f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.volume = .29f;
            return source;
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
            cooldown[i] = Time.unscaledTime + (cue switch
            {
                Cue.Toot => .9f,
                Cue.Bump => .32f,
                Cue.Ignite => .45f,
                Cue.Pop or Cue.Slide or Cue.Latch => .13f,
                _ => .07f
            });
            var voice = voices[cursor++ % voices.Length];
            voice.Stop();
            voice.spatialBlend = point.HasValue ? 1 : 0;
            if (point.HasValue) voice.transform.position = point.Value;
            voice.clip = Clip(cue);
            float colour = cue switch
            {
                Cue.Slide or Cue.Latch => .82f,
                Cue.Points when !generated[i] => .72f,
                Cue.Wrench when !generated[i] => .8f,
                _ => 1f
            };
            // Preserve the tuning of musical signals. Vary only physical contacts.
            float spread = cue switch
            {
                Cue.Bump or Cue.Pop or Cue.Wrench or Cue.Rails => .095f,
                Cue.Latch or Cue.Slide or Cue.Brake or Cue.Ignite => .045f,
                _ => 0f
            };
            voice.pitch = colour * pitch * (1f + spread * (2f * (float)variation.NextDouble() - 1f));
            voice.volume = gain;
            voice.Play();
        }

        void RollingBed(float speed)
        {
            float amount=Mathf.InverseLerp(.16f,10f,speed);
            float gain=.34f*Mathf.Sqrt(amount);
            carriage.volume=Mathf.MoveTowards(carriage.volume,gain,.55f*Time.unscaledDeltaTime);
            carriage.pitch=Mathf.Lerp(.81f,1.08f,amount);
            if (AudioListener.pause) return;
            if (carriage.volume>0 && !carriage.isPlaying) carriage.Play();
            else if (carriage.volume<=0 && carriage.isPlaying) carriage.Stop();
        }

        void Update()
        {
            var run = ServiceRun.Active;
            if (!run || !run.IsSpawned || !run.Train || !run.Train.IsSpawned)
            {
                RollingBed(0);
                observed = null;
                return;
            }
            var train = run.Train;
            float speed = Mathf.Abs(train.ServiceSpeed);
            bool stopped = run.OffTrack || run.Phase is ServiceRun.RunPhase.Won or ServiceRun.RunPhase.Failed or ServiceRun.RunPhase.Loading;
            RollingBed(stopped ? 0 : speed);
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
            if (run.PenaltySeconds > penalty) Play(Cue.Wrong,.38f);
            else if (remaining > 10 && seconds <= 10 && seconds > 0) Play(Cue.Warning,.39f);
            remaining = seconds;
            penalty = run.PenaltySeconds;

            if (!doorsOpen && train.ServiceDoorOpened) { doorsOpen = true; Play(Cue.Slide,.38f); }
            else if (doorsOpen && train.ServiceDoorsClosed) { doorsOpen = false; Play(Cue.Latch,.42f); }
            if (!rolling && speed >= .75f)
            {
                rolling = true;
                Play(Cue.Toot,.235f,null,.92f);
            }
            if (rolling && speed < .24f)
            {
                rolling = false;
                metres = 0;
                Play(Cue.Brake,.27f);
            }
            if (rolling && !run.OffTrack)
            {
                metres += (speed + previousSpeed) * .5f * Time.deltaTime;
                if (metres >= 3.6f)
                {
                    metres %= 3.6f;
                    float ratio = Mathf.Clamp01(speed / 10f);
                    Play(Cue.Rails,.055f + ratio*.048f,null,.75f + ratio*.47f);
                }
            }
            previousSpeed = speed;
        }

        void OnDestroy()
        {
            if (active == this) active = null;
            if (clips == null) return;
            if (fallbackLoop) Destroy(fallbackLoop);
            for (int i=0;i<clips.Length;i++)
                if (generated[i] && clips[i]) Destroy(clips[i]);
        }
    }
}
