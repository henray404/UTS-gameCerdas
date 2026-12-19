using System.Collections.Generic;
using SneakHouse.Pcg;
using UnityEngine;
using UnityEngine.Rendering;

namespace SneakHouse
{
    public enum ExpeditionHaunt { MovingDoor, Blackout, FalseFootsteps, MovedObject }

    // Night-time horror pass applied at runtime, so the generated scene asset stays untouched.
    [DisallowMultipleComponent, RequireComponent(typeof(GameSession))]
    public class HorrorDirector : MonoBehaviour
    {
        public static readonly Color FogColour = new Color(.03f, .033f, .04f);
        public static bool Night { get; private set; }

        [Header("Darkness")]
        [Range(0, .3f)] public float indoorFog = .045f;
        [Range(0, .3f)] public float overheadFog = .018f;
        public Color indoorAmbient = new Color(.16f, .165f, .182f);
        public Color overheadAmbient = new Color(.225f, .23f, .255f);
        [Header("Flashlight")]
        public KeyCode flashlightKey = KeyCode.T;
        [Min(0)] public float flashlightIntensity = 2.15f;

        public bool FlashlightOn { get; private set; } = true;
        public Light Flashlight => torch;

        private const float BlackoutSeconds = 2.35f;
        private GameSession game;
        private Camera missionCamera;
        private ChaseCamera view;
        private ChaseAtmosphere atmosphere;
        private HorrorScares scares;
        private ExpeditionHauntings hauntings;
        private System.Random hauntRandom;
        private int nextHauntKind;
        private float nextHaunt, hauntUntil, blackoutAt = -1f, lastBlackout;
        private Light torch;
        private Texture2D beamCookie;
        private AudioSource click;
        private struct Lamp
        {
            public Light Source;
            public float Baseline, LastFactor;
            public Vector3 Position;
            public bool ExitBeacon;
        }
        private readonly List<Lamp> lamps = new List<Lamp>();
        private float flickerUntil, nextFlicker, nextLampSample;
        private float lampScale = 1f, fogScale = 1f, lastD = float.NaN, lastFog = -1f;
        private Color lastAmbient;
        private bool lastAdaptive;
        private DdaOverrideMode lastOverride;
        private int previousPixelLights = -1;
        private float previousShadowDistance = -1;

        private void Awake()
        {
            game = GetComponent<GameSession>();
            Night = true;
        }

        private void Start()
        {
            if (HunterDecision.Looping) return;
            Camera main = missionCamera = Camera.main;
            if (main != null) { view = main.GetComponent<ChaseCamera>(); atmosphere = main.GetComponent<ChaseAtmosphere>(); }
            SetupNight(main);
            HorrorDecor.Place(game);
            InteriorLayout interior = GetComponent<InteriorLayout>();
            if (interior != null && interior.UsingFallback && interior.authoredFurniture.activeInHierarchy)
                CampaignRoomDressing.DressFallback(interior.authoredFurniture.transform, GetComponent<HouseShell>());
            torch = CreateFlashlight(main);
            AudioSettingsStore.Apply();
            if (GetComponent<SoundPool>() == null) gameObject.AddComponent<SoundPool>();
            if (GetComponent<EstateAmbience>() == null) gameObject.AddComponent<EstateAmbience>();
            foreach (GuardBrain guard in game.guards)
            {
                if (guard == null) continue;
                if (guard.GetComponent<MonsterSkin>() == null) guard.gameObject.AddComponent<MonsterSkin>();
                if (guard.GetComponent<MonsterVoice>() == null) guard.gameObject.AddComponent<MonsterVoice>();
            }
            scares = GetComponent<HorrorScares>() ?? gameObject.AddComponent<HorrorScares>();
            ModularGridView grid = game.Expedition?.Layout?.View;
            if (grid != null && grid.TryGetComponent(out hauntings))
            {
                hauntRandom = new System.Random(grid.GeneratedSeed ^ 0x14D81C);
                nextHauntKind = hauntRandom.Next(4);
                ScheduleHaunt(10f, 15f);
            }
            nextFlicker = Time.time + Random.Range(15f, 30f);
        }

