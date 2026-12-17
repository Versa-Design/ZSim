#nullable enable
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ZSim.Unity.Editor
{
    /// <summary>
    /// The app's line icons: the shapes on a 24 px
    /// grid with a 2 px stroke, square ends and 45-degree diagonals, no fills, drawn here as white sprites (96 px, the
    /// stroke 8 px) into Demo/Resources/Icons, so the builders and the screens built at run time
    /// (<c>UiRuntime.Icon</c>) load the same files. Tinted at use: white on dark, black on light. Beside them, "chamfer":
    /// the solid white 9-slice of the manual's one graphic device, a 45-degree cut at the top-left corner (32 px of 64).
    /// </summary>
    public static class LineIcons
    {
        public const string Folder = "Assets/ZSim/Demo/Resources/Icons";
        private const int Size = 96;
        private const float Scale = Size / 24f;
        private const float HalfStroke = 1f;

        // Each icon: polylines (x, y pairs on the 24 grid, y down; a closed shape repeats its first point) and circles (cx, cy, r).
        private static readonly Dictionary<string, (float[][] Lines, float[][] Circles)> Shapes = new Dictionary<string, (float[][], float[][])>
        {
            ["back"] = (new[] { new float[] { 14, 5, 7, 12, 14, 19 } }, new float[0][]),
            ["chev-right"] = (new[] { new float[] { 10, 5, 17, 12, 10, 19 } }, new float[0][]),
            ["chev-up"] = (new[] { new float[] { 5, 15, 12, 8, 19, 15 } }, new float[0][]),
            ["chev-down"] = (new[] { new float[] { 5, 9, 12, 16, 19, 9 } }, new float[0][]),
            ["bike"] = (new[] { new float[] { 6, 16, 10, 8, 16, 8, 18, 16 }, new float[] { 10, 8, 8, 5, 6, 5 }, new float[] { 13, 16, 16, 8 } }, new[] { new float[] { 6, 16, 4 }, new float[] { 18, 16, 4 } }),
            ["heart"] = (new[] { new float[] { 12, 20, 4, 12, 4, 7, 7, 4, 9, 4, 12, 7, 15, 4, 17, 4, 20, 7, 20, 12, 12, 20 } }, new float[0][]),
            ["pause"] = (new[] { new float[] { 8, 5, 8, 19 }, new float[] { 16, 5, 16, 19 } }, new float[0][]),
            ["play"] = (new[] { new float[] { 7, 4, 7, 20, 19, 12, 7, 4 } }, new float[0][]),
            ["camera"] = (new[] { new float[] { 3, 8, 7, 8, 9, 5, 15, 5, 17, 8, 21, 8, 21, 19, 3, 19, 3, 8 } }, new[] { new float[] { 12, 13, 3 } }),
            ["help"] = (new[] { new float[] { 8, 8, 10, 5, 14, 5, 16, 8, 16, 10, 12, 13, 12, 15 }, new float[] { 12, 19, 12, 20 } }, new float[0][]),
            ["split"] = (new[] { new float[] { 3, 4, 21, 4, 21, 20, 3, 20, 3, 4 }, new float[] { 12, 4, 12, 20 }, new float[] { 3, 12, 21, 12 } }, new float[0][]),
            ["exit"] = (new[] { new float[] { 14, 4, 4, 4, 4, 20, 14, 20 }, new float[] { 10, 12, 21, 12 }, new float[] { 17, 8, 21, 12, 17, 16 } }, new float[0][]),
            ["rider"] = (new[] { new float[] { 4, 21, 4, 18, 7, 15, 17, 15, 20, 18, 20, 21 } }, new[] { new float[] { 12, 8, 4 } }),
            ["signal"] = (new[] { new float[] { 4, 20, 4, 17 }, new float[] { 9, 20, 9, 14 }, new float[] { 14, 20, 14, 11 }, new float[] { 19, 20, 19, 5 } }, new float[0][]),
            ["kit"] = (new[] { new float[] { 9, 3, 15, 3, 21, 7, 19, 11, 16, 9, 16, 21, 8, 21, 8, 9, 5, 11, 3, 7, 9, 3 } }, new float[0][]),
            ["body"] = (new[] { new float[] { 5, 9, 19, 9 }, new float[] { 12, 9, 12, 15 }, new float[] { 8, 21, 12, 15, 16, 21 } }, new[] { new float[] { 12, 5, 2 } }),
            ["head"] = (new[] { new float[] { 3, 15, 5, 9, 9, 5, 15, 5, 19, 9, 21, 15, 3, 15 }, new float[] { 9, 5, 7, 9 }, new float[] { 15, 5, 17, 9 } }, new float[0][]),
            ["wheel"] = (new[] { new float[] { 12, 3, 12, 21 }, new float[] { 3, 12, 21, 12 }, new float[] { 6, 6, 18, 18 }, new float[] { 18, 6, 6, 18 } }, new[] { new float[] { 12, 12, 9 } }),
            ["tyre"] = (new float[0][], new[] { new float[] { 12, 12, 9 }, new float[] { 12, 12, 5 } }),
            ["extras"] = (new[] { new float[] { 4, 4, 20, 4, 20, 20, 4, 20, 4, 4 }, new float[] { 12, 8, 12, 16 }, new float[] { 8, 12, 16, 12 } }, new float[0][]),
            ["workout"] = (new[] { new float[] { 3, 20, 21, 20 }, new float[] { 5, 20, 5, 14 }, new float[] { 10, 20, 10, 8 }, new float[] { 15, 20, 15, 11 }, new float[] { 20, 20, 20, 5 } }, new float[0][]),
            ["history"] = (new[] { new float[] { 12, 7, 12, 12, 15, 15 } }, new[] { new float[] { 12, 12, 9 } }),
            ["bluetooth"] = (new[] { new float[] { 7, 7, 17, 17, 12, 22, 12, 2, 17, 7, 7, 17 } }, new float[0][]),
            ["image"] = (new[] { new float[] { 3, 4, 21, 4, 21, 20, 3, 20, 3, 4 }, new float[] { 3, 16, 8, 11, 13, 16, 16, 13, 21, 18 } }, new[] { new float[] { 16, 9, 1.5f } }),
            ["folder"] = (new[] { new float[] { 3, 5, 9, 5, 11, 7, 21, 7, 21, 19, 3, 19, 3, 5 } }, new float[0][]),

            // Home's gear button (Settings) and the Ride card's route mark.
            ["gear"] = (new[] { Gear(8, 9.5f, 7f) }, new[] { new float[] { 12, 12, 3 } }),
            ["route"] = (new[] { new float[] { 5, 20, 17, 20, 19, 18, 19, 14, 17, 12, 7, 12, 5, 10, 5, 6, 7, 4, 19, 4 } }, new float[0][]),
        };

        /// <summary>A closed cog outline on the 24 grid: <paramref name="teeth"/> flat teeth from radius <paramref name="inner"/> to <paramref name="outer"/>.</summary>
        private static float[] Gear(int teeth, float outer, float inner)
        {
            var points = new List<float>();
            float step = Mathf.PI * 2f / teeth;
            for (int i = 0; i <= teeth; i++)
            {
                float a = i * step - Mathf.PI / 2f;
                // Root, flank up, tooth top, flank down: the tooth spans the middle 40 % of its step.
                foreach ((float da, float r) in new[] { (-0.5f, inner), (-0.22f, inner), (-0.14f, outer), (0.14f, outer), (0.22f, inner) })
                {
                    if (i == teeth && da > -0.5f)
                    {
                        break;
                    }

                    points.Add(12f + r * Mathf.Cos(a + da * step));
                    points.Add(12f + r * Mathf.Sin(a + da * step));
                }
            }

            return points.ToArray();
        }

        /// <summary>Draws every icon (again) into <see cref="Folder"/> as an uncompressed sprite.</summary>
        public static void CreateAll()
        {
            Directory.CreateDirectory(Folder);
            foreach (KeyValuePair<string, (float[][] Lines, float[][] Circles)> icon in Shapes)
            {
                WriteSprite(icon.Key, Draw(icon.Value.Lines, icon.Value.Circles), Vector4.zero);
            }

            WriteSprite("chamfer", DrawChamfer(), new Vector4(ChamferCut, 1f, 1f, ChamferCut));
            Debug.Log("line icons: " + Shapes.Count + " and the chamfer in " + Folder);
        }

        private const int ChamferSize = 64;
        private const float ChamferCut = 32f;

        private static void WriteSprite(string name, Texture2D texture, Vector4 border)
        {
            string path = Folder + "/" + name + ".png";
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.filterMode = FilterMode.Bilinear;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.spritePixelsPerUnit = 100f;
            importer.spriteBorder = border;
            importer.SaveAndReimport();
        }

        // Solid white, with the top-left corner cut at 45 degrees ChamferCut px down and across.
        private static Texture2D DrawChamfer()
        {
            var texture = new Texture2D(ChamferSize, ChamferSize, TextureFormat.RGBA32, false);
            var pixels = new Color32[ChamferSize * ChamferSize];
            for (int y = 0; y < ChamferSize; y++)
            {
                for (int x = 0; x < ChamferSize; x++)
                {
                    // Distance inside the cut line x + (top - y) = cut, in pixels.
                    float inside = (x + 0.5f + (ChamferSize - (y + 0.5f)) - ChamferCut) / Mathf.Sqrt(2f);
                    byte a = (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(inside + 0.5f));
                    pixels[y * ChamferSize + x] = new Color32(255, 255, 255, a);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            return texture;
        }

        /// <summary>The sprite of an icon made by <see cref="CreateAll"/>.</summary>
        public static Sprite Get(string name)
        {
            return AssetDatabase.LoadAssetAtPath<Sprite>(Folder + "/" + name + ".png") ?? throw new System.InvalidOperationException("no line icon " + name);
        }

        private static Texture2D Draw(float[][] lines, float[][] circles)
        {
            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            var pixels = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    // Pixel centre on the 24 grid, y down like the SVG.
                    var p = new Vector2((x + 0.5f) / Scale, (Size - y - 0.5f) / Scale);
                    float d = float.MaxValue;
                    foreach (float[] line in lines)
                    {
                        for (int i = 0; i + 3 < line.Length; i += 2)
                        {
                            d = Mathf.Min(d, Segment(p, new Vector2(line[i], line[i + 1]), new Vector2(line[i + 2], line[i + 3])));
                        }
                    }

                    foreach (float[] c in circles)
                    {
                        d = Mathf.Min(d, Mathf.Abs(Vector2.Distance(p, new Vector2(c[0], c[1])) - c[2]) - HalfStroke);
                    }

                    byte a = (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(0.5f - d * Scale));
                    pixels[y * Size + x] = new Color32(255, 255, 255, a);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            return texture;
        }

        // Signed distance to a stroke of the segment with square ends (a box half a stroke wider on every side).
        private static float Segment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 axis = b - a;
            float length = axis.magnitude;
            if (length < 1e-4f)
            {
                return Vector2.Distance(p, a) - HalfStroke;
            }

            axis /= length;
            Vector2 local = p - (a + b) * 0.5f;
            float along = Mathf.Abs(Vector2.Dot(local, axis)) - (length * 0.5f + HalfStroke);
            float across = Mathf.Abs(local.x * -axis.y + local.y * axis.x) - HalfStroke;
            return new Vector2(Mathf.Max(along, 0f), Mathf.Max(across, 0f)).magnitude + Mathf.Min(Mathf.Max(along, across), 0f);
        }
    }
}
