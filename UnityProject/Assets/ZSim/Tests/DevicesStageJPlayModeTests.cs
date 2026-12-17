#nullable enable
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using ZSim.Core.Devices;
using ZSim.Core.Devices.Ble;
using ZSim.Core.Protocol.Dis;
using ZSim.Unity.App;
using ZSim.Unity.Devices;

namespace ZSim.Unity.Tests
{
    /// <summary>
    /// A tap on CONNECT lands while the scan keeps hearing adverts, and the
    /// row then shows that something is happening.
    /// </summary>
    public class DevicesStageJPlayModeTests
    {
        [UnityTest]
        public IEnumerator ATapOnConnectLandsWhileAdvertsArrive()
        {
            AsyncOperation operation = SceneManager.LoadSceneAsync(AppFlow.DevicesScene, LoadSceneMode.Single);
            while (!operation.isDone)
            {
                yield return null;
            }

            yield return null;
            DeviceManager devices = DeviceManager.Instance;
            devices.HearBikeForTests(new BleAdvertisement("J1-TEST-A", "ZInfinity", null, null, -55), BikeModel.ZBikeInfinity);
            yield return null;
            GameObject? row = GameObject.Find("ZInfinity");
            Assert.That(row, Is.Not.Null, "the advert makes a row");
            Button button = row!.transform.Find("Action").GetComponent<Button>();
            Vector2 place = ((RectTransform)row.transform).anchoredPosition;

            // Finger down, then 150 ms of adverts at 20 a second (the same bike again and new ones), then finger up.
            var pointer = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerDownHandler);
            float until = Time.unscaledTime + 0.15f;
            int n = 0;
            while (Time.unscaledTime < until)
            {
                devices.HearBikeForTests(new BleAdvertisement("J1-TEST-A", "ZInfinity", null, null, -50 - n % 20), BikeModel.ZBikeInfinity);
                devices.HearBikeForTests(new BleAdvertisement("J1-TEST-" + n, "Other " + n, null, null, -80), BikeModel.Unknown);
                n++;
                yield return new WaitForSecondsRealtime(0.05f);
            }

            Assert.That(button != null, Is.True, "the row under the finger is the same object after the adverts");
            Assert.That(((RectTransform)row.transform).anchoredPosition, Is.EqualTo(place), "and it has not moved");
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler);
            yield return null;

            // Either the connection is under way (dots) or it could not start here (TRY AGAIN): never nothing.
            ScanRowState state = devices.BikeAttempts.RowState("J1-TEST-A", devices.Bike.State, devices.Bike.PlatformId, false);
            Assert.That(state, Is.EqualTo(ScanRowState.Connecting).Or.EqualTo(ScanRowState.Failed));
            Transform? dots = row.transform.Find("Action/Dots");
            if (state == ScanRowState.Connecting)
            {
                Assert.That(dots != null && dots.gameObject.activeSelf, Is.True, "the dots show while it connects");
                Assert.That(((RectTransform)row.transform).anchoredPosition.y, Is.EqualTo(0f), "the connecting bike goes first");
            }
            else
            {
                Assert.That(row.transform.Find("Action").GetComponentInChildren<TMPro.TMP_Text>().text, Is.EqualTo(Loc.T("devices.try_again")));
            }

            devices.DisconnectBike();
            yield return null;
        }
    }
}
