using UnityEngine;

namespace SneakHouse
{
    [DisallowMultipleComponent, RequireComponent(typeof(Camera), typeof(ChaseCamera))]
    [DefaultExecutionOrder(-40)]
    public class ChaseAtmosphere : MonoBehaviour
    {
        [Header("Chase tension")]
        public bool horrorEnabled = true;
        [Range(0, 1)] public float effectIntensity = .9f;
        [Range(0, 1)] public float soundVolume = .85f;
        [Range(0, 1)] public float cameraShake = .7f;
        [Range(0, 1)] public float screenEffects = .9f;
        [Header("Sound layers")]
        public AudioSource heartbeat, breathing, drone, sting;
        public Material screenMaterial;

        public float Intensity { get; private set; }
        public float TargetIntensity { get; private set; }
        public float NearestChaserDistance { get; private set; } = float.PositiveInfinity;
        public bool BeingChased { get; private set; }
        public float VisualStrength => IsPlaying && horrorEnabled && chaseView != null ? Intensity * screenEffects * chaseView.ViewBlend : 0;
        public float ShakeDegrees => Quaternion.Angle(Quaternion.identity, lastTwist);
        public float HeartPulse { get; private set; }
        private bool IsPlaying => GameSession.Instance != null && GameSession.Instance.Phase == GameSession.ScreenState.Playing;
        private ChaseCamera chaseView;
        private Camera view;
        private Material screenInstance;
        private Vector3 lastShift;
        private GuardBrain signature;
        private float splitSince = -100;
        private float ScreenGain => IsPlaying && horrorEnabled && !HunterDecision.Looping && chaseView != null &&
            chaseView.isActiveAndEnabled && chaseView.IsFirstPerson ? screenEffects * effectIntensity * chaseView.ViewBlend : 0;
        private Vector3 appliedPosition;
        private Quaternion lastTwist = Quaternion.identity;
        private bool shifted, lensChanged, audioPaused, previousChase;
        private float baseFov, appliedFov, clock, accentSince = -100, nextAccent, pulseMix;

        private void Awake()
        {
            view = GetComponent<Camera>(); chaseView = GetComponent<ChaseCamera>();
            if (screenMaterial != null) screenInstance = new Material(screenMaterial);
            // Keep serialized scene links; retire the overlapping noise beds.
            if (breathing != null) { breathing.playOnAwake = false; breathing.Stop(); }
            if (drone != null) { drone.playOnAwake = false; drone.Stop(); }
            if (sting != null) { sting.playOnAwake = false; sting.Stop(); }
            if (heartbeat != null) { heartbeat.playOnAwake = false; heartbeat.priority = 185; }
        }

        private void Update() { RemoveCameraMotion(); }
        private void LateUpdate()
        {
            Tick(Time.deltaTime);
            ApplyCameraMotion();
        }

