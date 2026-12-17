#nullable enable
using System.Collections.Generic;
using UnityEngine;
using ZSim.Core.Garage;
using ZSim.Core.Profiles;
using ZSim.Unity.Avatars;
using ZSim.Unity.Demo;

namespace ZSim.Unity.World
{
    /// <summary>
    /// Dresses the primitive demo rider at ride start without rebuilding the scene: the body becomes one skinned mesh (<see
    /// cref="BodyBuilder"/>) on the transforms the
    /// avatar's two-bone solve already places, whose capsules and spheres are no longer drawn; the head and the helmet are
    /// those (<see cref="HeadBuilder"/>, <see cref="HelmetBuilder"/>), the head with the hair, face, glasses and cap
    /// of the rider's look; the shoes are shoes; socks, a
    /// bottle on the bike and the name on the player's back are added; the bike is the rider's (<see cref="BikeBuilder"/>); and
    /// the body is put on and fitted to it (<see cref="RiderBody"/>). Body, head, socks and shoes share the kit
    /// shader's material and wear the rider's kit (<see cref="RiderKit"/>).
    /// </summary>
    public static class RiderDresser
    {
        private static Mesh? shoe;
        private static Mesh? sock;
        private static Mesh? bottle;
        private static Material? zycleBottle;

        /// <summary>
        /// Dresses one rider hierarchy (the player's or the NPC template) in a body (null: the reference rider), the helmet
        /// of a catalogue id (null: the road helmet; "helmet_none": none), a kit (null: the reference rider's) and a head
        /// (null: the reference rider's under that helmet) and a bike (null: the reference rider's); safe to call on an
        /// already dressed one.
        /// </summary>
        public static void Dress(Transform rider, string? backText, string? helmetId = null, BodyMeasures? body = null, KitLook? kit = null, HeadLook? head = null, BikeLook? bike = null)
        {
            if (rider.GetComponent<RiderKit>() != null)
            {
                return;
            }

            EnsureMeshes();
            Transform? bodyTransform = rider.Find("Body");
            Transform? limbs = rider.Find("Limbs");
            Transform? bikeTransform = rider.Find("Bike");
            if (bodyTransform == null || limbs == null)
            {
                return;
            }

            Material? shell = MaterialOf(bodyTransform, "Helmet");
            HeadLook headLook = head ?? HeadLook.For(new AvatarConfig { Helmet = helmetId ?? "helmet_road" }, Sex.Male, ItemCatalog.BuiltIn);
            Material? kitMaterial = RiderKit.SharedMaterial;
            if (kitMaterial == null)
            {
                return;
            }

            var painted = new List<Renderer>();
            foreach (string side in new[] { "L", "R" })
            {
                Swap(limbs, "Shoe" + side + "/Shoe", shoe);
                Transform? shoeTransform = limbs.Find("Shoe" + side + "/Shoe");
                if (shoeTransform != null && shoeTransform.TryGetComponent(out MeshRenderer shoeRenderer))
                {
                    shoeRenderer.sharedMaterial = kitMaterial;
                    painted.Add(shoeRenderer);
                }

                Transform? lower = limbs.Find("Shoe" + side + " Lower");
                if (lower != null)
                {
                    painted.Add(Add(lower, "Sock", sock, kitMaterial).GetComponent<MeshRenderer>());
                }
            }

            Swap(bodyTransform, "Head", HeadBuilder.Build(headLook));
            Transform? headTransform = bodyTransform.Find("Head");
            if (headTransform != null)
            {
                // The head, its neck and the helmet are built in metres around the head's centre: no scale, no tilt of their own.
                headTransform.localRotation = Quaternion.identity;
                headTransform.localScale = Vector3.one;
                if (headTransform.TryGetComponent(out MeshRenderer headRenderer))
                {
                    // Skin, face, hair, cap and glasses: the kit shader paints them from the head's parts and colours.
                    headRenderer.sharedMaterial = kitMaterial;
                    painted.Add(headRenderer);
                }

                Transform? helmetTransform = bodyTransform.Find("Helmet");
                if (helmetTransform != null)
                {
                    helmetTransform.localPosition = headTransform.localPosition;
                    helmetTransform.localRotation = Quaternion.identity;
                    helmetTransform.localScale = Vector3.one;
                }

                if (helmetTransform != null)
                {
                    WearHelmet(helmetTransform, helmetId, 0);
                }
            }

            if (bikeTransform != null && shell != null)
            {
                // A bottle in the helmet's shell colour; the bike puts it (and a second one) on its cages. The player's
                // bottles (and their copies: a rider with a back text) are the Zycle bottle.
                Material? own = string.IsNullOrEmpty(backText) ? null : ZycleBottle(shell);
                Add(bikeTransform, "Bottle", bottle, own ?? shell);
            }

            SkinnedMeshRenderer? bodyRenderer = Skin(rider, kitMaterial);
            if (bodyRenderer != null)
            {
                painted.Insert(0, bodyRenderer);
            }

            RiderKit wearer = rider.gameObject.GetComponent<RiderKit>() ?? rider.gameObject.AddComponent<RiderKit>();
            // ZYCLE across the back is drawn by the kit shader; a rider dressed without a back text has none.
            wearer.Letters = !string.IsNullOrEmpty(backText);
            wearer.SetRenderers(painted.ToArray());
            wearer.Wear(RiderKit.Look.From(kit ?? KitLook.For(AvatarConfig.Reference(), ItemCatalog.BuiltIn), headLook));
            BikeBuilder.Wear(rider, bike ?? BikeLook.Reference(ItemCatalog.BuiltIn));
            RiderBody.Apply(rider, body ?? BodyMeasures.Reference);
        }

