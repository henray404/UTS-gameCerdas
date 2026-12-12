using UnityEngine;

namespace SneakHouse
{
    // Fit artwork after layout validation. The authored proxies, sockets and hiding anchors stay in place.
    public sealed class CampaignRoomDressing : MonoBehaviour
    {
        internal void Dress(RoomLayoutVariant[] rooms, HouseShell shell)
        {
            foreach (RoomLayoutVariant room in rooms) UpgradeFurniture(room.transform);

            var wing = shell != null ? shell.Current : null;
            if (wing != null) UpgradeFurniture(wing.transform);
            float studyBack = wing != null && wing.officeWing ? (shell.VariantIndex == 1 ? 7.5f : 6.5f) : 6f;
            float galleryBack = wing != null && wing.collectionWing ? 6.5f : 6f;
            DressMantel(Mount(rooms[0], "Parlour / stopped mantel clock", -5.48f, -5.84f, 0f));
            DressStudy(Mount(rooms[1], "Study / correspondence rack", -4.02f, studyBack - .16f, 180f));
            DressGallery(Mount(rooms[2], "Gallery / lunar survey triptych", 4.18f, galleryBack - .16f, 180f));
            DressEntry(Mount(rooms[0], "West entry / porter's lantern", -7.84f, -3.02f, 90f));
        }

        internal static void DressFallback(Transform authoredFurniture, HouseShell shell)
        {
            UpgradeFurniture(authoredFurniture);
            if (shell != null && shell.Current != null) UpgradeFurniture(shell.Current.transform);
        }

        private static void UpgradeFurniture(Transform room)
        {
            Matrix4x4 toRoom = room.worldToLocalMatrix;
            for (int i = 0, authoredCount = room.childCount; i < authoredCount; i++)
            {
                Transform source = room.GetChild(i);
                if (source.name == "rugRectangle")
                {
                    foreach (Renderer renderer in source.GetComponentsInChildren<Renderer>())
                        renderer.sharedMaterial = EstateArt.Runner;
                    continue;
                }
                if (!EstateArt.TryUpgrade(source.name, out GameObject model)) continue;

                Renderer[] renderers = source.GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0) continue;
                Bounds envelope = EstateArt.TransformBounds(renderers[0].localBounds, toRoom * renderers[0].localToWorldMatrix);
                for (int j = 1; j < renderers.Length; j++)
                    envelope.Encapsulate(EstateArt.TransformBounds(renderers[j].localBounds, toRoom * renderers[j].localToWorldMatrix));

                float yaw = source.localEulerAngles.y;
                // The north-wall cabinets must open into the room, including after a wing rotates the room.
                if (source.localPosition.z >= 5f && Mathf.Approximately(yaw, 0f) &&
                    (source.name == "bookcaseOpen" || source.name == "bookcaseClosedDoors")) yaw = 180f;
                bool stretch = source.name != "books" && source.name != "lampRoundTable" &&
                    source.name != "gramophone" && source.name != "radio" && source.name != "clay_vase" &&
                    source.name != "museum_mask";
                var bottom = new Vector3(envelope.center.x, envelope.min.y, envelope.center.z);
                EstateArt.Fit(model, room, bottom, envelope.size, yaw, stretch);
                foreach (Renderer renderer in renderers) renderer.forceRenderingOff = true;
            }
        }

        private static Transform Mount(RoomLayoutVariant room, string name, float x, float z, float yaw)
        {
            Transform mount = new GameObject(name).transform;
            mount.SetParent(room.transform, false);
            mount.localPosition = new Vector3(x, 0f, z);
            mount.localRotation = Quaternion.Euler(0f, yaw, 0f);
            return mount;
        }

        private static void Prop(Transform mount, string model, float x, float bottom, float depth,
            float width, float height, float thickness, float yaw = 0f, bool stretch = false)
        {
            EstateArt.Fit(EstateArt.Model(model), mount, new Vector3(x, bottom, depth),
                new Vector3(width, height, thickness), yaw, stretch);
        }

        private static void Practical(Transform mount, Vector3 position, float range, float intensity, Color color)
        {
            Light light = new GameObject("Estate practical").AddComponent<Light>();
            light.transform.SetParent(mount, false);
            light.transform.localPosition = position;
            light.type = LightType.Point;
            light.range = range;
            light.intensity = intensity;
            light.color = color;
            light.shadows = LightShadows.None;
        }

        private static void DressMantel(Transform mount)
        {
            Prop(mount, "GothicCabinet_01", 0f, .04f, .17f, 1.98f, .95f, .34f, stretch: true);
            Prop(mount, "mantel_clock_01", -.08f, .99f, .16f, .70f, .55f, .28f);
            Prop(mount, "brass_candleholders", -.70f, .99f, .16f, .39f, .36f, .24f);
            Prop(mount, "antique_ceramic_vase_01", .66f, .99f, .15f, .32f, .36f, .26f, -12f);
            Prop(mount, "fancy_picture_frame_01", -.08f, 1.57f, .065f, .84f, .80f, .13f);
        }

        private static void DressStudy(Transform mount)
        {
            Prop(mount, "drawer_cabinet", 0f, .04f, .16f, .89f, 1.05f, .32f, stretch: true);
            Prop(mount, "book_encyclopedia_set_01", -.22f, 1.09f, .15f, .35f, .36f, .26f);
            Prop(mount, "retro_multimeter", .20f, 1.09f, .16f, .35f, .32f, .29f, -6f);
            Prop(mount, "fancy_picture_frame_02", .02f, 1.50f, .065f, .72f, .73f, .13f);
            Prop(mount, "industrial_caged_sconce", -.62f, 1.82f, .075f, .24f, .33f, .16f);
            Practical(mount, new Vector3(-.52f, 1.94f, .48f), 2.8f, 1.05f, new Color(1f, .79f, .55f));
        }

        private static void DressGallery(Transform mount)
        {
            Prop(mount, "fancy_picture_frame_02", -.92f, 1.29f, .065f, .72f, .77f, .13f);
            Prop(mount, "fancy_picture_frame_01", 0f, 1.61f, .065f, .89f, .89f, .13f);
            Prop(mount, "fancy_picture_frame_02", .92f, 1.38f, .065f, .66f, .70f, .13f);
            Prop(mount, "drawer_cabinet", 0f, .04f, .16f, .55f, .92f, .32f, stretch: true);
            Prop(mount, "marble_bust_01", .02f, .96f, .16f, .43f, .62f, .31f);
            Practical(mount, new Vector3(.29f, 2.21f, .62f), 3.1f, 1.25f, new Color(1f, .84f, .64f));
        }

        private static void DressEntry(Transform mount)
        {
            Prop(mount, "industrial_caged_sconce", 0f, 1.63f, .095f, .29f, .50f, .19f);
            Practical(mount, new Vector3(0f, 1.86f, .33f), 3.3f, 1.15f, new Color(1f, .70f, .42f));
        }
    }
}
