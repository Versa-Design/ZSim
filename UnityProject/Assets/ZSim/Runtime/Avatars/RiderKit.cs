#nullable enable
using System;
using UnityEngine;
using ZSim.Core.Garage;

namespace ZSim.Unity.Avatars
{
    /// <summary>
    /// What a rider wears: the kit shader's one material, shared by every rider for the body, the head,
    /// the socks and the shoes, and this rider's <see cref="Look"/> in a property block on those renderers; the look also
    /// carries the head's colours and face figures. The look is kept
    /// here so a copy of the rider (split-screen seats, the ghost) paints itself again: property blocks are not copied.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RiderKit : MonoBehaviour
    {
        /// <summary>The parts the shader tells apart (uv1.x of every vertex).</summary>
        public const int Skin = 0;
        public const int Torso = 1;
        public const int Seat = 2;
        public const int Thigh = 3;
        public const int Calf = 4;
        public const int Arm = 5;
        public const int Hand = 6;
        public const int Sock = 7;
        public const int Shoe = 8;

        /// <summary>The head: skin, face, hair and cap, told apart by the vertex colour and the point on the head.</summary>
        public const int Head = 9;
        public const int GlassesFrame = 10;
        public const int GlassesLens = 11;

        private static readonly int MainId = Shader.PropertyToID("_KitMain");
        private static readonly int SecondId = Shader.PropertyToID("_KitSecond");
        private static readonly int TrimId = Shader.PropertyToID("_KitTrim");
        private static readonly int BibId = Shader.PropertyToID("_Bib");
        private static readonly int SockId = Shader.PropertyToID("_Sock");
        private static readonly int SockStripeId = Shader.PropertyToID("_SockStripe");
        private static readonly int ShoeId = Shader.PropertyToID("_Shoe");
        private static readonly int GloveId = Shader.PropertyToID("_Glove");
        private static readonly int SkinId = Shader.PropertyToID("_Skin");
        private static readonly int ShapeId = Shader.PropertyToID("_KitShape");
        private static readonly int CutId = Shader.PropertyToID("_KitCut");
        private static readonly int HairId = Shader.PropertyToID("_Hair");
        private static readonly int HairShapeId = Shader.PropertyToID("_HairShape");
        private static readonly int CapId = Shader.PropertyToID("_Cap");
        private static readonly int FrameId = Shader.PropertyToID("_GlassesFrame");
        private static readonly int LensId = Shader.PropertyToID("_GlassesLens");
        private static readonly int FaceId = Shader.PropertyToID("_Face");
        private static readonly int LettersId = Shader.PropertyToID("_KitLetters");
        private static readonly int BackMarkId = Shader.PropertyToID("_BackMark");
        private static readonly int PrintId = Shader.PropertyToID("_KitPrint");
        private static readonly System.Collections.Generic.Dictionary<string, Texture2D?> Prints = new System.Collections.Generic.Dictionary<string, Texture2D?>();

        private static Material? material;
        private static MaterialPropertyBlock? block;

        [SerializeField] private Renderer[] renderers = Array.Empty<Renderer>();
        [SerializeField] private bool letters;
        [SerializeField] private Look look = Look.From(KitLook.For(AvatarConfig.Reference(), ItemCatalog.BuiltIn), null);

        /// <summary>The kit material, made on first use (null if the shader is missing).</summary>
        public static Material? SharedMaterial
        {
            get
            {
                if (material != null)
                {
                    return material;
                }

                Shader? shader = Resources.Load<Shader>("RiderKit");
                if (shader == null)
                {
                    shader = Shader.Find("ZSim/Rider/Kit");
                }

                if (shader != null)
                {
                    material = new Material(shader) { name = "Rider kit" };
                    // The ZYCLE lettering on the back comes from the brand picture.
                    Texture2D? mark = Resources.Load<Texture2D>("BrandZycleOnDark");
                    if (mark != null)
                    {
                        material.SetTexture(BackMarkId, mark);
                    }
                }

                return material;
            }
        }

        /// <summary>What the rider wears now.</summary>
        public Look Current => look;

        /// <summary>The renderers painted by the kit shader.</summary>
        public Renderer[] Renderers => renderers;

        /// <summary>The renderers to paint (the body, the head, socks and shoes), set when the rider is dressed.</summary>
        public void SetRenderers(Renderer[] parts)
        {
            renderers = parts;
            Paint();
        }

        public void Wear(in Look next)
        {
            look = next;
            Paint();
        }

        /// <summary>ZYCLE across the back of the jersey (the player and its copies; NPCs have none).</summary>
        public bool Letters
        {
            get => letters;
            set
            {
                letters = value;
                Paint();
            }
        }

        /// <summary>The jersey's main colour only (a split-screen seat's colour on the player's kit).</summary>
        public void SetMain(Color main)
        {
            look.Main = main;
            Paint();
        }

        private void OnEnable()
        {
            Paint();
        }

        private void Paint()
        {
            block ??= new MaterialPropertyBlock();
            block.Clear();
            block.SetColor(MainId, look.Main);
            block.SetColor(SecondId, look.Second);
            block.SetColor(TrimId, look.Trim);
            block.SetColor(BibId, look.Bib);
            block.SetColor(SockId, look.Sock);
            block.SetColor(SockStripeId, look.SockStripe);
            block.SetColor(ShoeId, look.Shoe);
            block.SetColor(GloveId, look.Glove);
            block.SetColor(SkinId, look.Skin);
            block.SetVector(ShapeId, look.Shape);
            block.SetVector(CutId, look.Cut);
            block.SetColor(HairId, look.Hair);
            block.SetVector(HairShapeId, look.HairShape);
            block.SetColor(CapId, look.Cap);
            block.SetColor(FrameId, look.Frame);
            block.SetColor(LensId, look.Lens);
            block.SetVector(FaceId, look.Face);
            block.SetFloat(LettersId, letters ? 1f : 0f);
            Texture2D? print = PrintOf(look.Print);
            if (print != null)
            {
                block.SetTexture(PrintId, print);
            }
            else if (look.Cut.z > 0.5f)
            {
                // A printed kit whose sheet is missing is drawn plain in its main colour.
                Vector4 cut = look.Cut;
                cut.z = 0f;
                block.SetVector(CutId, cut);
            }

            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null)
                {
                    renderers[i].SetPropertyBlock(block);
                }
            }
        }

        /// <summary>A printed kit's sheet from the app's resources, loaded once.</summary>
        private static Texture2D? PrintOf(string? name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return null;
            }

            if (!Prints.TryGetValue(name!, out Texture2D? texture))
            {
                texture = Resources.Load<Texture2D>(name);
                if (texture != null)
                {
                    texture.anisoLevel = 4;
                }

                Prints[name!] = texture;
            }

            return texture;
        }

        /// <summary>A <see cref="KitLook"/> in shader terms: sRGB colours and the pattern, cut, sock and glove figures.</summary>
        [Serializable]
        public struct Look
        {
            public Color Main;
            public Color Second;
            public Color Trim;
            public Color Bib;
            public Color Sock;
            public Color SockStripe;
            public Color Shoe;
            public Color Glove;
            public Color Skin;

            /// <summary>Pattern index, where the sleeve ends, where the sock starts, gloves (0 none, 2 full).</summary>
            public Vector4 Shape;

            /// <summary>Gilet (1 or 0), the jersey's smoothness, printed (1 or 0).</summary>
            public Vector4 Cut;

            /// <summary>A printed kit's sheet in the resources (<see cref="KitLook.Print"/>), or null.</summary>
            public string? Print;

            public Color Hair;

            /// <summary>Hair density (1 full, less where skin shows on a buzz cut, 0 bald), female (1 or 0), bald (1 or 0).</summary>
            public Vector4 HairShape;

            public Color Cap;

            public Color Frame;

            /// <summary>The lens colour; alpha 1 for a mirror lens.</summary>
            public Color Lens;

            /// <summary>Facial hair (<see cref="FacialHair"/>), brow weight, lip fullness, female (1 or 0).</summary>
            public Vector4 Face;

            /// <summary>A kit and a head (null: the reference rider's head).</summary>
            public static Look From(KitLook kit, HeadLook? head)
            {
                head ??= HeadLook.For(AvatarConfig.Reference(), ZSim.Core.Profiles.Sex.Male, ItemCatalog.BuiltIn);
                float female = head.Sex == ZSim.Core.Profiles.Sex.Female ? 1f : 0f;
                Color lens = ColourOf(head.GlassesLens);
                lens.a = head.MirrorLens ? 1f : 0f;
                float density = head.Hair == HairStyle.Buzz ? 0.55f : head.Hair == HairStyle.Bald ? 0f : 1f;
                return new Look
                {
                    Main = ColourOf(kit.Main),
                    Second = ColourOf(kit.Second),
                    Trim = ColourOf(kit.Trim),
                    Bib = ColourOf(kit.Bib),
                    Sock = ColourOf(kit.Sock),
                    SockStripe = ColourOf(kit.SockStripe),
                    Shoe = ColourOf(kit.Shoe),
                    Glove = ColourOf(kit.Glove),
                    Skin = ColourOf(kit.Skin),
                    Shape = new Vector4((int)kit.Pattern, (float)kit.SleeveEnd, (float)kit.SockTop, (int)kit.Gloves),
                    Cut = new Vector4(kit.Cut == JerseyCut.Gilet ? 1f : 0f, kit.Cut == JerseyCut.Aero ? 0.55f : 0.3f, kit.Print != null ? 1f : 0f, 0f),
                    Print = kit.Print,
                    Hair = ColourOf(head.HairColour),
                    HairShape = new Vector4(density, female, head.Hair == HairStyle.Bald ? 1f : 0f, 0f),
                    Cap = ColourOf(head.CapColour),
                    Frame = ColourOf(head.GlassesFrame),
                    Lens = lens,
                    Face = new Vector4((int)head.FacialHair, (float)head.BrowWeight, (float)head.Lips, female),
                };
            }

            /// <summary>0xRRGGBB in sRGB as a Unity colour (property blocks convert it to linear).</summary>
            public static Color ColourOf(uint rgb)
            {
                return new Color32((byte)((rgb >> 16) & 0xFF), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF), 255);
            }
        }
    }
}