        /// <summary>
        /// The skinned body on the solve's transforms. The first rider dressed gives the bind pose: the
        /// reference body at a level crank; the meshes of both sexes and all builds are made then, before the ride moves.
        /// </summary>
        private static SkinnedMeshRenderer? Skin(Transform rider, Material kit)
        {
            if (!rider.TryGetComponent(out DemoRiderAvatar avatar))
            {
                return null;
            }

            var bones = new Transform[BodyBuilder.BonePaths.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                Transform? bone = rider.Find(BodyBuilder.BonePaths[i]);
                if (bone == null)
                {
                    return null;
                }

                bones[i] = bone;
            }

            if (!BodyBuilder.HasBindPose)
            {
                // The reference rider on the reference bike, whatever bike this rider rides.
                BikeBuilder.Wear(rider, BikeLook.Reference(ItemCatalog.BuiltIn));
                RiderBody.Apply(rider, BodyMeasures.Reference);
                avatar.PoseAt(90f);
                var matrices = new Matrix4x4[bones.Length];
                Matrix4x4 toRider = rider.worldToLocalMatrix;
                for (int i = 0; i < bones.Length; i++)
                {
                    matrices[i] = toRider * bones[i].localToWorldMatrix;
                }

                BodyBuilder.SetBindPose(matrices);
                foreach (Sex sex in new[] { Sex.Male, Sex.Female })
                {
                    foreach (BodyBuild build in new[] { BodyBuild.Slim, BodyBuild.Athletic, BodyBuild.Heavy })
                    {
                        BodyBuilder.Mesh(sex, build);
                    }
                }
            }

            var go = new GameObject("BodyMesh");
            go.layer = rider.gameObject.layer;
            go.transform.SetParent(rider, false);
            SkinnedMeshRenderer renderer = go.AddComponent<SkinnedMeshRenderer>();
            renderer.bones = bones;
            renderer.rootBone = rider;
            renderer.sharedMesh = BodyBuilder.Mesh(Sex.Male, BodyBuild.Athletic);
            renderer.sharedMaterial = kit;
            renderer.localBounds = new Bounds(new Vector3(0f, 0.85f, 0.1f), new Vector3(1.2f, 2f, 2f));
            renderer.updateWhenOffscreen = false;

            // The capsules, the torso, the seat and the hands are bones now, not drawn.
            foreach (Transform bone in bones)
            {
                Strip(bone);
            }

            foreach (string hand in new[] { "Limbs/GloveL/Hand", "Limbs/GloveR/Hand" })
            {
                Transform? old = rider.Find(hand);
                if (old != null)
                {
                    Object.DestroyImmediate(old.gameObject);
                }
            }

            return renderer;
        }

        private static void Strip(Transform bone)
        {
            if (bone.TryGetComponent(out MeshRenderer renderer))
            {
                Object.DestroyImmediate(renderer);
            }

            if (bone.TryGetComponent(out MeshFilter filter))
            {
                Object.DestroyImmediate(filter);
            }
        }

        /// <summary>
        /// Puts the head of a look on a dressed rider (its mesh is shared by every rider of the same shape; the colours are
        /// the kit's, <see cref="RiderKit"/>). The NPC pool calls it per rider.
        /// </summary>
        public static void WearHead(Transform headTransform, HeadLook look)
        {
            if (headTransform.TryGetComponent(out MeshFilter filter))
            {
                filter.sharedMesh = HeadBuilder.Build(look);
            }
        }

