using UnityEngine;

namespace SneakHouse
{
    [DisallowMultipleComponent, RequireComponent(typeof(GuardBrain))]
    public class MonsterSkin : MonoBehaviour
    {
        private GuardBrain guard;
        private Animator skinned;
        private AudioSource growl;
        private Light glow;
        private float seed, stalk, reach, nextClick;
        private bool growlStarted, winding;
        private AudioClip click;
        private Transform head, chest, left, right, jaw;
        private Quaternion headBase, chestBase, leftBase, rightBase, jawBase;
        private bool posed;
        internal Transform Head => head;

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
            growl = gameObject.AddComponent<AudioSource>();
            growl.clip = Resources.Load<AudioClip>("Horror/Audio/monster-loop");
            click = Resources.Load<AudioClip>("Horror/Audio/estate-latch");
            growl.loop = true; growl.playOnAwake = false; growl.dopplerLevel = 0;
            growl.spatialBlend = 1; growl.rolloffMode = AudioRolloffMode.Linear;
            growl.minDistance = 1; growl.maxDistance = 13;
        }

        // Remove last frame's additive offsets before Animator sampling, including bones without curves.
        private void Update()
        {
            if (!posed || head == null) return;
            head.localRotation = headBase;
            chest.localRotation = chestBase;
            left.localRotation = leftBase;
            right.localRotation = rightBase;
            if (jaw != null) jaw.localRotation = jawBase;
            posed = false;
        }

        private void Apply(Animator animator)
        {
            skinned = animator;
            var rig = HouseCast.Dress(animator, HouseCast.Model(guard.Kind), guard.hunter != null);
            bool armored = guard.Kind == MonsterKind.Sentry;
            head = rig["head"]; chest = rig[armored ? "spine" : "chest"];
            left = rig[armored ? "upperarm.L" : "upper_arm.L"];
            right = rig[armored ? "upperarm.R" : "upper_arm.R"];
            rig.TryGetValue(armored ? "jaw" : "face_mouth_open", out jaw);
            glow = new GameObject("Eye glow").AddComponent<Light>();
            glow.transform.position = head.position + transform.forward * .28f + Vector3.up * .09f;
            glow.transform.SetParent(head, true);
            glow.type = LightType.Point;
            glow.color = guard.hunter != null ? new Color(.55f, .82f, 1) : new Color(1, .13f, .06f);
            glow.range = 1.6f; glow.shadows = LightShadows.None;
            growl.pitch = guard.Kind switch
            {
                MonsterKind.Hare => 1.43f, MonsterKind.Crawler => 1.18f, MonsterKind.Glutton => .66f,
                MonsterKind.Sentry => .74f, MonsterKind.Hollow => 1.04f, _ => .87f
            };
        }

        private void LateUpdate()
        {
            if (guard.acting == null || guard.acting.animator == null || HunterDecision.Looping) return;
            if (guard.acting.animator != skinned) Apply(guard.acting.animator);
            // Attack wind-up and the Sentry Bull's planted charge wind-up share the same visible tell.
            bool attacking = guard.WindingUp;
            glow.intensity = (attacking ? 2.4f : guard.IsThreat ? 1.1f : .52f) * (.8f + .2f * Mathf.PerlinNoise(Time.time * 3, seed));
            GameSession game = GameSession.Instance;
            bool live = game != null && game.Phase == GameSession.ScreenState.Playing;
            if (!live && growl.isPlaying) growl.Pause();
            if (live)
            {
                if (!growl.isPlaying)
                {
                    if (growlStarted) growl.UnPause();
                    else { growl.time = Random.Range(0, growl.clip.length * .9f); growl.Play(); growlStarted = true; }
                }
                growl.volume = Mathf.MoveTowards(growl.volume, guard.IsThreat ? .85f : .45f, Time.deltaTime);
                if ((attacking && !winding) || (guard.hunter != null && Time.time >= nextClick))
                {
                    growl.PlayOneShot(click, attacking ? 1f : .55f);
                    nextClick = Time.time + 2.8f;
                }
                winding = attacking;
            }
            Pose(attacking);
        }

        private void Pose(bool attacking)
        {
            headBase = head.localRotation; chestBase = chest.localRotation;
            leftBase = left.localRotation; rightBase = right.localRotation;
            if (jaw != null) jawBase = jaw.localRotation;
            posed = true;
            bool tracking = guard.State is GuardBrain.Mode.Investigate or GuardBrain.Mode.Search or GuardBrain.Mode.CheckHidingSpot;
            stalk = Mathf.MoveTowards(stalk, tracking ? 1 : 0, Time.deltaTime * 3);
            float t = guard.StrikeProgress;
            float wind = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / .78f));
            reach = attacking ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.63f, .96f, t)) : Mathf.MoveTowards(reach, 0, Time.deltaTime * 4);
            float sway = Mathf.Sin(Time.time * (guard.Kind == MonsterKind.Hare ? 5 : 2) + seed);
            float tilt = guard.Kind == MonsterKind.Hollow ? 17f : guard.Kind == MonsterKind.Hare ? -9f : 0;
            Vector3 axis = transform.right;
            chest.rotation = Quaternion.AngleAxis((guard.Kind == MonsterKind.Crawler ? 23 : 0) + 10 * stalk - 15 * wind + 22 * reach, axis) * chest.rotation;
            head.rotation = Quaternion.AngleAxis(tilt + sway * (2 + 12 * stalk), transform.forward) *
                Quaternion.AngleAxis(8 * wind - 11 * reach - 6 * stalk, axis) * head.rotation;
            float sweep = 18 * stalk + 34 * wind + 78 * reach;
            left.rotation = Quaternion.AngleAxis(-sweep, axis) * left.rotation;
            right.rotation = Quaternion.AngleAxis(-sweep * .88f, axis) * right.rotation;
            if (jaw != null) jaw.rotation = Quaternion.AngleAxis(23 * wind + 32 * reach, axis) * jaw.rotation;
        }

        private void OnDisable() { if (growl != null) growl.Pause(); }
    }
}
