using System.Collections.Generic;
using SneakHouse.Pcg;
using UnityEngine;

namespace SneakHouse
{
    // Spatial estate cues, distant scares, and the jumpscare when the player is caught.
    [DisallowMultipleComponent, RequireComponent(typeof(GameSession))]
    public class HorrorScares : MonoBehaviour
    {
        public Vector2 scareInterval = new Vector2(16, 38);
        public Vector2 scareDistance = new Vector2(5, 11);
        [Min(.2f)] public float jumpscareSeconds = 1.6f;

        private const string AudioPath = "Horror/Audio/";
        internal const float ChaseDuck = .14f;
        internal const float FalseFootstepSeconds = 1.8f;
        private const int FalseStepCount = 3;
        private struct Landmark
        {
            internal Vector3 Position;
            internal AudioClip Clip;
            internal float Gain, Range, ReadyAt;
        }

        private GameSession game;
        private HorrorDirector director;
        private ChaseAtmosphere atmosphere;
        private AudioClip[] scares;
        private AudioClip jumpscare, clockwork, receiver, frames, folios, shrine, ironWind, satchel, latch;
        private AudioSource distant, roomVoice, handVoice, scream, hauntVoice;
        private AudioClip falseStep, doorCreak;
        private Vector3 falseStepOrigin, falseStepStride;
        private int falseStepIndex = FalseStepCount;
        private float nextFalseStep;
        private List<Landmark> landmarks;
        private System.Random landmarkRandom;
        private Texture2D eyeTexture;
        private float nextScare, nextProbe, caughtAt = -100;
        private float mixDuck = 1, distantGain, roomGain, wallGain = 1;
        private int architecture, lastScare = -1, previousLoot;
        private bool playing, caughtShown, exitConfirmed;

        private void Awake()
        {
            game = GetComponent<GameSession>();
            architecture = LayerMask.GetMask("Architecture");
        }

        private void Start()
        {
            director = GetComponent<HorrorDirector>();
            Camera view = Camera.main;
            if (view != null) atmosphere = view.GetComponent<ChaseAtmosphere>();
            if (game.Phase == GameSession.ScreenState.Briefing && game.MissionReady) PrepareMissionAudio();
        }

        private AudioSource Voice(string label, float spatial, float minDistance, float maxDistance)
        {
            Transform voice = new GameObject(label).transform;
            voice.SetParent(transform, false);
            AudioSource source = voice.gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = spatial;
            source.dopplerLevel = 0;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = minDistance;
            source.maxDistance = maxDistance;
            return source;
        }

        private void PrepareMissionAudio()
        {
            scares = Resources.LoadAll<AudioClip>(AudioPath + "Scares");
            jumpscare = Resources.Load<AudioClip>(AudioPath + "jumpscare");
            clockwork = Resources.Load<AudioClip>(AudioPath + "estate-clockwork");
            receiver = Resources.Load<AudioClip>(AudioPath + "estate-receiver");
            frames = Resources.Load<AudioClip>(AudioPath + "estate-frame");
            folios = Resources.Load<AudioClip>(AudioPath + "estate-folios");
            shrine = Resources.Load<AudioClip>(AudioPath + "estate-votive");
            ironWind = Resources.Load<AudioClip>(AudioPath + "estate-iron-wind");
            satchel = Resources.Load<AudioClip>(AudioPath + "estate-satchel");
            latch = Resources.Load<AudioClip>(AudioPath + "estate-latch");

            distant = Voice("Distant scare voice", 1, 3, 30);
            roomVoice = Voice("Estate landmark voice", 1, 1.6f, 7);
            handVoice = Voice("Estate interaction voice", 0, 1, 5);
            scream = Voice("Caught voice", 0, 1, 5);
            scream.ignoreListenerPause = true;
            eyeTexture = GlowTexture();

            ModularGridView view = game.Expedition?.Layout?.View;
            landmarks = new List<Landmark>(view != null ? view.Cells.Count + 1 : 4);
            landmarkRandom = new System.Random(view != null ? view.GeneratedSeed : GameSession.LayoutSeed);
            if (view != null)
            {
                Transform collections = view.transform.Find("Estate collections");
                if (collections != null) CollectLandmarks(collections);
                if (landmarks.Count == 0)
                {
                    for (int i = 0; i < view.Cells.Count; i++)
                    {
                        AudioClip clip;
                        switch (view.Cells[i].Role)
                        {
                            case GridRoomRole.LootCache: clip = clockwork; break;
                            case GridRoomRole.ResourceCache: clip = receiver; break;
                            case GridRoomRole.EnemyNest: clip = shrine; break;
                            case GridRoomRole.Entrance: clip = ironWind; break;
                            default: clip = folios; break;
                        }
                        AddLandmark(view.RoomCenter(i) + Vector3.up, clip, .38f, 5);
                    }
                }
            }
            else if (TryGetComponent(out InteriorLayout interior))
            {
                foreach (RoomLayoutVariant room in interior.CurrentRooms) CollectLandmarks(room.transform);
            }
            Schedule(1.4f);
            nextProbe = Time.time + .85f;
        }