        private void SetupNight(Camera main)
        {
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = FogColour;
            RenderSettings.reflectionIntensity = .16f;
            // The flashlight remains ForcePixel; decorative fill no longer needs eight pixel lights per object.
            previousShadowDistance = QualitySettings.shadowDistance;
            QualitySettings.shadowDistance = Mathf.Min(previousShadowDistance, 24);
            previousPixelLights = QualitySettings.pixelLightCount;
            QualitySettings.pixelLightCount = Mathf.Clamp(previousPixelLights, 1, 2);
            if (main != null) { main.clearFlags = CameraClearFlags.SolidColor; main.backgroundColor = FogColour; }
            foreach (Light light in FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (light.gameObject.scene != game.gameObject.scene) continue;
                if (light.type == LightType.Directional)
                {
                    light.color = new Color(.62f, .67f, .8f);
                    light.intensity = .18f;
                    light.shadowStrength = .9f;
                }
                else
                {
                    // A cutaway or mission can reactivate a lamp after this snapshot. Don't toggle it here.
                    bool beacon = light.name is "Carriage signal light" or "Porch lantern";
                    bool practical = !beacon && light.type == LightType.Point && light.color.r >= light.color.g &&
                        light.color.g >= light.color.b;
                    if (practical) light.color = Color.Lerp(light.color, new Color(1, .67f, .34f), .55f);
                    lamps.Add(new Lamp { Source = light, Baseline = light.intensity * (practical ? .82f : .67f), LastFactor = -1f,
                        Position = light.transform.position, ExitBeacon = beacon });
                }
            }
        }

        private void RefreshDifficulty()
        {
            bool adaptive = AdaptiveDdaController.DdaEnabled;
            DdaOverrideMode mode = AdaptiveDdaController.OverrideMode;
            float d = AdaptiveDdaController.CurrentD;
            if (d == lastD && mode == lastOverride && adaptive == lastAdaptive) return;
            lastD = d;
            lastOverride = mode;
            lastAdaptive = adaptive;
            if (adaptive || mode != DdaOverrideMode.Auto)
            {
                float difficulty = AdaptiveDdaController.EffectiveProfile.D;
                fogScale = Mathf.Lerp(.82f, 1.18f, difficulty);
                lampScale = Mathf.Lerp(1.25f, .78f, difficulty);
            }
            else
            {
                fogScale = lampScale = 1f;
            }
        }

        private int dimIndex = -1;
        private Renderer bulb;
        private int bulbSlot;
        private Color emission;
        private MaterialPropertyBlock originalBulb, dimBulb;

        private void RestoreBulb()
        {
            if (bulb != null) bulb.SetPropertyBlock(originalBulb.isEmpty ? null : originalBulb, bulbSlot);
            bulb = null;
        }

        private void FindBulb(Transform fixture)
        {
            // ModularHouseArt places the fixture mesh immediately before its point light.
            int index = fixture.GetSiblingIndex();
            if (index == 0 || fixture.parent == null) return;
            foreach (Renderer part in fixture.parent.GetChild(index - 1).GetComponentsInChildren<MeshRenderer>())
            {
                Material[] slots = part.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                {
                    Material material = slots[i];
                    if (material == null || !material.HasProperty("_EmissionColor")) continue;
                    emission = material.GetColor("_EmissionColor");
                    if (emission.maxColorComponent <= 0) continue;
                    bulb = part;
                    bulbSlot = i;
                    originalBulb ??= new MaterialPropertyBlock();
                    dimBulb ??= new MaterialPropertyBlock();
                    bulb.GetPropertyBlock(originalBulb, i);
                    bulb.GetPropertyBlock(dimBulb, i);
                    return;
                }
            }
        }
        private float dimStart, dimDuration, dimDepth;

