using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace SneakHouse.EditorTools
{
    // Plays level 1, then saves first-person frames to Tests/screenshots for a quick look at the horror pass.
    // Batch: Unity -batchmode -projectPath . -executeMethod SneakHouse.EditorTools.HorrorPreviewCapture.RunBatch
    [InitializeOnLoad]
    public static class HorrorPreviewCapture
    {
        private const string Active = "SneakHouse.HorrorCapture.Active", Batch = "SneakHouse.HorrorCapture.Batch";
        private const string Folder = "Tests/screenshots";
        private static double started;
        private static int step;
        private static int roomsCaptured;
        private static readonly (string Name, Vector3 Focus, Vector2 Stand)[] RoomShots =
        {
            ("Parlour / stopped mantel clock", new Vector3(0f, 1.24f, .16f), new Vector2(1.80f, 2.30f)),
            ("Study / correspondence rack", new Vector3(0f, 1.36f, .16f), new Vector2(.47f, 2.04f)),
            ("Gallery / lunar survey triptych", new Vector3(0f, 1.53f, .14f), new Vector2(.30f, 2.07f)),
            ("West entry / porter's lantern", new Vector3(.46f, 1.58f, .10f), new Vector2(1.25f, 1.40f))
        };
        // Small sidesteps clear furnishings that move between room variants.
        private static readonly Vector2[] StandOffsets =
        {
            Vector2.zero, new Vector2(.55f, 0f), new Vector2(-.55f, 0f),
            new Vector2(0f, .5f), new Vector2(.55f, .5f), new Vector2(-.55f, .5f),
            new Vector2(0f, -.45f), new Vector2(.55f, -.45f), new Vector2(-.55f, -.45f)
        };

        static HorrorPreviewCapture()
        {
            if (!SessionState.GetBool(Active, false)) return;
            started = EditorApplication.timeSinceStartup; step = 0;
            EditorApplication.update += Tick;
        }

        [MenuItem("Sneak House/Capture horror preview")]
        public static void Run() { Begin(false); }
        public static void RunBatch() { Begin(true); }

        private static void Begin(bool batch)
        {
            EditorSceneManager.OpenScene("Assets/SneakHouse/Scenes/PrototypeHouse.unity");
            SessionState.SetBool(Active, true); SessionState.SetBool(Batch, batch);
            EditorApplication.EnterPlaymode();
        }

        private static void Tick()
        {
            if (!EditorApplication.isPlaying) return;
            double elapsed = EditorApplication.timeSinceStartup - started;
            if (elapsed > 120) { Finish("timed out at step " + step, 1); return; }
            GameSession game = GameSession.Instance;
            if (game == null) return;
            switch (step)
            {
                case 0:
                    if (game.Phase == GameSession.ScreenState.MainMenu && game.StartLevel(1)) step = 1;
                    break;
                case 1:
                    if (game.Phase != GameSession.ScreenState.Briefing || !game.MissionReady) return;
                    game.BeginMission(); started = EditorApplication.timeSinceStartup; step = 2;
                    break;
                case 2:
                    if (elapsed < 3) return;
                    Save("horror-fps-entrance.png");
                    roomsCaptured = CaptureRoomDressing(game);
                    step = 3;
                    break;
                case 3:
                    FaceNearestMonster(game); started = EditorApplication.timeSinceStartup; step = 4;
                    break;
                case 4:
                    if (elapsed < .4) return;
                    Save("horror-fps-monster.png");
                    bool complete = roomsCaptured == RoomShots.Length;
                    Finish(complete ? "captured" : $"captured only {roomsCaptured}/{RoomShots.Length} Campaign subjects",
                        complete ? 0 : 1);
                    break;
            }
        }

        private static int CaptureRoomDressing(GameSession game)
        {
            InteriorLayout interior = game.GetComponent<InteriorLayout>();
            Camera camera = Camera.main;
            if (interior == null || camera == null ||
                !NavMesh.SamplePosition(game.player.transform.position, out NavMeshHit start, .5f, NavMesh.AllAreas))
                return 0;
            NavMeshPath path = new NavMeshPath();
            float eyeHeight = game.player.View.eyeHeight;
            Vector3 position = camera.transform.position;
            Quaternion rotation = camera.transform.rotation;
            int count = 0;
            try
            {
                foreach (RoomLayoutVariant room in interior.CurrentRooms)
                {
                    foreach (Transform subject in room.transform)
                    {
                        int index = 0;
                        while (index < RoomShots.Length && RoomShots[index].Name != subject.name) index++;
                        if (index == RoomShots.Length) continue;
                        var shot = RoomShots[index];
                        Vector3 focus = subject.TransformPoint(shot.Focus);
                        if (!TryRoomView(subject, shot.Stand, focus, start.position, eyeHeight, path, out Vector3 eye))
                        {
                            Debug.LogWarning("HORROR_CAPTURE_NO_REACHABLE_VIEW: " + subject.name);
                            continue;
                        }
                        camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(focus - eye));
                        Save("campaign-room-" + (index + 1) + ".png");
                        count++;
                    }
                }
            }
            finally { camera.transform.SetPositionAndRotation(position, rotation); }
            return count;
        }

        private static bool TryRoomView(Transform subject, Vector2 stand, Vector3 focus, Vector3 start,
            float eyeHeight, NavMeshPath path, out Vector3 eye)
        {
            const int architecture = 1 << 8;
            foreach (Vector2 offset in StandOffsets)
            {
                Vector2 local = stand + offset;
                Vector3 requested = subject.TransformPoint(new Vector3(local.x, .05f, local.y));
                if (!NavMesh.SamplePosition(requested, out NavMeshHit hit, .35f, NavMesh.AllAreas) ||
                    Mathf.Abs(hit.position.y - requested.y) > .2f) continue;

                Vector3 foot = hit.position;
                eye = foot + Vector3.up * eyeHeight;
                if (Physics.CheckCapsule(foot + Vector3.up * .38f, foot + Vector3.up * 1.31f,
                        .29f, architecture, QueryTriggerInteraction.Ignore) ||
                    Physics.Linecast(eye, focus, architecture, QueryTriggerInteraction.Ignore))
                    continue;
                if (NavMesh.CalculatePath(start, foot, NavMesh.AllAreas, path) &&
                    path.status == NavMeshPathStatus.PathComplete) return true;
            }
            eye = default;
            return false;
        }

        private static void FaceNearestMonster(GameSession game)
        {
            GuardBrain nearest = null; float best = float.PositiveInfinity;
            foreach (GuardBrain guard in game.guards)
            {
                if (guard == null || !guard.isActiveAndEnabled) continue;
                float distance = Vector3.Distance(guard.transform.position, game.player.transform.position);
                if (distance < best) { best = distance; nearest = guard; }
            }
            if (nearest == null) return;
            Vector3 front = nearest.transform.position + nearest.transform.forward * 2.6f;
            game.player.Teleport(new Vector3(front.x, game.player.transform.position.y, front.z));
            ChaseCamera view = game.player.View;
            Vector3 toward = nearest.transform.position - game.player.transform.position;
            float yaw = Mathf.Atan2(toward.x, toward.z) * Mathf.Rad2Deg;
            view.ApplyLook(new Vector2(Mathf.DeltaAngle(view.Yaw, yaw) / view.mouseSensitivity, 0));
        }

        private static void Save(string name)
        {
            Camera view = Camera.main;
            RenderTexture target = new RenderTexture(1280, 720, 24);
            RenderTexture previous = view.targetTexture;
            view.targetTexture = target; view.Render(); view.targetTexture = previous;
            RenderTexture.active = target;
            Texture2D image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); image.Apply();
            RenderTexture.active = null;
            Directory.CreateDirectory(Folder);
            File.WriteAllBytes(Path.Combine(Folder, name), image.EncodeToPNG());
            Object.DestroyImmediate(image); target.Release(); Object.DestroyImmediate(target);
            Debug.Log("HORROR_CAPTURE_SAVED: " + name);
        }

        private static void Finish(string message, int code)
        {
            EditorApplication.update -= Tick;
            bool batch = SessionState.GetBool(Batch, false);
            SessionState.EraseBool(Active); SessionState.EraseBool(Batch);
            Debug.Log("HORROR_CAPTURE_DONE: " + message);
            EditorApplication.ExitPlaymode();
            if (batch) EditorApplication.Exit(code);
        }
    }
}