        public void Tick(float delta)
        {
            GameSession game = GameSession.Instance;
            if (HunterDecision.Looping || !horrorEnabled || effectIntensity <= 0 || game == null)
            { ResetEffects(); return; }
            if (game.Phase == GameSession.ScreenState.Paused)
            { PauseAudio(true); return; }
            if (game.Phase != GameSession.ScreenState.Playing || chaseView == null || !chaseView.isActiveAndEnabled)
            { ResetEffects(); return; }
            PauseAudio(false);
            delta = Mathf.Max(0, delta); clock += delta;
            BeingChased = false; NearestChaserDistance = float.PositiveInfinity;
            GuardBrain nearest = null;
            signature = null;
            int rank = 0;
            float closest = float.PositiveInfinity;
            foreach (GuardBrain guard in game.guards)
            {
                if (guard == null || !guard.isActiveAndEnabled) continue;
                float distance = Vector3.Distance(game.player.transform.position, guard.transform.position);
                bool inspection = guard.Inspecting && game.player.IsHidden && guard.InspectionTarget == game.player.Hiding.CurrentSpot;
                bool active = guard.Kind switch
                {
                    MonsterKind.Warden => guard.Focused,
                    MonsterKind.Hare => guard.Listening && guard.ListenAge < .85f && MonsterVoice.AudibleClick(guard.transform.position),
                    MonsterKind.Glutton => guard.WindingUp,
                    MonsterKind.Crawler => inspection,
                    MonsterKind.Sentry => SignatureRules.Stomp(guard.HeadingLocked, guard.StrikeProgress) > 0,
                    MonsterKind.Hollow => guard.GhostPhase > 0,
                    _ => false
                };
                if (active && ScreenGain > 0 && SignatureRules.Prefer(guard.WindingUp, inspection, distance, ref rank, ref closest))
                    signature = guard;
                if (!guard.IsThreat) continue;
                BeingChased = true;
                if (distance < NearestChaserDistance) { NearestChaserDistance = distance; nearest = guard; }
            }
            float danger = 0;
            if (BeingChased)
            {
                danger = Mathf.Lerp(.46f, 1, 1 - Mathf.InverseLerp(1.1f, 9, NearestChaserDistance));
                Vector3 toward = nearest.transform.position - game.player.transform.position; toward.y = 0;
                if (Vector3.Dot(chaseView.PlanarForward, toward.normalized) < -.3f) danger = Mathf.Min(1, danger + .06f);
            }
            else if (chaseView.IsFirstPerson) danger = Mathf.Lerp(.1f, .42f, MaxSuspicion(game));
            // Hiding stays tense: the heartbeat rises as a monster walks past the hiding spot.
            if (game.player.IsHidden)
                danger = Mathf.Max(game.player.Hiding.Compromised ? .3f : 0, .62f * Mathf.InverseLerp(7, 1.5f, NearestGuard(game)));
            TargetIntensity = danger * effectIntensity;
            Intensity = Mathf.MoveTowards(Intensity, TargetIntensity, delta * (TargetIntensity > Intensity ? 1.8f : .32f));

            if (BeingChased && !previousChase) splitSince = clock;
            if (BeingChased && !previousChase && clock >= nextAccent)
            {
                // Monster voices telegraph their own arrival. Retain only the camera accent.
                accentSince = clock; nextAccent = clock + 10;
            }
            previousChase = BeingChased;
            UpdateAudio(delta, game.player.IsHidden);
            float phase = heartbeat != null && heartbeat.isPlaying && heartbeat.clip != null
                ? heartbeat.time / heartbeat.clip.length : -1f;
            HeartPulse = phase < 0f ? 0f
                : Mathf.Exp(-Mathf.Pow((phase - .04f) * 22, 2)) + .65f * Mathf.Exp(-Mathf.Pow((phase - .28f) * 24, 2));
        }

        private static float MaxSuspicion(GameSession game)
        {
            float most = 0;
            foreach (GuardBrain guard in game.guards)
                if (guard != null && guard.isActiveAndEnabled) most = Mathf.Max(most, guard.Suspicion);
            return Mathf.Clamp01(most);
        }
        private static float NearestGuard(GameSession game)
        {
            float nearest = float.PositiveInfinity;
            foreach (GuardBrain guard in game.guards)
                if (guard != null && guard.isActiveAndEnabled)
                    nearest = Mathf.Min(nearest, Vector3.Distance(guard.transform.position, game.player.transform.position));
            return nearest;
        }
        private void UpdateAudio(float delta, bool hidden)
        {
            if (heartbeat == null || heartbeat.clip == null) return;
            float pressure = BeingChased || hidden
                ? Mathf.InverseLerp(.32f, .82f, TargetIntensity) : 0f;
            pulseMix = Mathf.MoveTowards(pulseMix, pressure, delta * 2.4f);
            heartbeat.volume = pulseMix * .16f * soundVolume * AudioSettingsStore.Gain(AudioBus.Sfx) * SoundPool.BackgroundGain;
            heartbeat.pitch = Mathf.Lerp(.94f, 1.18f, pulseMix);
            if (heartbeat.volume >= .001f)
            {
                if (!heartbeat.isPlaying) heartbeat.Play();
            }
            else if (heartbeat.isPlaying) heartbeat.Stop();
        }
        private void PauseAudio(bool paused)
        {
            if (audioPaused == paused) return;
            if (heartbeat != null) { if (paused) heartbeat.Pause(); else heartbeat.UnPause(); }
            audioPaused = paused;
        }

