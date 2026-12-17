#nullable enable
using UnityEngine;

namespace ZSim.Unity.App
{
    /// <summary>
    /// The brand pictures of the loading screen (point 9): the Zycle mark and the horizontal white wordmark of
    /// Art/Brand, referenced, not copied. MenuSetup writes the asset into Demo/Resources so <see cref="LoadingScreen"/>
    /// finds it from any scene.
    /// </summary>
    public sealed class LoadingScreenArt : ScriptableObject
    {
        public const string ResourceName = "LoadingScreenArt";

        [SerializeField] private Sprite? mark;
        [SerializeField] private Sprite? wordmark;

        public Sprite? Mark => mark;
        public Sprite? Wordmark => wordmark;

        public void Set(Sprite? markSprite, Sprite? wordmarkSprite)
        {
            mark = markSprite;
            wordmark = wordmarkSprite;
        }
    }
}
