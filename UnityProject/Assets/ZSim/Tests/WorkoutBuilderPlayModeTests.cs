#nullable enable
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using ZSim.Core.Workouts;
using ZSim.Core.Workouts.Zwo;
using ZSim.Unity.App;
using ZSim.Unity.Demo;

namespace ZSim.Unity.Tests
{
    /// <summary>The workout builder from the Workouts panel: build by tapping and dragging, save, edit, copy, delete, ride.</summary>
    public class WorkoutBuilderPlayModeTests
    {
        private string folder = string.Empty;

        [SetUp]
        public void UseATestFolder()
        {
            folder = Path.Combine(Application.temporaryCachePath, "zsim-builder-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            AppWorkouts.FolderOverride = folder;
            RideSession.SelectedWorkout = null;
        }

        [TearDown]
        public void Clean()
        {
            if (WorkoutBuilderView.Current != null)
            {
                Object.Destroy(WorkoutBuilderView.Current.gameObject);
            }

            AppWorkouts.FolderOverride = null;
            RideSession.SelectedWorkout = null;
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }

        [UnityTest]
        public IEnumerator ABuiltWorkoutIsSavedEditedAndDeleted()
        {
            HomeMenu menu = null!;
            yield return OpenWorkouts(m => menu = m);
            WorkoutBuilderView view = menu.NewWorkout();
            yield return null;
            Assert.That(WorkoutBuilderView.Current, Is.SameAs(view));
            Assert.That(Types(view), Is.EqualTo(new[] { WorkoutBlockType.Warmup, WorkoutBlockType.Cooldown }));

            // Tap a palette type: after the selected warm-up.
            Click(In(view, "PaletteIntervalsT"));
            yield return null;
            Assert.That(Types(view), Is.EqualTo(new[] { WorkoutBlockType.Warmup, WorkoutBlockType.IntervalsT, WorkoutBlockType.Cooldown }));

            // Drag the cool-down tile before the intervals; drag a ramp from the palette to the front.
            Drag(view.TileRect(2).gameObject, Centre(view.TileRect(2)), view.DropPoint(1));
            yield return null;
            Assert.That(Types(view), Is.EqualTo(new[] { WorkoutBlockType.Warmup, WorkoutBlockType.Cooldown, WorkoutBlockType.IntervalsT }));
            Drag(view.PaletteRect(WorkoutBlockType.Ramp).gameObject, Centre(view.PaletteRect(WorkoutBlockType.Ramp)), view.DropPoint(0));
            yield return null;
            Assert.That(Types(view), Is.EqualTo(new[] { WorkoutBlockType.Ramp, WorkoutBlockType.Warmup, WorkoutBlockType.Cooldown, WorkoutBlockType.IntervalsT }));

            // Edit the intervals: + on repeats (Submit, as a pad would), type the on power in %, the off power in W, a name.
            view.SelectBlock(3);
            yield return null;
            GameObject plus = In(view, "PlusRepeat");
            Assert.That(plus, Is.Not.Null);
            ExecuteEvents.Execute(plus, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
            TMP_InputField onPower = In(view, "ValueOnPower").GetComponent<TMP_InputField>();
            onPower.onEndEdit.Invoke("110");
            In(view, "ValueOffPowerW").GetComponent<TMP_InputField>().onEndEdit.Invoke("150");
            TMP_InputField name = In(view, "Name").GetComponent<TMP_InputField>();
            // A click on the name: focused, a caret, the outline red.
            EventSystem.current.SetSelectedGameObject(name.gameObject);
            name.ActivateInputField();
            yield return null;
            yield return null;
            Assert.That(name.isFocused, Is.True, "the name field takes the click");
            TMP_SelectionCaret? caret = name.GetComponentInChildren<TMP_SelectionCaret>(true);
            Assert.That(caret, Is.Not.Null, "the name field has a caret");
            Assert.That(caret!.gameObject.activeInHierarchy, Is.True, "the caret is shown");
            Assert.That(name.colors.selectedColor, Is.EqualTo(UiRuntime.ZycleRed), "a focused field is outlined in red");
            name.DeactivateInputField();
            EventSystem.current.SetSelectedGameObject(null);
            name.onEndEdit.Invoke("Builder Test");
            yield return null;
            double ftp = Riders.FtpW;
            Assert.That(view.Draft[3].Repeat, Is.EqualTo(5));
            Assert.That(view.Draft[3].Mode, Is.EqualTo(WorkoutControlMode.Erg), "a power target is ridden in ERG");
            Assert.That(view.Draft[3].OnPower, Is.EqualTo(1.10).Within(1e-9));
            Assert.That(view.Draft[3].OffPower * ftp, Is.EqualTo(150.0).Within(0.05), "watts typed at the rider's FTP");
            Assert.That(In(view, "ValueOnPowerW").GetComponent<TMP_InputField>().text, Is.EqualTo(System.Math.Round(1.10 * ftp).ToString("0") + " W"), "the watt field follows the % field");
            Assert.That(view.PaletteRect(WorkoutBlockType.Warmup), Is.Not.Null);
            Assert.That(GameObject.Find("PaletteMaxEffort"), Is.Null, "no max effort in the palette");
            Assert.That(GameObject.Find("Erg"), Is.Null, "no ERG / SIM switch");
            Assert.That(view.Draft.Changed, Is.True);

            // SAVE: the builder closes, the file is there, MY WORKOUTS shows it selected.
            Click(In(view, "Save"));
            yield return null;
            Assert.That(WorkoutBuilderView.Current, Is.Null);
            string file = Path.Combine(folder, "builder-test.zwo");
            Assert.That(File.Exists(file), Is.True);
            Assert.That(menu.SelectedWorkout?.Id, Is.EqualTo("imported-builder-test"));
            Assert.That(menu.ListedWorkouts.Select(w => w.Id), Is.EqualTo(new[] { "imported-builder-test" }));
            Workout saved = ZwoParser.ParseFile(file).Workout;
            Assert.That(saved.Blocks.Select(b => b.Type), Is.EqualTo(new[] { WorkoutBlockType.Ramp, WorkoutBlockType.Warmup, WorkoutBlockType.Cooldown, WorkoutBlockType.IntervalsT }));
            Assert.That(saved.Blocks[3].Repeat, Is.EqualTo(5));
            Assert.That(saved.Blocks[3].Mode, Is.EqualTo(WorkoutControlMode.Erg));
            Assert.That(saved.Blocks[3].OnPower!.Value.Value, Is.EqualTo(1.10).Within(1e-6));
            Assert.That(GameObject.Find("EditWorkout"), Is.Not.Null);
            Assert.That(GameObject.Find("DeleteWorkout"), Is.Not.Null);
            Assert.That(GameObject.Find("CopyWorkout"), Is.Null);

            // EDIT: remove the ramp, save over the same file.
            WorkoutBuilderView? edit = menu.EditSelected();
            Assert.That(edit, Is.Not.Null);
            Assert.That(edit!.OwnPath, Is.EqualTo(file));
            edit.SelectBlock(0);
            yield return null;
            Click(In(edit, "Delete"));
            yield return null;
            Click(In(edit, "Save"));
            yield return null;
            Assert.That(Directory.GetFiles(folder), Is.EqualTo(new[] { file }));
            Assert.That(ZwoParser.ParseFile(file).Workout.Blocks.Count, Is.EqualTo(3));

            // DELETE with the confirmation.
            menu.DeleteSelected();
            yield return null;
            Assert.That(GameObject.Find("ConfirmPanel"), Is.Not.Null);
            Click(GameObject.Find("ConfirmPanel").transform.Find("ConfirmCard/Confirm").gameObject);
            yield return null;
            Assert.That(File.Exists(file), Is.False);
            Assert.That(menu.ListedWorkouts, Is.Empty);
            yield return Load(AppFlow.HomeScene);
        }

        [UnityTest]
        public IEnumerator ACopyOfABuiltInWorkoutAsksBeforeLeavingWithChanges()
        {
            HomeMenu menu = null!;
            yield return OpenWorkouts(m => menu = m);
            menu.ShowWorkoutShelf(WorkoutCategory.Endurance);
            yield return null;
            Assert.That(GameObject.Find("CopyWorkout"), Is.Not.Null);
            Assert.That(GameObject.Find("EditWorkout"), Is.Null);
            Workout source = menu.SelectedWorkout!;

            // Unchanged: CANCEL closes at once.
            WorkoutBuilderView? copy = menu.CopySelected();
            Assert.That(copy, Is.Not.Null);
            Assert.That(copy!.Draft.Name, Is.EqualTo(Loc.T("workouts.copy_name", Loc.Text(source.Name))));
            Assert.That(copy.Draft.TotalS, Is.EqualTo(source.TotalDurationS).Within(1e-6));
            Assert.That(copy.OwnPath, Is.Null);
            Click(In(copy, "Cancel"));
            yield return null;
            Assert.That(WorkoutBuilderView.Current, Is.Null);

            // Changed: CANCEL asks; KEEP EDITING stays, LEAVE closes without saving.
            copy = menu.CopySelected();
            copy!.AddFromPalette(WorkoutBlockType.SteadyState);
            Click(In(copy, "Cancel"));
            yield return null;
            Assert.That(copy.ConfirmOpen, Is.True);
            Click(In(copy, "Keep"));
            yield return null;
            Assert.That(WorkoutBuilderView.Current, Is.SameAs(copy));
            Click(In(copy, "Cancel"));
            yield return null;
            Click(In(copy, "Confirm"));
            yield return null;
            Assert.That(WorkoutBuilderView.Current, Is.Null);
            Assert.That(Directory.GetFiles(folder), Is.Empty);
            yield return Load(AppFlow.HomeScene);
        }

        [UnityTest]
        public IEnumerator SaveAndRideStartsTheBuiltWorkout()
        {
            HomeMenu menu = null!;
            yield return OpenWorkouts(m => menu = m);
            WorkoutBuilderView view = menu.NewWorkout();
            view.AddFromPalette(WorkoutBlockType.SteadyState);
            ZSim.Unity.Devices.DeviceManager.Instance.UseDemoBike(); // without a bike and the demo switch off, a ride opens Devices
            Click(In(view, "SaveAndRide"));

            float until = Time.realtimeSinceStartup + 20f;
            DemoRideController? ride = null;
            while (ride == null && Time.realtimeSinceStartup < until)
            {
                yield return null;
                ride = Object.FindFirstObjectByType<DemoRideController>();
            }

            Assert.That(ride, Is.Not.Null, "SAVE AND RIDE loads the ride");
            yield return null;
            yield return null;
            Assert.That(ride!.ActiveWorkout, Is.Not.Null);
            Assert.That(WorkoutFolderImporter.IsImportedId(ride.ActiveWorkout!.Id), Is.True);
            Assert.That(ride.ActiveWorkout.Blocks.Select(b => b.Type), Is.EqualTo(new[] { WorkoutBlockType.Warmup, WorkoutBlockType.SteadyState, WorkoutBlockType.Cooldown }));
            Assert.That(ride.Engine!.Workout, Is.Not.Null);
            yield return Load(AppFlow.HomeScene);
        }

        // ---- helpers -------------------------------------------------------------------------------------------------------

        private static IEnumerator OpenWorkouts(System.Action<HomeMenu> found)
        {
            yield return Load(AppFlow.HomeScene);
            HomeMenu? menu = Object.FindFirstObjectByType<HomeMenu>();
            Assert.That(menu, Is.Not.Null);
            SplashOverlay? splash = Object.FindFirstObjectByType<SplashOverlay>();
            if (splash != null)
            {
                splash.gameObject.SetActive(false);
            }

            menu!.Show("workouts");
            yield return null;
            found(menu);
        }

        private static WorkoutBlockType[] Types(WorkoutBuilderView view)
        {
            return view.Draft.Blocks.Select(b => b.Type).ToArray();
        }

        /// <summary>An active element of the builder by name (Home has elements of the same names).</summary>
        private static GameObject In(WorkoutBuilderView view, string name)
        {
            foreach (Transform t in view.GetComponentsInChildren<Transform>(false))
            {
                if (t.name == name)
                {
                    return t.gameObject;
                }
            }

            Assert.Fail(name + " is not on the builder");
            return null!;
        }

        private static void Click(GameObject go)
        {
            Button? button = go.GetComponent<Button>();
            Assert.That(button, Is.Not.Null, go.name + " is a button");
            Assert.That(button!.interactable, Is.True, go.name + " can be pressed");
            button.onClick.Invoke();
        }

        private static Vector2 Centre(RectTransform rect)
        {
            return RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
        }

        /// <summary>A drag through the EventSystem, as a mouse or a finger sends it.</summary>
        private static void Drag(GameObject source, Vector2 from, Vector2 to)
        {
            var data = new PointerEventData(EventSystem.current) { position = from, pressPosition = from, button = PointerEventData.InputButton.Left };
            ExecuteEvents.Execute(source, data, ExecuteEvents.initializePotentialDrag);
            data.dragging = true;
            ExecuteEvents.Execute(source, data, ExecuteEvents.beginDragHandler);
            data.position = Vector2.Lerp(from, to, 0.5f);
            ExecuteEvents.Execute(source, data, ExecuteEvents.dragHandler);
            data.position = to;
            ExecuteEvents.Execute(source, data, ExecuteEvents.dragHandler);
            ExecuteEvents.Execute(source, data, ExecuteEvents.endDragHandler);
        }

        private static IEnumerator Load(string scene)
        {
            AsyncOperation operation = SceneManager.LoadSceneAsync(scene, LoadSceneMode.Single);
            while (!operation.isDone)
            {
                yield return null;
            }

            yield return null;
            yield return null;
        }
    }
}
