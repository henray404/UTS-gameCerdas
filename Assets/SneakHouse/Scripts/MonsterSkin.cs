using UnityEngine;

namespace SneakHouse
{
    [DefaultExecutionOrder(50), DisallowMultipleComponent, RequireComponent(typeof(GuardBrain))]
    public class MonsterSkin : MonoBehaviour
    {
        private GuardBrain guard;
        private Animator skinned;
        private Light glow;
        private SkinnedMeshRenderer body, echo;
        private Material effectMaterial;
        private MaterialPropertyBlock eyes;
        private Transform pupilL, pupilR;
        private Vector3 scaleL, scaleR;
        private int eyeSlot = -1;
        private bool frozen, focused, planted, dripping;
        private Quaternion fixedHead;
        private LineRenderer[] lines;
        private ParticleSystem dust;
        private Material moteMaterial;
        private Texture2D moteTexture;
        private readonly ParticleSystem.Particle[] specks = new ParticleSystem.Particle[56];
        private Vector3 origin, direction;
        private float burstAt = -100;
        private readonly Vector3[] releases = new Vector3[3];
        private readonly float[] releasedAt = new float[3];
        private float floorY;
        private float seed, stalk, reach, idle, leftSide;
        private PoseBone head, chest, left, right, jaw, earLeft, earRight, hookedForearm;
        internal Transform Head => head.Joint;

        private struct PoseBone
        {
            internal Transform Joint;
            private Quaternion sampled;
            private bool offset;

            internal void Turn(Vector3 degrees, Quaternion facing, Quaternion inverseFacing)
            {
                if (Joint == null || degrees == Vector3.zero) return;
                sampled = Joint.localRotation;
                offset = true;
                Joint.rotation = facing * Quaternion.Euler(degrees) * inverseFacing * Joint.rotation;
            }

            internal void Hold(Quaternion rotation)
            {
                sampled = Joint.localRotation;
                offset = true;
                Joint.rotation = rotation;
            }

            internal void Restore()
            {
                if (!offset) return;
                if (Joint != null) Joint.localRotation = sampled;
                offset = false;
            }
        }

        public static string NameFor(string original)
        {
            switch (original)
            {
                case "Bogo": return "The Warden";
                case "Judy": return "The Hare";
                case "Clawhauser": return "The Glutton";
                case "Spike": return "The Crawler";
                case "Stan": return "The Hollow Man";
                default: return string.IsNullOrEmpty(original) ? "The Thing" : original;
            }
        }

        private void Awake()
        {
            guard = GetComponent<GuardBrain>();
            seed = Random.value * 50;
            guard.characterName = NameFor(guard.characterName);
        }

        // Restore even the ear and forearm channels that some clips don't key.
        private void Update()
        {
            RestorePose();
            bool freeze = !HunterDecision.Looping && guard.isActiveAndEnabled && guard.Kind == MonsterKind.Hare && guard.Listening;
            if (skinned != null && (freeze || frozen)) skinned.speed = freeze ? 0 : guard.acting.PlaybackRate;
            frozen = freeze;
        }

        private void RestorePose()
        {
            head.Restore(); chest.Restore(); left.Restore(); right.Restore(); jaw.Restore();
            earLeft.Restore(); earRight.Restore(); hookedForearm.Restore();
        }