        private void AddLandmark(Vector3 position, AudioClip clip, float gain, float range)
        {
            if (clip != null) landmarks.Add(new Landmark { Position = position, Clip = clip, Gain = gain, Range = range });
        }

        private void CollectLandmarks(Transform node)
        {
            // Fixture positions follow the dressed rooms, including moved wings and generated offsets.
            switch (node.name)
            {
                case "Parlour / stopped mantel clock":
                    AddLandmark(node.TransformPoint(new Vector3(-.08f, 1.24f, .39f)), clockwork, .55f, 7); return;
                case "Study / correspondence rack":
                    AddLandmark(node.TransformPoint(new Vector3(.20f, 1.22f, .40f)), receiver, .48f, 7); return;
                case "Gallery / lunar survey triptych":
                    AddLandmark(node.TransformPoint(new Vector3(.26f, 1.54f, .27f)), frames, .44f, 7); return;
                case "West entry / porter's lantern":
                    AddLandmark(node.TransformPoint(new Vector3(0f, 1.75f, .45f)), ironWind, .43f, 6); return;
                case "Meridian instruments":
                    AddLandmark(node.parent.TransformPoint(new Vector3(.40f, -.08f, -.30f)), clockwork, .55f, 6); return;
                case "Service-room receiver":
                    AddLandmark(node.parent.TransformPoint(new Vector3(.42f, -.20f, .28f)), receiver, .50f, 6); return;
                case "Mourning shrine":
                    AddLandmark(node.parent.TransformPoint(new Vector3(.42f, -.23f, -.32f)), shrine, .48f, 5); return;
                case "Estate folios":
                    AddLandmark(node.parent.TransformPoint(new Vector3(.43f, .14f, .03f)), folios, .44f, 5); return;
                case "Estate portrait":
                    AddLandmark(node.parent.TransformPoint(new Vector3(.21f, -.24f, .07f)), frames, .44f, 5); return;
                case "Carriage extraction station":
                    AddLandmark(node.TransformPoint(new Vector3(0f, 1.58f, .52f)), ironWind, .52f, 8); return;
            }
            for (int i = 0; i < node.childCount; i++) CollectLandmarks(node.GetChild(i));
        }

        internal static float AmbienceDuck(GameSession game, ChaseAtmosphere atmosphere)
        {
            if (game.guards != null)
                foreach (GuardBrain guard in game.guards)
                    if (guard != null && guard.isActiveAndEnabled && guard.State == GuardBrain.Mode.Chase) return ChaseDuck;
            return atmosphere != null ? Mathf.Lerp(1, .5f, atmosphere.Intensity) : 1;
        }

        private void Schedule(float scale) { nextScare = Time.time + Random.Range(scareInterval.x, scareInterval.y) * scale; }