        private void DimNearest(Vector3 point, float duration, float depth)
        {
            RestoreBulb();
            float best = 10f * 10f;
            dimIndex = -1;
            for (int i = 0; i < lamps.Count; i++)
            {
                Light source = lamps[i].Source;
                if (source == null || !source.isActiveAndEnabled ||
                    !(source.name is "Study lamp" or "Wall lantern" or "Nest candle" or "Cabinet lantern")) continue;
                float distance = (lamps[i].Position - point).sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                dimIndex = i;
            }
            if (dimIndex >= 0) FindBulb(lamps[dimIndex].Source.transform);
            dimStart = Time.time;
            dimDuration = duration;
            dimDepth = depth;
        }

        private void SampleLamps(float factor, float blackout = 0f)
        {
            // Only expedition fixtures are stationary. Never darken the overview or campaign cutaway.
            bool limitRange = game.Expedition != null && view != null && view.ViewBlend > .95f;
            Vector3 eye = limitRange ? view.transform.position : Vector3.zero;
            for (int i = 0; i < lamps.Count; i++)
            {
                Lamp lamp = lamps[i];
                float gain = lamp.ExitBeacon ? factor : factor * (1f - blackout);
                if (i == dimIndex)
                {
                    float t = (Time.time - dimStart) / dimDuration;
                    if (t >= 1) { dimIndex = -1; RestoreBulb(); }
                    else
                    {
                        float dim = 1 - dimDepth * Mathf.SmoothStep(0, 1, t / .3f) * Mathf.SmoothStep(1, 0, (t - .3f) / .7f);
                        gain *= dim;
                        if (bulb != null)
                        {
                            dimBulb.SetColor("_EmissionColor", emission * dim);
                            bulb.SetPropertyBlock(dimBulb, bulbSlot);
                        }
                    }
                }
                if (limitRange)
                    gain *= Mathf.Clamp01((17f * 17f - (lamp.Position - eye).sqrMagnitude) / (17f * 17f - 11f * 11f));
                if (lamp.LastFactor == gain || lamp.Source == null || !lamp.Source.isActiveAndEnabled) continue;
                lamp.Source.intensity = lamp.Baseline * gain;
                lamp.LastFactor = gain;
                lamps[i] = lamp;
            }
        }

        private Light CreateFlashlight(Camera main)
        {
            if (main == null) return null;
            Light spot = new GameObject("Flashlight").AddComponent<Light>();
            spot.transform.SetParent(main.transform, false);
            spot.transform.localPosition = new Vector3(.18f, -.16f, .05f);
            spot.type = LightType.Spot; spot.range = 15; spot.spotAngle = 64; spot.innerSpotAngle = 34;
            spot.color = new Color(1f, .95f, .87f); spot.intensity = flashlightIntensity;
            spot.shadowResolution = LightShadowResolution.Medium;
            spot.shadows = QualitySettings.shadows == ShadowQuality.All ? LightShadows.Soft : LightShadows.Hard;
            spot.shadowStrength = .88f; spot.shadowNearPlane = .2f;
            spot.renderMode = LightRenderMode.ForcePixel;
            spot.cookie = beamCookie = BeamCookie();
            click = gameObject.AddComponent<AudioSource>();
            click.playOnAwake = false; click.spatialBlend = 0; click.volume = .55f;
            click.clip = Resources.Load<AudioClip>("Horror/Audio/flashlight-click");
            return spot;
        }

