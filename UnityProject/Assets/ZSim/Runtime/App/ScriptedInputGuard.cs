#nullable enable
using UnityEngine;
using UnityEngine.EventSystems;

namespace ZSim.Unity.App
{
    /// <summary>On the event system of every scene: in a scripted run the event system is switched off, so no key, click or tap reaches the UI.</summary>
    public sealed class ScriptedInputGuard : MonoBehaviour
    {
        private void Awake()
        {
            if (AppFlow.IsScripted)
            {
                EventSystem? eventSystem = GetComponent<EventSystem>();
                if (eventSystem != null)
                {
                    eventSystem.enabled = false;
                }
            }
        }
    }
}