        private void LateUpdate()
        {
            if (game.Phase == GameSession.ScreenState.Playing && game.player != null)
            {
                if (!playing)
                {
                    if (roomVoice == null) PrepareMissionAudio();
                    previousLoot = game.Expedition != null ? game.Expedition.CarriedValue : game.Collected;
                    exitConfirmed = game.Expedition != null && game.Expedition.ConfirmingExit;
                    playing = true;
                }
                float targetDuck = AmbienceDuck(game, atmosphere);
                mixDuck = Mathf.MoveTowards(mixDuck, targetDuck, Time.deltaTime * (targetDuck < mixDuck ? 9 : 1.4f));
                distant.volume = distantGain * mixDuck;
                handVoice.volume = Mathf.Lerp(.6f, 1, mixDuck);
                if (Time.time >= nextScare)
                {
                    // Chases already have their own soundtrack; keep unexplained scares for quieter moments.
                    if (targetDuck == ChaseDuck) Schedule(.4f);
                    else { PlayScare(); Schedule(1); }
                }
                UpdateLandmark();
                UpdateInteraction();
                if (falseStepIndex < FalseStepCount && Time.time >= nextFalseStep) PlayFalseStep();
            }
            else if (playing) StopEstateAudio();

            if (game.Phase == GameSession.ScreenState.Results && !game.Won && !caughtShown &&
                (game.Expedition == null || game.Expedition.WasCaught))
            {
                caughtShown = true; caughtAt = Time.unscaledTime;
                if (jumpscare != null) scream.PlayOneShot(jumpscare, 1);
                if (director != null) director.Flicker(jumpscareSeconds);
            }
        }

        private void UpdateLandmark()
        {
            bool sounding = roomVoice.isPlaying;
            float now = Time.time;
            if (now >= nextProbe)
            {
                nextProbe = now + .2f;
                Vector3 eye = game.player.transform.position + Vector3.up * (game.player.IsHidden ? .62f : 1.3f);
                if (sounding)
                    wallGain = Physics.Linecast(eye, roomVoice.transform.position, architecture, QueryTriggerInteraction.Ignore) ? .16f : 1;
                else
                {
                    int nearest = -1;
                    float distance = float.PositiveInfinity;
                    for (int i = 0; i < landmarks.Count; i++)
                    {
                        Landmark landmark = landmarks[i];
                        if (now < landmark.ReadyAt) continue;
                        float d = (landmark.Position - eye).sqrMagnitude;
                        if (d >= distance || d >= landmark.Range * landmark.Range ||
                            Physics.Linecast(eye, landmark.Position, architecture, QueryTriggerInteraction.Ignore)) continue;
                        nearest = i;
                        distance = d;
                    }
                    if (nearest >= 0)
                    {
                        Landmark landmark = landmarks[nearest];
                        landmark.ReadyAt = now + 7f + (float)landmarkRandom.NextDouble() * 6f;
                        landmarks[nearest] = landmark;
                        wallGain = 1;
                        roomGain = landmark.Gain;
                        roomVoice.transform.position = landmark.Position;
                        roomVoice.maxDistance = landmark.Range;
                        roomVoice.pitch = .96f + (float)landmarkRandom.NextDouble() * .08f;
                        roomVoice.clip = landmark.Clip;
                        roomVoice.volume = roomGain * mixDuck;
                        roomVoice.Play();
                    }
                }
            }
            if (sounding)
                roomVoice.volume = Mathf.MoveTowards(roomVoice.volume, roomGain * mixDuck * wallGain, Time.deltaTime * 6);
        }

        private void UpdateInteraction()
        {
            ModularExpedition expedition = game.Expedition;
            int loot = expedition != null ? expedition.CarriedValue : game.Collected;
            bool confirming = expedition != null && expedition.ConfirmingExit;
            if (confirming && !exitConfirmed && latch != null) handVoice.PlayOneShot(latch, .66f);
            else if (loot > previousLoot && satchel != null) handVoice.PlayOneShot(satchel, .58f);
            previousLoot = loot;
            exitConfirmed = confirming;
        }

        private void StopEstateAudio()
        {
            distant.Stop();
            roomVoice.Stop();
            handVoice.Stop();
            StopHauntAudio();
            playing = false;
            mixDuck = 1;
        }

        internal void PlayHauntDoor(Vector3 position)
        {
            if (doorCreak == null) doorCreak = Resources.Load<AudioClip>(AudioPath + "Scares/door-creak");
            if (doorCreak != null) PlayHauntClip(doorCreak, position, .92f, .68f);
        }

        internal bool TryPlayFalseFootsteps(Vector3 origin, Vector3 stride)
        {
            if (falseStep == null && game.player.TryGetComponent(out FootstepAudio walker) && walker.steps != null)
                falseStep = walker.steps.clip;
            if (falseStep == null) return false;
            falseStepOrigin = origin;
            falseStepStride = stride;
            falseStepIndex = 0;
            PlayFalseStep();
            return true;
        }