        private void Apply(Animator animator)
        {
            if (glow != null)
            {
                glow.enabled = false;
                Destroy(glow.gameObject);
            }
            ClearDetails();
            skinned = animator;
            idle = 0;
            var rig = HouseCast.Dress(animator, HouseCast.Model(guard.Kind), guard.hunter != null);
            body = animator.GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (guard.Kind == MonsterKind.Warden)
            {
                eyes = new MaterialPropertyBlock();
                eyeSlot = System.Array.FindIndex(body.sharedMaterials, m => m.name is "HH_Eye" or "Hunter");
                rig.TryGetValue("face_pupil.L", out pupilL);
                rig.TryGetValue("face_pupil.R", out pupilR);
                if (pupilL != null) scaleL = pupilL.localScale;
                if (pupilR != null) scaleR = pupilR.localScale;
            }
            bool armored = guard.Kind == MonsterKind.Sentry;
            head.Joint = rig["head"];
            chest.Joint = rig[armored ? "spine" : "chest"];
            left.Joint = rig[armored ? "upperarm.L" : "upper_arm.L"];
            right.Joint = rig[armored ? "upperarm.R" : "upper_arm.R"];
            rig.TryGetValue(armored ? "jaw" : "face_mouth_open", out jaw.Joint);
            rig.TryGetValue("ear.L", out earLeft.Joint);
            rig.TryGetValue("ear.R", out earRight.Joint);
            rig.TryGetValue("forearm.R", out hookedForearm.Joint);
            leftSide = Mathf.Sign(Vector3.Dot(left.Joint.position - right.Joint.position, transform.right));
            glow = new GameObject("Eye glow").AddComponent<Light>();
            glow.transform.position = Head.position + transform.forward * .28f + Vector3.up * .09f;
            glow.transform.SetParent(Head, true);
            glow.type = LightType.Point;
            glow.color = guard.hunter != null ? new Color(.55f, .82f, 1) : new Color(1, .13f, .06f);
            glow.range = 1.6f; glow.shadows = LightShadows.None;
        }

        private void LateUpdate()
        {
            if (HunterDecision.Looping || !guard.isActiveAndEnabled || guard.acting == null || guard.acting.animator == null)
            {
                HideDetails();
                return;
            }
            if (GameSession.Instance != null && GameSession.Instance.Paused) return;
            if (guard.acting.animator != skinned) Apply(guard.acting.animator);
            // Attack wind-up and the Sentry Bull's planted charge wind-up share the same visible tell.
            bool attacking = guard.WindingUp;
            float now = Time.time;
            float restingGlow = guard.Kind == MonsterKind.Hollow ? .25f : .44f;
            glow.intensity = (focused ? 4.2f : attacking ? 3f : guard.IsThreat ? 1.65f : restingGlow) * (.8f + .2f * Mathf.PerlinNoise(now * 3, seed));
            glow.enabled = true;
            Pose(attacking, now + seed);
            Details(now);
        }