        private void ApplyCameraMotion()
        {
            if (HunterDecision.Looping || !IsPlaying || !horrorEnabled || chaseView == null || !chaseView.isActiveAndEnabled) return;
            float stomp = signature != null && signature.Kind == MonsterKind.Sentry
                ? SignatureRules.Stomp(signature.HeadingLocked, signature.StrikeProgress) * ScreenGain * cameraShake : 0;
            float amount = Intensity * chaseView.ViewBlend * cameraShake;
            if (amount + stomp > .001f)
            {
                float x = (Mathf.PerlinNoise(clock * 11, 1.3f) - .5f) * 2;
                float y = (Mathf.PerlinNoise(5.7f, clock * 9) - .5f) * 2;
                float roll = (Mathf.PerlinNoise(clock * 5, 12.4f) - .5f) * 2;
                float accent = Mathf.Exp(-Mathf.Max(0, clock - accentSince) * 8) * Mathf.Sin((clock - accentSince) * 34);
                lastShift = (transform.right * x + transform.up * y) * (.007f * amount) - transform.up * (.14f * stomp);
                lastTwist = Quaternion.Euler((x * .85f + accent * .8f) * amount + stomp * 3.6f,
                    y * .6f * amount, roll * .16f * amount);
                transform.position += lastShift; transform.rotation *= lastTwist;
                appliedPosition = transform.position; shifted = true;
            }
            if (chaseView.ViewBlend > .999f && !view.orthographic && cameraShake > 0)
            {
                baseFov = view.fieldOfView;
                view.fieldOfView = baseFov - Intensity * cameraShake * 2.6f + HeartPulse * .22f * Intensity * cameraShake;
                if (signature != null && signature.Kind == MonsterKind.Glutton)
                    view.fieldOfView -= 14f * Mathf.SmoothStep(0, 1, signature.StrikeProgress / .78f) * ScreenGain * cameraShake;
                appliedFov = view.fieldOfView;
                lensChanged = true;
            }
        }
        private void RemoveCameraMotion()
        {
            if (shifted)
            {
                // The base camera may already have restored its pose when disabled.
                if (Vector3.Distance(transform.position, appliedPosition) < .0001f)
                { transform.position -= lastShift; transform.rotation *= Quaternion.Inverse(lastTwist); }
                shifted = false; lastShift = Vector3.zero; lastTwist = Quaternion.identity;
            }
            if (lensChanged && view != null)
            {
                if (Mathf.Abs(view.fieldOfView - appliedFov) < .001f) view.fieldOfView = baseFov;
                lensChanged = false;
            }
        }

        private void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            if (screenInstance == null || !screenInstance.shader.isSupported || ScreenGain < .001f)
            { Graphics.Blit(source, destination); return; }
            var tracker = GameSession.Instance.PerformanceTracker;
            float sanity = tracker != null ? tracker.Sanity : 1;
            SignatureRules.Grade(sanity, out float vignette, out float fade);
            Vector4 tell = Vector4.zero;
            if (signature != null && signature.isActiveAndEnabled)
            {
                Vector3 point = view.WorldToViewportPoint(signature.transform.position + Vector3.up * 1.35f);
                switch (signature.Kind)
                {
                    case MonsterKind.Warden: tell = new Vector4(1, signature.Suspicion, 0, 0); break;
                    case MonsterKind.Hare:
                        float side = Vector3.Dot(transform.right, (signature.transform.position - transform.position).normalized);
                        tell = new Vector4(2, signature.ListenAge / .85f, .5f + side * .55f, .5f);
                        break;
                    case MonsterKind.Crawler: tell = new Vector4(3, signature.InspectionProgress, 0, 0); break;
                    case MonsterKind.Sentry:
                        tell = new Vector4(5, SignatureRules.Stomp(signature.HeadingLocked, signature.StrikeProgress), 0, 0);
                        break;
                    case MonsterKind.Hollow:
                        if (point.z > 0) tell = new Vector4(4, signature.GhostPhase, point.x, point.y);
                        break;
                }
            }
            screenInstance.SetVector("_Tell", tell);
            screenInstance.SetVector("_Grade", new Vector4(vignette, fade, 1 - sanity, ScreenGain));
            screenInstance.SetFloat("_Surge", Mathf.Clamp01(1 - (clock - splitSince) / .35f) * ScreenGain);
            screenInstance.SetFloat("_Intensity", VisualStrength);
            screenInstance.SetFloat("_Pulse", HeartPulse);
            screenInstance.SetFloat("_Clock", clock);
            RenderTexture glow = RenderTexture.GetTemporary(Mathf.Max(1, source.width / 4),
                Mathf.Max(1, source.height / 4), 0, source.format);
            try
            {
                glow.filterMode = FilterMode.Bilinear;
                Graphics.Blit(source, glow, screenInstance, 1);
                screenInstance.SetTexture("_Glow", glow);
                Graphics.Blit(source, destination, screenInstance, 0);
            }
            finally { RenderTexture.ReleaseTemporary(glow); }
        }

        private void ResetEffects()
        {
            signature = null; splitSince = -100;
            RemoveCameraMotion(); Intensity = TargetIntensity = HeartPulse = pulseMix = 0;
            BeingChased = previousChase = audioPaused = false;
            NearestChaserDistance = float.PositiveInfinity;
            if (heartbeat != null) heartbeat.Stop();
        }
        private void OnDisable() { ResetEffects(); }
        private void OnDestroy() { if (screenInstance != null) Destroy(screenInstance); }
    }
}