        private void PlayFalseStep()
        {
            Vector3 position = falseStepOrigin + falseStepIndex * falseStepStride;
            AudioClip clip = FootstepSurface.ClipAt(position, falseStepIndex, falseStep);
            nextFalseStep = Time.time + (falseStepIndex == 0 ? .48f : .37f);
            PlayHauntClip(clip, position + Vector3.up * .18f, .89f + .06f * falseStepIndex, .79f);
            falseStepIndex++;
        }

        private void PlayHauntClip(AudioClip clip, Vector3 position, float pitch, float volume)
        {
            if (hauntVoice == null) hauntVoice = Voice("Expedition haunt voice", 1, 2.2f, 14);
            Vector3 eye = game.player.transform.position + Vector3.up * 1.3f;
            bool occluded = Physics.Linecast(eye, position, architecture, QueryTriggerInteraction.Ignore);
            hauntVoice.transform.position = position;
            hauntVoice.pitch = pitch;
            hauntVoice.volume = volume * mixDuck * (occluded ? .52f : 1f);
            hauntVoice.clip = clip;
            // Audio only: never publish these footsteps to guard hearing.
            hauntVoice.Play();
        }

        internal void StopHauntAudio()
        {
            falseStepIndex = FalseStepCount;
            if (hauntVoice != null) hauntVoice.Stop();
        }

        public void PlayScare()
        {
            if (!playing || scares.Length == 0 || game.Phase != GameSession.ScreenState.Playing) return;
            int pick = Random.Range(0, scares.Length);
            if (scares.Length > 1 && pick == lastScare) pick = (pick + 1) % scares.Length;
            lastScare = pick;
            Vector2 around = Random.insideUnitCircle.normalized * Random.Range(scareDistance.x, scareDistance.y);
            distant.transform.position = game.player.transform.position + new Vector3(around.x, 1.2f, around.y);
            distant.pitch = Random.Range(.88f, 1.05f);
            distant.clip = scares[pick];
            distantGain = Random.Range(.55f, .9f);
            distant.volume = distantGain * mixDuck;
            distant.Play();
            if (director != null && Random.value < .35f) director.Flicker(Random.Range(.4f, 1));
        }

        private static Texture2D GlowTexture()
        {
            const int size = 64;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Jumpscare eye", wrapMode = TextureWrapMode.Clamp };
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + .5f) / size * 2 - 1, dy = ((y + .5f) / size * 2 - 1) * 1.9f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float core = Mathf.Clamp01(1 - d * 1.6f), halo = Mathf.Clamp01(1 - d) * .55f;
                    pixels[y * size + x] = new Color(1, .25f + core * .6f, .15f + core * .5f, Mathf.Clamp01(core + halo));
                }
            texture.SetPixels(pixels); texture.Apply(false, true);
            return texture;
        }

        private void OnGUI()
        {
            GUI.depth = -100;
            float t = Time.unscaledTime - caughtAt;
            if (t < 0 || t > jumpscareSeconds || Event.current.type != EventType.Repaint) return;
            Color previous = GUI.color;
            float fade = Mathf.Clamp01((jumpscareSeconds - t) / .35f);
            GUI.color = new Color(0, 0, 0, fade);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            if (t < .12f)
            {
                GUI.color = new Color(.75f, .02f, .01f, (1 - t / .12f) * .9f);
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            }
            // Two eyes rushing at the camera, jittering like a bad signal.
            float grow = Mathf.Lerp(.16f, .5f, Mathf.Clamp01(t / .5f)) * Screen.height;
            Vector2 shake = new Vector2(Random.Range(-1f, 1f), Random.Range(-1f, 1f)) * grow * .05f;
            Vector2 centre = new Vector2(Screen.width * .5f, Screen.height * .46f) + shake;
            GUI.color = new Color(1, 1, 1, fade);
            for (int side = -1; side <= 1; side += 2)
                GUI.DrawTexture(new Rect(centre.x + side * grow * .55f - grow * .4f, centre.y - grow * .21f, grow * .8f, grow * .42f), eyeTexture);
            GUI.color = previous;
        }

        private void OnDisable()
        {
            if (playing) StopEstateAudio();
            else StopHauntAudio();
            if (scream != null) scream.Stop();
        }

        private void OnDestroy() { if (eyeTexture != null) Destroy(eyeTexture); }
    }
}