        private void Pose(bool attacking, float time)
        {
            var state = guard.State;
            float dt = Time.deltaTime;
            bool tracking = state is GuardBrain.Mode.Investigate or GuardBrain.Mode.Search or GuardBrain.Mode.CheckHidingSpot;
            stalk = Mathf.MoveTowards(stalk, tracking ? 1f : 0f, dt * 3f);
            bool resting = !guard.IsThreat && state != GuardBrain.Mode.Retreat &&
                (guard.acting.CurrentState is "Idle" or "LookAround");
            idle = Mathf.MoveTowards(idle, resting ? 1f : 0f, dt * 5f);

            float t = guard.StrikeProgress;
            float wind = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / .78f));
            reach = attacking ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.63f, .96f, t)) : Mathf.MoveTowards(reach, 0, dt * 4f);
            // The existing wind-up/reach must own the silhouette at contact.
            float outline = 1f - Mathf.Clamp01(wind + reach);
            float life = idle * outline;
            float sweep = 18f * stalk + 34f * wind + 78f * reach;
            Vector3 torso = new(10f * stalk - 15f * wind + 22f * reach, 0, 0);
            Vector3 mask = new(8f * wind - 11f * reach - 6f * stalk, 0,
                stalk > 0 ? Mathf.Sin(time * (guard.Kind == MonsterKind.Hare ? 5f : 2f)) * 12f * stalk : 0);
            Vector3 armL = new(-sweep, 0, 0), armR = new(-sweep * .88f, 0, 0);
            Vector3 pinnaL = default, pinnaR = default, hook = default;
            float mouth = 23f * wind + 32f * reach;

            switch (guard.Kind)
            {
                case MonsterKind.Hollow:
                    // One shoulder carries the coat. The other hangs clear; the mask turns last.
                    float drift = life > 0 ? Beat(time, 7.4f, 1.1f, 1.7f) * life : 0;
                    torso.z += 5f * leftSide * outline;
                    mask.y -= 5f * outline - 12f * drift;
                    mask.z += 17f - 6f * drift;
                    armL.x += 8f * outline;
                    armL.z -= 3f * leftSide * outline;
                    armR.x -= 7f * outline + 4f * drift;
                    armR.z -= 12f * leftSide * outline;
                    break;
                case MonsterKind.Hare:
                    if (guard.Listening)
                    {
                        torso = mask = armL = armR = Vector3.zero;
                        pinnaL = new Vector3(-19, 12, -9 * leftSide);
                        pinnaR = Vector3.Lerp(new Vector3(-15, 0, 17 * leftSide), new Vector3(-24, -8, 0),
                            Mathf.InverseLerp(.09f, .21f, guard.ListenAge));
                        break;
                    }
                    // Intact ear locks on before the broken ear follows.
                    float listen = life > 0 ? Beat(time, 4.6f, .13f, .82f) * life : 0;
                    float lag = life > 0 ? Beat(time - .2f, 4.6f, .22f, .65f) * life : 0;
                    mask.y += 8f * listen;
                    mask.z -= 9f;
                    pinnaL = new(-3f * outline - 13f * listen, 12f * listen, -7f * leftSide * outline);
                    pinnaR = new(-15f * outline + 5f * lag, 0, 17f * leftSide * outline + 6f * leftSide * lag);
                    break;
                case MonsterKind.Crawler:
                    // One forearm reaches under the ribcage; the opposite elbow opens a gap.
                    float coil = life > 0 ? Beat(time, 4.9f, .94f, .65f) * life : 0;
                    torso.x += 23f + 6f * coil;
                    torso.z -= 4f * leftSide * outline;
                    mask.x -= 5f * outline + 7f * coil;
                    mask.z += 8f * leftSide * outline;
                    armL.z += (10f + 3f * idle) * leftSide * outline;
                    armR.x -= 11f * outline + 5f * coil;
                    hook = new(-9f * outline - 4f * coil, 0, 9f * leftSide * outline);
                    break;
                case MonsterKind.Glutton:
                    float breath = life > 0 ? Beat(time, 4.4f, 1.35f, 1.7f) * life : 0;
                    torso.x -= 3f * breath;
                    mouth += 6f * breath;
                    break;
                case MonsterKind.Sentry:
                    if (guard.State == GuardBrain.Mode.Charge) mask.x += 24;
                    mask.y += life > 0 ? 5f * Beat(time, 5.8f, .7f, 1.6f) * life : 0;
                    break;
                default:
                    // Square coat, uneven hands and a counter-turned skull; no full-body idle bob.
                    float brace = life > 0 ? Beat(time, 5.2f, 1.15f, 1.55f) * life : 0;
                    torso.x -= 3f * brace;
                    torso.z += 5f * leftSide * outline;
                    mask.x += 2f * brace;
                    mask.y -= 7f * leftSide * outline;
                    mask.z -= 10f * leftSide * outline;
                    armL.z += (8f * outline + 3f * brace) * leftSide;
                    armR.x += 6f * outline;
                    mouth += 3f * brace;
                    break;
            }

            Quaternion facing = transform.rotation;
            Quaternion inverseFacing = Quaternion.Inverse(facing);
            chest.Turn(torso, facing, inverseFacing);
            if (guard.Kind == MonsterKind.Warden && guard.Focused && !attacking)
            {
                if (!focused) fixedHead = inverseFacing * Head.rotation;
                head.Hold(facing * fixedHead);
            }
            else head.Turn(mask, facing, inverseFacing);
            left.Turn(armL, facing, inverseFacing);
            right.Turn(armR, facing, inverseFacing);
            jaw.Turn(new Vector3(mouth, 0, 0), facing, inverseFacing);
            earLeft.Turn(pinnaL, facing, inverseFacing);
            earRight.Turn(pinnaR, facing, inverseFacing);
            hookedForearm.Turn(hook, facing, inverseFacing);
        }

        private void Details(float now)
        {
            switch (guard.Kind)
            {
                case MonsterKind.Warden:
                    Focus(guard.Focused);
                    break;
                case MonsterKind.Hollow:
                    Ghost(guard.GhostPhase);
                    break;
                case MonsterKind.Glutton:
                    float t = guard.StrikeProgress;
                    // The Glutton mesh weights its vertical mouth to the torso, not the facial rig.
                    Vector3 chin = chest.Joint.position + transform.forward * .68f;
                    if (guard.WindingUp)
                    {
                        EnsureLines(3, .016f, new Color(.94f, .91f, .69f, .76f));
                        if (!dripping)
                        {
                            floorY = transform.position.y + .025f;
                            direction = transform.forward;
                            for (int i = 0; i < lines.Length; i++) releasedAt[i] = float.PositiveInfinity;
                        }
                        for (int i = 0; i < lines.Length; i++)
                        {
                            LineRenderer strand = lines[i];
                            strand.enabled = body.enabled;
                            float side = i - 1;
                            Vector3 lip = chin + transform.right * (side * .102f) + Vector3.up * (.035f * side);
                            float detach = i == 0 ? .38f : i == 1 ? .84f : .61f;
                            float stretch = Mathf.Clamp01(t / detach);
                            float length = .075f + stretch * (i == 1 ? .43f : .23f + side * .06f);
                            length *= 1 - .72f * Mathf.SmoothStep(0, 1, (t - detach) * 9);
                            for (int j = 0; j < strand.positionCount; j++)
                            {
                                float u = j / (strand.positionCount - 1f);
                                Vector3 point = lip - Vector3.up * (length * u)
                                    + direction * (.065f * u * (2 - u))
                                    + transform.right * (u * (.047f * Mathf.Sin(now * 9 + i * 2) - side * .05f * u));
                                strand.SetPosition(j, point);
                                if (j == strand.positionCount - 1 && t >= detach && float.IsPositiveInfinity(releasedAt[i]))
                                {
                                    releases[i] = point;
                                    releasedAt[i] = now;
                                    burstAt = now;
                                }
                            }
                        }
                    }
                    else if (dripping)
                        foreach (var line in lines) line.enabled = false;
                    dripping = guard.WindingUp;
                    Particles(now - burstAt, false, true);
                    break;
                case MonsterKind.Crawler:
                    if (guard.Inspecting)
                    {
                        HidingSpot spot = guard.InspectionTarget;
                        origin = (spot.anchor != null ? spot.anchor.position : spot.transform.position) + Vector3.up * .23f;
                        direction = Head.position + transform.forward * .23f - origin;
                    }
                    Particles(guard.Inspecting ? guard.InspectionProgress : 1, true, false);
                    break;
                case MonsterKind.Sentry:
                    if (guard.HeadingLocked && !planted)
                    {
                        burstAt = now;
                        direction = guard.LockedDirection;
                        origin = transform.position + Vector3.up * .025f;
                        EnsureLines(2, .105f, new Color(1, .49f, .09f, 1));
                        for (int i = 0; i < 2; i++)
                        {
                            Vector3 hoof = origin + Vector3.Cross(Vector3.up, direction) * (i == 0 ? -.3f : .3f);
                            lines[i].SetPosition(0, hoof + direction * .83f);
                            lines[i].SetPosition(1, hoof - direction * .48f);
                        }
                    }
                    planted = guard.HeadingLocked;
                    if (lines != null)
                        foreach (var line in lines) line.enabled = now - burstAt < 1.6f && body.enabled;
                    Particles(now - burstAt, false, false);
                    break;
            }
        }

        private void Focus(bool active)
        {
            if (focused == active) return;
            focused = active;
            if (active) eyes.SetColor("_Color", new Color(3, 1.65f, .16f));
            if (eyeSlot >= 0 && body != null) body.SetPropertyBlock(active ? eyes : null, eyeSlot);
            Vector3 slit = active ? new Vector3(2.65f, .45f, .65f) : Vector3.one;
            if (pupilL != null) pupilL.localScale = Vector3.Scale(scaleL, slit);
            if (pupilR != null) pupilR.localScale = Vector3.Scale(scaleR, slit);
            if (glow == null) return;
            glow.color = active ? new Color(1, .61f, .16f) :
                guard.hunter != null ? new Color(.55f, .82f, 1) : new Color(1, .13f, .06f);
        }

        private void Ghost(float phase)
        {
            if (phase > 0 && echo == null)
            {
                echo = new GameObject("Glare echo").AddComponent<SkinnedMeshRenderer>();
                echo.transform.SetParent(body.transform, false);
                echo.gameObject.layer = body.gameObject.layer;
                echo.sharedMesh = body.sharedMesh;
                echo.rootBone = body.rootBone;
                echo.bones = body.bones;
                echo.localBounds = body.localBounds;
                echo.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                effectMaterial = new Material(Resources.Load<Shader>("Horror/GlareEcho"));
                Material[] slots = body.sharedMaterials;
                for (int i = 0; i < slots.Length; i++) slots[i] = effectMaterial;
                echo.sharedMaterials = slots;
            }
            if (echo == null) return;
            echo.enabled = phase > 0 && body.enabled;
            if (echo.enabled) effectMaterial.SetVector("_Offset", transform.right * (.36f + .34f * phase) - transform.forward * .12f);
        }

        private void EnsureLines(int count, float width, Color colour)
        {
            if (lines != null) return;
            effectMaterial = new Material(Shader.Find("Sprites/Default"));
            effectMaterial.color = new Color(1.65f, 1.45f, 1.25f, 1);
            lines = new LineRenderer[count];
            for (int i = 0; i < count; i++)
            {
                LineRenderer line = lines[i] = new GameObject("Strike trail").AddComponent<LineRenderer>();
                line.transform.SetParent(transform, false);
                line.sharedMaterial = effectMaterial;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.useWorldSpace = true;
                line.positionCount = count == 3 ? 9 : 2;
                line.startWidth = width;
                line.endWidth = width * .55f;
                line.startColor = line.endColor = colour;
                if (count == 3)
                {
                    effectMaterial.color = Color.white;
                    line.numCapVertices = 4;
                    line.widthCurve = new AnimationCurve(new Keyframe(0, 1), new Keyframe(.6f, .45f),
                        new Keyframe(.87f, .6f), new Keyframe(1, 1.65f));
                    line.widthMultiplier = width;
                    line.endColor = new Color(1, .98f, .85f, .94f);
                }
            }
        }

        // Sample motes from the inspection clock, including at empty spots.
        private void Particles(float age, bool sniff, bool drops)
        {
            if ((!dripping && age >= (sniff ? 1 : .62f)) || !body.enabled)
            {
                if (dust != null && dust.particleCount > 0) dust.Clear();
                return;
            }
            if (dust == null)
            {
                dust = new GameObject("Motes").AddComponent<ParticleSystem>();
                dust.transform.SetParent(transform, false);
                dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = dust.main;
                main.playOnAwake = false;
                main.loop = true;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                var emission = dust.emission;
                emission.enabled = false;
                // A soft disc keeps the wider particles from reading as solid squares.
                moteTexture = new Texture2D(32, 32, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                {
                    float radius = new Vector2(x - 15.5f, y - 15.5f).magnitude / 15;
                    float alpha = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(drops ? .62f : .23f, 1, radius));
                    moteTexture.SetPixel(x, y, new Color(1, 1, 1, alpha));
                }
                moteTexture.Apply(false, true);
                moteMaterial = new Material(Shader.Find("Sprites/Default"))
                {
                    mainTexture = moteTexture, color = drops ? Color.white : new Color(1.5f, 1.4f, 1.25f, 1)
                };
                dust.GetComponent<ParticleSystemRenderer>().sharedMaterial = moteMaterial;
                dust.Play();
            }
            if (drops)
            {
                int visible = 0;
                for (int i = 0; i < releases.Length; i++)
                {
                    float elapsed = Time.time - releasedAt[i];
                    if (elapsed < 0) continue;
                    float fall = Mathf.Sqrt(Mathf.Max(0, releases[i].y - floorY) / 4.905f);
                    float splash = elapsed - fall;
                    if (splash >= .18f) continue;
                    Vector3 point = releases[i] + direction * (.24f * Mathf.Min(elapsed, fall));
                    point.y = Mathf.Max(floorY, releases[i].y - 4.905f * elapsed * elapsed);
                    for (int k = 0; k < (splash < 0 ? 1 : 5); k++)
                    {
                        float angle = i + 2.4f * k;
                        Vector3 offset = splash < 0 ? Vector3.zero :
                            new Vector3(Mathf.Cos(angle), 4.905f * (.18f - splash), Mathf.Sin(angle)) * splash;
                        specks[visible++] = new ParticleSystem.Particle
                        {
                            position = point + offset, startSize = splash < 0 ? .044f : .031f * (1 - splash / .18f),
                            startColor = new Color(1, .97f, .78f, .92f), startLifetime = 1, remainingLifetime = 1
                        };
                    }
                }
                dust.SetParticles(specks, visible);
                return;
            }
            int count = specks.Length;
            for (int i = 0; i < count; i++)
            {
                float t = sniff ? Mathf.Repeat(age * 2 + i / (float)count, 1) : age / .62f;
                Vector3 radial = new Vector3(Mathf.Cos(2.4f * i), 0, Mathf.Sin(2.4f * i));
                float speed = .45f + .055f * (i % 11);
                Vector3 point;
                if (sniff)
                    point = origin + direction * t + (radial + Vector3.up * Mathf.Sin(i + t * 8)) * (.26f * (1 - t));
                else
                    point = origin + (radial * speed + direction * .32f) * t
                        + Vector3.up * (2.4f * t * (speed - t));
                specks[i] = new ParticleSystem.Particle
                {
                    position = point, startSize = (sniff ? .078f : .135f) * speed * Mathf.Sin(Mathf.PI * t),
                    startColor = sniff ? new Color(1, .79f, .46f, .79f) : new Color(1, .56f, .18f, .78f),
                    startLifetime = 1, remainingLifetime = 1
                };
            }
            dust.SetParticles(specks, count);
        }

        private void HideDetails()
        {
            if (focused) Focus(false);
            planted = dripping = false;
            burstAt = -100;
            if (glow != null) glow.enabled = false;
            if (echo != null) echo.enabled = false;
            if (lines != null) foreach (var line in lines) if (line != null) line.enabled = false;
            if (dust != null) dust.Clear();
        }

        private void ClearDetails()
        {
            HideDetails();
            if (echo != null) Destroy(echo.gameObject);
            if (dust != null) Destroy(dust.gameObject);
            if (lines != null) foreach (var line in lines) if (line != null) Destroy(line.gameObject);
            lines = null;
            echo = null;
            dust = null;
            if (moteMaterial != null) Destroy(moteMaterial);
            if (moteTexture != null) Destroy(moteTexture);
            moteMaterial = null;
            moteTexture = null;
            if (effectMaterial != null) Destroy(effectMaterial);
            effectMaterial = null;
        }

        private void OnDestroy() => ClearDetails();

        // Give each gesture dead time; constant swaying makes a waiting monster look like a loop.
        private static float Beat(float time, float period, float rise, float fall)
        {
            float elapsed = Mathf.Repeat(time, period);
            if (elapsed >= rise + fall) return 0;
            return elapsed < rise ? Mathf.SmoothStep(0, 1, elapsed / rise) : Mathf.SmoothStep(1, 0, (elapsed - rise) / fall);
        }

        private void OnEnable() { if (glow != null) glow.enabled = true; }

        private void OnDisable()
        {
            RestorePose();
            HideDetails();
            if (frozen && skinned != null) skinned.speed = guard.acting.PlaybackRate;
            frozen = false;
        }
    }
}
