using UnityEngine;

namespace SneakHouse
{
    public class LootTarget : MonoBehaviour
    {
        public string displayName;
        public string Label => displayName == "Drive rahasia" ? "Cursed Drive" :
            displayName == "Jam tangan" ? "Grave Watch" : displayName == "Konsol game" ? "Ghost Console" : displayName;
        public Transform visual;
        public bool Collected { get; private set; }
        private Transform dressed, marker;
        private Vector3 rest;
        private LineRenderer ring;
        private float phase;
        private static readonly Color Signal = EstateArt.PickupSignal(EstatePickup.Drive);

        private void Awake()
        {
            EstatePickup? kind = displayName switch
            {
                "Drive rahasia" => EstatePickup.Drive,
                "Jam tangan" => EstatePickup.Watch,
                "Konsol game" => EstatePickup.Console,
                _ => null
            };
            dressed = visual;
            if (kind.HasValue)
            {
                dressed = EstateArt.DressPickup(transform, kind.Value);
                if (visual != null)
                    foreach (Renderer renderer in visual.GetComponentsInChildren<Renderer>(true))
                        renderer.forceRenderingOff = true;
            }
            if (dressed != null) rest = dressed.localPosition;
            phase = Mathf.Abs(GetHashCode() % 100) * .37f;
            marker = EstateArt.AddObjectiveSeal(transform, Vector3.up * .62f);
            foreach (LineRenderer line in GetComponentsInChildren<LineRenderer>(true))
            {
                if (line.name != "Interaction marker") continue;
                ring = line;
                ring.sharedMaterial = EstateArt.SignalMaterial;
                break;
            }
        }
        private void Update()
        {
            if (Collected) return;
            GameSession game = GameSession.Instance;
            bool show = game == null || game.IsRequiredTarget(this);
            if (marker.gameObject.activeSelf != show) marker.gameObject.SetActive(show);
            if (ring != null && ring.enabled != show) ring.enabled = show;
            if (!show) return;
            float time = Time.time + phase;
            marker.localPosition = new Vector3(0f, .62f + Mathf.Sin(time * 2f) * .04f, 0f);
            marker.Rotate(0f, 35f * Time.deltaTime, 0f, Space.Self);
            if (ring != null)
            {
                float pulse = .5f + .5f * Mathf.Sin(time * 2.6f);
                ring.transform.localScale = Vector3.one * (1f + .16f * pulse);
                ring.startColor = ring.endColor = new Color(Signal.r, Signal.g, Signal.b, .57f + .27f * pulse);
            }
            if (dressed != null) dressed.localPosition = rest + Vector3.up * (Mathf.Sin(time * 2.4f) * .015f);
        }
        public void MarkCollected()
        {
            Collected = true;
            if (visual != null) visual.gameObject.SetActive(false);
            if (dressed != null && dressed != visual) dressed.gameObject.SetActive(false);
            if (marker != null) marker.gameObject.SetActive(false);
            if (ring != null) ring.enabled = false;
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true)) r.enabled = false;
        }
    }
}
