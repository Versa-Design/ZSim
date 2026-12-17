#nullable enable
using TMPro;
using UnityEngine;

namespace ZSim.Unity.App
{
    /// <summary>
    /// A text baked into a generated scene with a key of strings.csv: the scene holds the English text, and
    /// <see cref="Loc"/> replaces it with the app language when the scene loads (inactive panels included). Only for texts
    /// no script overwrites; scripts set their texts with <see cref="Loc.T(string)"/>.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(TMP_Text))]
    public sealed class LocalizedLabel : MonoBehaviour
    {
        [SerializeField]
        private string key = "";

        public string Key
        {
            get => key;
            set => key = value ?? "";
        }

        public void Apply()
        {
            if (key.Length > 0 && TryGetComponent(out TMP_Text text))
            {
                text.text = Loc.T(key);
            }
        }
    }
}