        /// <summary>
        /// Puts a helmet of the catalogue on the rider's helmet transform in one of the shared colourways of
        /// <see cref="HelmetPaints"/>; "helmet_none" hides it (a TT helmet's visor takes the place of the glasses: the head's
        /// look leaves them off). The NPC pool calls it per rider.
        /// </summary>
        public static void WearHelmet(Transform helmetTransform, string? helmetId, int colourway)
        {
            WearHelmet(helmetTransform, HelmetBuilder.StyleFor(helmetId ?? "helmet_road"), colourway);
        }

        public static void WearHelmet(Transform helmetTransform, HelmetStyle style, int colourway)
        {
            if (!helmetTransform.TryGetComponent(out MeshFilter filter) || !helmetTransform.TryGetComponent(out MeshRenderer renderer))
            {
                return;
            }

            Mesh? mesh = HelmetBuilder.Build(style);
            Material? paint = HelmetPaints.Material(colourway);
            filter.sharedMesh = mesh;
            if (paint != null)
            {
                renderer.sharedMaterial = paint;
            }

            renderer.enabled = mesh != null;
        }

        private static void EnsureMeshes()
        {
            if (shoe != null)
            {
                return;
            }

            var builder = new WorldMeshBuilder();
            // Shoe in the unit cube's space (the cube is 0.085 x 0.05 x 0.26 m): a rounded last, higher at the heel.
            builder.Blob(new Vector3(0f, 0.05f, 0.04f), new Vector3(0.52f, 0.6f, 0.5f), 10, 6, Color.white, Color.white);

            // The heel counter rises to the ankle (0.075 m over the pedal, 0.03 m behind it) and narrows into the opening the
            // sock goes into (it was a separate collar blob, and the sock's ring over it read as a donut).
            builder.Blob(new Vector3(0f, 0.62f, -0.27f), new Vector3(0.52f, 0.95f, 0.2f), 10, 6, Color.white, Color.white);
            shoe = builder.ToMesh("Rider shoe");
            Tag(shoe, RiderKit.Shoe, y => y < -0.3f ? 1f : 0f);

            // Sock: a band just above the ankle, in the calf's unit space (+y is the ankle).
            builder.Clear();
            // Down over the calf's round end (0.26 wide, 0.13 long in this space), its end inside the shoe's heel counter, so no skin shows at the heel; it follows the
            // calf's taper to the ankle and goes into the shoe without a ring.
            builder.Tube(new Vector3(0f, 0.5f, 0f), new Vector3(0f, 1f, 0f), 0.34f, 0.28f, 10, Color.white, Color.white, 0f, 0f, false, false);
            builder.Blob(new Vector3(0f, 1f, 0f), new Vector3(0.28f, 0.12f, 0.28f), 10, 4, Color.white, Color.white);
            sock = builder.ToMesh("Rider sock");
            Tag(sock, RiderKit.Sock, y => Mathf.Clamp01((y + 1f) * 0.5f));

            bottle = BottleMesh();
        }

        /// <summary>The kit shader's part for every vertex, and its place along the part from the vertex's height.</summary>
        private static void Tag(Mesh mesh, int part, System.Func<float, float> along)
        {
            Vector3[] vertices = mesh.vertices;
            var parts = new List<Vector2>(vertices.Length);
            foreach (Vector3 v in vertices)
            {
                parts.Add(new Vector2(part, along(v.y)));
            }

            mesh.SetUVs(1, parts);
        }

        private static void Swap(Transform parent, string path, Mesh? mesh)
        {
            Transform? target = parent.Find(path);
            MeshFilter? filter = target != null ? target.GetComponent<MeshFilter>() : null;
            if (filter != null && mesh != null)
            {
                filter.sharedMesh = mesh;
            }
        }

        private static GameObject Add(Transform parent, string name, Mesh? mesh, Material material)
        {
            var go = new GameObject(name);
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            return go;
        }

        /// <summary>
        /// A rider of a split-screen ride: its own jersey colour (null keeps the jersey). For a dressed rider hierarchy or a
        /// copy of one. The seat name no longer goes on the back (the back carries ZYCLE in the kit shader);
        /// <paramref name="seatName"/> is kept for the callers.
        /// </summary>
        public static void Recolour(Transform rider, Color? jerseyColour, string? seatName)
        {
            if (jerseyColour.HasValue && rider.TryGetComponent(out RiderKit kit))
            {
                kit.SetMain(jerseyColour.Value);
            }
        }

