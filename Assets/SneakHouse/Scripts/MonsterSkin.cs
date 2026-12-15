using UnityEngine;

namespace SneakHouse
{
    [DisallowMultipleComponent, RequireComponent(typeof(GuardBrain))]
    public class MonsterSkin : MonoBehaviour
    {
        private GuardBrain guard;
        private Animator skinned;
        private Light glow;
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
        private void Update() => RestorePose();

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
            skinned = animator;
            idle = 0;
            var rig = HouseCast.Dress(animator, HouseCast.Model(guard.Kind), guard.hunter != null);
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
            if (guard.acting == null || guard.acting.animator == null || HunterDecision.Looping) return;
            if (guard.acting.animator != skinned) Apply(guard.acting.animator);
            // Attack wind-up and the Sentry Bull's planted charge wind-up share the same visible tell.
            bool attacking = guard.WindingUp;
            float now = Time.time;
            float restingGlow = guard.Kind == MonsterKind.Hollow ? .25f : .44f;
            glow.intensity = (attacking ? 2.4f : guard.IsThreat ? 1.1f : restingGlow) * (.8f + .2f * Mathf.PerlinNoise(now * 3, seed));
            Pose(attacking, now + seed);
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
            head.Turn(mask, facing, inverseFacing);
            left.Turn(armL, facing, inverseFacing);
            right.Turn(armR, facing, inverseFacing);
            jaw.Turn(new Vector3(mouth, 0, 0), facing, inverseFacing);
            earLeft.Turn(pinnaL, facing, inverseFacing);
            earRight.Turn(pinnaR, facing, inverseFacing);
            hookedForearm.Turn(hook, facing, inverseFacing);
        }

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
            if (glow != null) glow.enabled = false;
        }
    }
}
