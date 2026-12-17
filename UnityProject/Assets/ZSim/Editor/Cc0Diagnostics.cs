#nullable enable
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ZSim.Unity.Editor
{
    /// <summary>Logs what the importer made of a few CC0 models: materials, their shader and base colour, mesh vertex colours. -executeMethod ZSim.Unity.Editor.Cc0Diagnostics.Report.</summary>
    public static class Cc0Diagnostics
    {
        public static void Report()
        {
            foreach (string path in new[] { "Assets/ZSim/ThirdParty/Kenney/NatureKit/Models/tree_default.fbx", "Assets/ZSim/ThirdParty/Kenney/NatureKit/Models/rock_largeA.fbx", "Assets/ZSim/ThirdParty/Kenney/CitySuburban/Models/building-type-a.fbx" })
            {
                var text = new StringBuilder("CC0 model " + path + ":");
                foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
                {
                    if (asset is Material material)
                    {
                        text.Append("\n  material ").Append(material.name).Append(" shader ").Append(material.shader.name)
                            .Append(" base ").Append(material.HasProperty("_BaseColor") ? material.GetColor("_BaseColor").ToString() : "-")
                            .Append(" baseMap ").Append(material.HasProperty("_BaseMap") && material.GetTexture("_BaseMap") != null ? material.GetTexture("_BaseMap").name : "none");
                    }
                    else if (asset is Mesh mesh)
                    {
                        text.Append("\n  mesh ").Append(mesh.name).Append(' ').Append(mesh.vertexCount).Append(" verts, ").Append(mesh.subMeshCount).Append(" submeshes, colours ")
                            .Append(mesh.colors.Length > 0 ? mesh.colors[0].ToString() + " (" + mesh.colors.Length + ")" : "none").Append(", bounds ").Append(mesh.bounds.size);
                    }
                }

                Debug.Log(text.ToString());
            }
        }
    }
}
