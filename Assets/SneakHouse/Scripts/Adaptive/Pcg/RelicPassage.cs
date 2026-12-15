using UnityEngine;
using UnityEngine.AI;

namespace SneakHouse.Pcg
{
    // A single breakable seal on a cycle. Never lock a bridge, even in a sparse house.
    internal sealed class RelicPassage : MonoBehaviour
    {
        private Transform leaves;
        private AudioSource latch;
        private bool near;
        private float travel, halfWidth;
        internal bool Open { get; private set; }

        internal static void Install(ModularGridView view, Material brass)
        {
            var cells = view.Cells;
            var reached = new bool[cells.Count];
            var queue = new int[cells.Count];
            for (int i = cells.Count - 1; i > 0; i--)
            for (int d = 0; d < 2; d++)
            {
                var door = view.Door(i, d);
                if (door.Width <= 0 || door.Continuous || (cells[i].Openings & (1 << d)) == 0) continue;
                System.Array.Clear(reached, 0, cells.Count);
                int count = 1;
                queue[0] = i;
                reached[i] = true;
                for (int k = 0; k < count; k++)
                {
                    int room = queue[k];
                    var c = cells[room];
                    for (int side = 0; side < 4; side++)
                    {
                        if ((room == i && side == d) || (c.Openings & (1 << side)) == 0) continue;
                        int x = c.X + (side == 1 ? 1 : side == 3 ? -1 : 0);
                        int z = c.Z + (side == 0 ? 1 : side == 2 ? -1 : 0);
                        for (int j = 0; j < cells.Count; j++)
                            if (!reached[j] && cells[j].X == x && cells[j].Z == z)
                            {
                                reached[j] = true;
                                queue[count++] = j;
                                break;
                            }
                    }
                }
                if (count != cells.Count) continue;
                var root = new GameObject("Relic passage").transform;
                root.SetParent(view.transform, false);
                root.localPosition = door.Center;
                root.localRotation = Quaternion.Euler(0, d * 90, 0);
                root.gameObject.AddComponent<RelicPassage>().Build(door.Width, brass);
                return;
            }
        }

        private void Build(float width, Material brass)
        {
            halfWidth = width * .5f;
            leaves = new GameObject("Concealed door").transform;
            leaves.SetParent(transform, false);
            leaves.gameObject.layer = LayerMask.NameToLayer("Architecture");
            var box = leaves.gameObject.AddComponent<BoxCollider>();
            box.center = Vector3.up * 1.15f;
            box.size = new Vector3(width, 2.3f, .16f);
            var obstacle = leaves.gameObject.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.size = box.size;
            obstacle.center = box.center;
            obstacle.carving = true;
            for (int side = -1; side <= 1; side += 2)
            {
                var panel = new GameObject("Sliding panel").transform;
                panel.SetParent(leaves, false);
                panel.localPosition = Vector3.right * (side * width * .25f);
                Part(panel, EstateArt.Panel, Vector3.up * 1.15f, new Vector3(width * .5f, 2.3f, .14f));
                Part(panel, brass, new Vector3(-side * (width * .25f - .05f), 1.15f, 0), new Vector3(.025f, 2.3f, .16f));
                Part(panel, brass, new Vector3(-side * (width * .25f - .14f), 1.15f, 0), new Vector3(.1f, .1f, .24f)).localRotation = Quaternion.Euler(0,0,45);
            }
            latch = gameObject.AddComponent<AudioSource>();
            latch.playOnAwake = false;
            latch.spatialBlend = 1;
            latch.rolloffMode = AudioRolloffMode.Linear;
            latch.maxDistance = 14f;
            latch.clip = Resources.Load<AudioClip>("Horror/Audio/estate-latch");
        }

        private static Transform Part(Transform parent, Material material, Vector3 position, Vector3 size)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.GetComponent<Collider>().enabled = false;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localScale = size;
            part.GetComponent<Renderer>().sharedMaterial = material;
            return part.transform;
        }

        private void Update()
        {
            var game = GameSession.Instance;
            if (game == null || game.Phase != GameSession.ScreenState.Playing || game.Expedition == null) return;
            if (Open)
            {
                travel = Mathf.MoveTowards(travel, 1, Time.deltaTime * 1.6f);
                float offset = halfWidth * (.5f + Mathf.SmoothStep(0, 1, travel));
                leaves.GetChild(0).localPosition = Vector3.left * offset;
                leaves.GetChild(1).localPosition = Vector3.right * offset;
                if (travel == 1) { leaves.gameObject.SetActive(false); enabled = false; }
                return;
            }
            bool close = !game.player.IsHidden && (game.player.transform.position - transform.position).sqrMagnitude < 3.24f;
            if (close && TryUnlock(game.Expedition.CarriedValue)) game.Notify("The relic broke the seal. A shortcut opened.");
            else if (close && !near) game.Notify("Sealed panel · Bring a relic to open the passage.");
            near = close;
        }

        internal bool TryUnlock(int value)
        {
            if (value <= 0 || Open) return false;
            Open = true;
            leaves.GetComponent<BoxCollider>().enabled = false;
            leaves.GetComponent<NavMeshObstacle>().enabled = false;
            latch.volume = AudioSettingsStore.Gain(AudioBus.Sfx);
            latch.Play();
            return true;
        }
    }
}