        /// <summary>
        /// The bottle: a lathe round +y from 0.09 m below its middle to 0.125 m above, its body 36 mm in
        /// radius to 0.07 m, a shoulder to the cap at 0.1 m and the cap to the top; closed at both ends. Its UVs wrap
        /// BottleZycle.png (tools/bottle-sheet.py: keep the two in step): u once round, 0.25 facing +x; v = 0.97 of the way
        /// up the side, the top disc (the valve) at 0.99.
        /// </summary>
        private static Mesh BottleMesh()
        {
            float[,] profile = { { -0.09f, 0.036f }, { 0.07f, 0.036f }, { 0.1f, 0.02f }, { 0.125f, 0.016f } };
            const int sides = 16;
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            static float V(float height) => 0.97f * (height + 0.09f) / 0.215f;
            static Vector3 Radial(int i) => new Vector3(Mathf.Sin(i * Mathf.PI * 2f / sides), 0f, -Mathf.Cos(i * Mathf.PI * 2f / sides));

            for (int k = 0; k < profile.GetLength(0) - 1; k++)
            {
                float y0 = profile[k, 0], r0 = profile[k, 1], y1 = profile[k + 1, 0], r1 = profile[k + 1, 1];
                float slope = (r0 - r1) / (y1 - y0);
                int start = vertices.Count;
                for (int i = 0; i <= sides; i++)
                {
                    Vector3 radial = Radial(i);
                    Vector3 normal = (radial + (Vector3.up * slope)).normalized;
                    float u = i / (float)sides;
                    vertices.Add((radial * r0) + (Vector3.up * y0));
                    normals.Add(normal);
                    uvs.Add(new Vector2(u, V(y0)));
                    vertices.Add((radial * r1) + (Vector3.up * y1));
                    normals.Add(normal);
                    uvs.Add(new Vector2(u, V(y1)));
                }

                for (int i = 0; i < sides; i++)
                {
                    int a = start + (i * 2);
                    triangles.AddRange(new[] { a, a + 1, a + 2, a + 2, a + 1, a + 3 });
                }
            }

            foreach (bool top in new[] { false, true })
            {
                float y = top ? profile[3, 0] : profile[0, 0];
                float r = top ? profile[3, 1] : profile[0, 1];
                Vector3 normal = top ? Vector3.up : Vector3.down;
                float v = top ? 0.99f : 0.01f;
                int centre = vertices.Count;
                vertices.Add(Vector3.up * y);
                normals.Add(normal);
                uvs.Add(new Vector2(0.25f, v));
                for (int i = 0; i <= sides; i++)
                {
                    vertices.Add((Radial(i) * r) + (Vector3.up * y));
                    normals.Add(normal);
                    uvs.Add(new Vector2(i / (float)sides, v));
                }

                for (int i = 0; i < sides; i++)
                {
                    int a = centre + 1 + i;
                    triangles.AddRange(top ? new[] { centre, a + 1, a } : new[] { centre, a, a + 1 });
                }
            }

            var mesh = new Mesh { name = "Bottle" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>The player's Zycle bottle: the shell's lit material with BottleZycle.png (null if the texture is missing).</summary>
        private static Material? ZycleBottle(Material shell)
        {
            if (zycleBottle != null)
            {
                return zycleBottle;
            }

            Texture2D? texture = Resources.Load<Texture2D>("BottleZycle");
            if (texture == null)
            {
                return null;
            }

            zycleBottle = new Material(shell) { name = "Zycle bottle" };
            if (zycleBottle.HasProperty("_BaseMap"))
            {
                zycleBottle.SetTexture("_BaseMap", texture);
            }

            zycleBottle.mainTexture = texture;
            if (zycleBottle.HasProperty("_BaseColor"))
            {
                zycleBottle.SetColor("_BaseColor", Color.white);
            }

            if (zycleBottle.HasProperty("_Smoothness"))
            {
                zycleBottle.SetFloat("_Smoothness", 0.55f);
            }

            return zycleBottle;
        }

        private static Material? MaterialOf(Transform parent, string child)
        {
            Transform? target = parent.Find(child);
            MeshRenderer? renderer = target != null ? target.GetComponent<MeshRenderer>() : null;
            return renderer != null ? renderer.sharedMaterial : null;
        }
    }
}