        // Soft hotspot plus a faint outer ring, like a cheap incandescent torch.
        private static Texture2D BeamCookie()
        {
            const int size = 128;
            Texture2D texture = new Texture2D(size, size, TextureFormat.Alpha8, false)
            { name = "Flashlight beam", wrapMode = TextureWrapMode.Clamp };
            Color32[] pixels = new Color32[size * size];
            Vector2 centre = new Vector2(size * .5f, size * .5f);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = (new Vector2(x + .5f, y + .5f) - centre) / (size * .5f);
                    float d = p.magnitude;
                    float noise = Mathf.PerlinNoise(x * .43f, y * .43f) - .5f;
                    float hot = Mathf.Exp(-13 * (p - new Vector2(.029f, -.018f)).sqrMagnitude), spill = Mathf.Clamp01(1 - d) * .58f;
                    float ring = Mathf.Exp(-Mathf.Pow((d - .62f + .012f * Mathf.Sin(p.x * 9 + p.y * 4)) * 23, 2)) * .48f;
                    float alpha = d < .97f ? Mathf.Clamp01(hot + (spill + ring) * (1 + noise * .32f * d)) : 0;
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255));
                }
            texture.SetPixels32(pixels); texture.Apply(false, true);
            return texture;
        }

        public void Flicker(float seconds) { flickerUntil = Mathf.Max(flickerUntil, Time.unscaledTime + seconds); }

        // Immediate, seeded play-mode trigger; still requires a safe target in the current expedition.
        public bool TryTriggerHaunt(ExpeditionHaunt kind, int seed)
        {
            float now = Time.time;
            if (HunterDecision.Looping || !isActiveAndEnabled || hauntings == null || game.Phase != GameSession.ScreenState.Playing ||
                game.player == null || game.player.IsHidden || game.Expedition.AtExit || now < hauntUntil) return false;

            switch (kind)
            {
                case ExpeditionHaunt.MovingDoor:
                    if (missionCamera == null || !hauntings.TrySwingDoor(missionCamera, seed, now, out Vector3 hinge))
                        return false;
                    scares.PlayHauntDoor(hinge);
                    DimNearest(hinge, .3f, .35f);
                    hauntUntil = now + ExpeditionHauntings.DoorSeconds;
                    return true;
                case ExpeditionHaunt.Blackout:
                    blackoutAt = now;
                    hauntUntil = now + BlackoutSeconds;
                    return true;
                case ExpeditionHaunt.FalseFootsteps:
                    if (!hauntings.TryFootstepPath(game.player.transform.position, seed, out Vector3 origin, out Vector3 stride) ||
                        !scares.TryPlayFalseFootsteps(origin, stride)) return false;
                    DimNearest(origin + stride * 2, .95f, .2f);
                    hauntUntil = now + HorrorScares.FalseFootstepSeconds;
                    return true;
                case ExpeditionHaunt.MovedObject:
                    if (missionCamera == null || !hauntings.TryShiftProp(missionCamera, seed)) return false;
                    DimNearest(hauntings.ShiftPosition, 1.5f, .35f);
                    hauntUntil = now + .5f;
                    return true;
                default:
                    return false;
            }
        }

        private void ScheduleHaunt(float min, float max) =>
            nextHaunt = Time.time + Mathf.Lerp(min, max, (float)hauntRandom.NextDouble());

        private void LateUpdate()
        {
            if (hauntings == null) return;
            if (game.Phase != GameSession.ScreenState.Playing)
            {
                CancelHaunt();
                return;
            }
            float now = Time.time;
            hauntings.GalleryFog(missionCamera, !HunterDecision.Looping && view != null && view.IsFirstPerson ? view.ViewBlend : 0);
            hauntings.AdvanceDoor(now);
            if (now < nextHaunt || now < hauntUntil) return;
            if ((view != null && view.ViewBlend < .95f) || game.player == null || game.player.IsHidden ||
                game.Expedition.AtExit || HorrorScares.AmbienceDuck(game, atmosphere) == HorrorScares.ChaseDuck ||
                (SoundPool.Active != null && SoundPool.Active.Gate.IsQuiet(now)))
            {
                ScheduleHaunt(3f, 5f);
                return;
            }

            ExpeditionHaunt kind = (ExpeditionHaunt)nextHauntKind;
            nextHauntKind = (nextHauntKind + 1) % 4;
            if (TryTriggerHaunt(kind, hauntRandom.Next())) ScheduleHaunt(15f, 24f);
            else ScheduleHaunt(2f, 4f);
        }

        private void CancelHaunt()
        {
            if (hauntings != null) hauntings.GalleryFog(null, 0);
            if (dimIndex >= 0)
            {
                dimIndex = -1;
                RestoreBulb();
                SampleLamps(lampScale);
            }
            if (hauntUntil <= 0f) return;
            hauntUntil = 0f;
            blackoutAt = -1f;
            if (hauntings != null) hauntings.ResetDoor();
            if (scares != null) scares.StopHauntAudio();
        }

        private float Blackout(float now)
        {
            if (blackoutAt < 0f) return 0f;
            float elapsed = now - blackoutAt;
            return Mathf.SmoothStep(0f, 1f, elapsed / .17f) *
                   Mathf.SmoothStep(1f, 0f, (elapsed - 1.8f) / (BlackoutSeconds - 1.8f));
        }

        private void Update()
        {
            if (HunterDecision.Looping) return;
            float blend = view != null ? view.ViewBlend : 1f;
            bool live = game.Phase == GameSession.ScreenState.Playing;
            if (live && Input.GetKeyDown(flashlightKey))
            {
                FlashlightOn = !FlashlightOn;
                if (click != null && click.clip != null) click.PlayOneShot(click.clip, AudioSettingsStore.Gain(AudioBus.Sfx));
            }
            if (live && hauntings == null && Time.time >= nextFlicker)
            {
                Flicker(Random.Range(.5f, 1.3f));
                nextFlicker = Time.time + Random.Range(20f, 45f);
            }
            float now = Time.unscaledTime;
            bool flickering = now < flickerUntil;
            float blackout = live ? Blackout(Time.time) : 0f;
            bool sample = dimIndex >= 0 || now >= nextLampSample || blackout != lastBlackout;
            lastBlackout = blackout;
            float stutter = 1f;
            if (sample)
            {
                nextLampSample = now + .10f;
                RefreshDifficulty();
                if (flickering) stutter = Stutter(now);
                SampleLamps(lampScale * stutter, blackout);
            }
            float fog = Mathf.Lerp(overheadFog, Mathf.Min(.103f, indoorFog * 2f * fogScale), blend);
            Color ambient = Ambient(blend, blackout);
            if (fog != lastFog) RenderSettings.fogDensity = lastFog = fog;
            RenderSettings.fogColor = Color.Lerp(FogColour, new Color(.17f, .19f, .222f), blend);
            if (ambient != lastAmbient) RenderSettings.ambientLight = lastAmbient = ambient;
            if (torch != null)
            {
                PlayerPerformanceTracker tracker = game.PerformanceTracker;
                bool charged = tracker != null ? tracker.FlashlightCharge > 0f : (game.Expedition == null || game.Expedition.Charge > 0f);
                bool enabled = charged && FlashlightOn && blend > .5f && (live || game.Phase == GameSession.ScreenState.Paused);
                if (torch.enabled != enabled) torch.enabled = enabled;
                if (!enabled) return;
                // Monsters close behind stutter the player's bulb, not unrelated room lamps.
                if (flickering ? !sample : atmosphere != null && atmosphere.BeingChased && atmosphere.NearestChaserDistance < 4.5f)
                    stutter = Stutter(now);
                float battery = tracker != null && tracker.FlashlightCharge < .2f ? .985f + .015f * Mathf.Sin(Time.time * 19) : 1;
                torch.intensity = flashlightIntensity * battery * stutter * (.96f + .04f * Mathf.PerlinNoise(now * 4f, 1.7f));
            }
        }

        // Keep ambient legibility, directional fill and the player's flashlight independent of the mains.
        private Color Ambient(float blend, float blackout) =>
            Color.Lerp(overheadAmbient, indoorAmbient * lampScale, blend) * Mathf.Lerp(1f, .35f, blackout);

        private static float Stutter(float time) => Mathf.PerlinNoise(time * 23f, 4.1f) > .45f ? 1f : .08f;

        private void OnDisable()
        {
            CancelHaunt();
            if (lastBlackout == 0f) return;
            lastBlackout = 0f;
            SampleLamps(lampScale);
            RenderSettings.ambientLight = lastAmbient = Ambient(view != null ? view.ViewBlend : 1f, 0f);
        }

        private void OnDestroy()
        {
            Night = false;
            if (previousShadowDistance >= 0) QualitySettings.shadowDistance = previousShadowDistance;
            if (previousPixelLights >= 0) QualitySettings.pixelLightCount = previousPixelLights;
            if (beamCookie != null) Destroy(beamCookie);
        }
    }
}
