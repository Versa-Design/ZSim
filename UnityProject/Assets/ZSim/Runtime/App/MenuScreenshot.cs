#nullable enable
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using ZSim.Unity.Devices;

namespace ZSim.Unity.App
{
    /// <summary>
    /// Scripted capture of a menu scene: with -zsimMenuShots &lt;dir&gt; on the command line it saves a PNG of the
    /// scene after a short delay and loads the next scene (Home → Devices → the demo ride, whose own driver takes
    /// over with -zsimDemoScript). Without the flag it does nothing.
    /// </summary>
    public sealed class MenuScreenshot : MonoBehaviour
    {
        [SerializeField] private string fileName = "00-home.png";
        [SerializeField] private string nextScene = AppFlow.DevicesScene;
        [SerializeField] private float delayS = 1.5f;

        private string? directory;
        private float captureAt;
        private bool done;

        private void Start()
        {
            directory = AppFlow.ArgumentAfter("-zsimMenuShots");
            if (string.IsNullOrEmpty(directory))
            {
                enabled = false;
                return;
            }

            Directory.CreateDirectory(directory);
            captureAt = Time.time + delayS;
        }

        private void Update()
        {
            if (done || Time.time < captureAt)
            {
                return;
            }

            done = true;
            string path = Path.Combine(directory!, fileName);
            ScreenCapture.CaptureScreenshot(path);
            ZSimRuntime.Log.Info("App", "menu capture " + path);
            StartCoroutine(LoadNext());
        }

        private IEnumerator LoadNext()
        {
            yield return new WaitForSeconds(0.8f);
            if (nextScene == AppFlow.DemoRideScene)
            {
                DeviceManager.Instance.UseDemoBike();
            }

            SceneManager.LoadScene(nextScene);
        }
    }
}
