#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZSim.Unity.World
{
    /// <summary>
    /// The living layer of the generated world: arches, barriers, bunting,
    /// kilometre stones and guard rails beside the road, spectators who cheer the rider, birds, balloons, boats and
    /// turbines. Built once from the route by the ride controller; this component then animates what moves. It is
    /// presentation only: nothing here feeds the ride engine.
    /// </summary>
    public sealed class WorldLife : MonoBehaviour
    {
        private Spectators? spectators;
        private Birds? birds;
        private Drifters? drifters;
        private Confetti? confetti;
        private Animals? animals;
        private WorldContext? world;
        private GameObject? finishArch;

        /// <summary>Boost gates standing in the world (0 without boosts).</summary>
        public int GateCount { get; private set; }

        /// <summary>True once a finish arch was raised during the ride.</summary>
        public bool HasFinishArch => finishArch != null;

        public int SpectatorCount => spectators?.Count ?? 0;

        public int BirdCount => birds?.Count ?? 0;

        /// <summary>Builds the living layer under the context's root; null (with a warning in the log) when the world shader is not in the build.</summary>
        public static WorldLife? Build(WorldContext context)
        {
            if (!context.CreateMaterials())
            {
                ZSimRuntime.Log.Warning("World", "world shader " + WorldContext.ShaderResource + " not found or not supported; no living world");
                return null;
            }

            var go = new GameObject("WorldLife");
            go.transform.SetParent(context.Root, false);
            WorldLife life = go.AddComponent<WorldLife>();
            life.world = context;
            try
            {
                List<RoadsideEvent> events = RoadsideProps.EventsOf(context);
                Transform props = Child(go.transform, "Roadside");

                // The extra ZYCLE arches join the events; the logos go on arches, barriers, flags and RooDol boards.
                BrandLogos? logos = BrandLogos.Ready() ? new BrandLogos() : null;
                List<ZSim.Core.Routes.BrandItem> brand = logos != null ? BrandProps.Plan(context, events) : new List<ZSim.Core.Routes.BrandItem>();
                BrandProps.AddArches(events, brand);
                int propCount = RoadsideProps.Build(context, props, events, logos);
                if (logos != null)
                {
                    int brandCount = BrandProps.Build(context, Child(go.transform, "Brand"), events, brand, logos);
                    int logoCount = logos.Count;
                    int logoMeshes = logos.Finish(context, Child(go.transform, "Logos"));
                    ZSimRuntime.Log.Info("World", "brand: " + brand.Count + " placed (" + string.Join(", ", brand.ConvertAll(b => b.Kind + " " + b.S.ToString("0", System.Globalization.CultureInfo.InvariantCulture))) + "), "
                        + brandCount + " flags and boards built, " + logoCount + " logos in " + logoMeshes + " meshes");
                }
                else
                {
                    ZSimRuntime.Log.Warning("World", "brand shader " + BrandLogos.ShaderResource + " or its logos not in the build; no logos in the world");
                }
                var visitors = new List<PeopleSpot>();
                var pastures = new List<Vector3>();
                int features = MountainFeatures.Build(context, props, events, visitors, pastures);
                pastures.AddRange(context.Herds);
                life.spectators = new Spectators(context);
                life.spectators.Build(Child(go.transform, "Spectators"), events, visitors);
                life.birds = new Birds(context);
                life.birds.Build(Child(go.transform, "Birds"));
                life.drifters = new Drifters(context);
                life.drifters.Build(Child(go.transform, "Drifters"));
                life.confetti = new Confetti(context);
                life.confetti.Build(go.transform, events);
                life.animals = new Animals(context);
                life.animals.Build(Child(go.transform, "Animals"), pastures);
                ZSimRuntime.Log.Info("World", "living world: " + events.Count + " arches, " + propCount + " roadside objects, " + life.spectators.Count + " spectators, "
                    + life.birds.Count + " birds, " + life.animals.Count + " animals, " + life.drifters.Count + " balloons, boats and turbines, " + features + " mountain features");
            }
            catch (Exception e)
            {
                // The ride must start even when a generator fails on an unusual route.
                ZSimRuntime.Log.Error("World", "living world incomplete", e);
            }

            return life;
        }

        /// <summary>The flagpole gates of a ride with boosts, at the engine's gate positions.</summary>
        public void BuildGates(System.Collections.Generic.IReadOnlyList<double> gates)
        {
            if (world == null || GateCount > 0)
            {
                return;
            }

            try
            {
                GateCount = BoostGates.Build(world, Child(transform, "Gates"), gates);
                ZSimRuntime.Log.Info("World", "boost gates: " + GateCount);
            }
            catch (Exception e)
            {
                ZSimRuntime.Log.Error("World", "boost gates incomplete", e);
            }
        }

        /// <summary>
        /// Raises the FINISH arch of a race whose line was not known when the world was built (a distance on a loop, a
        /// time race), with confetti for the first rider under it. Once only.
        /// </summary>
        public void RaiseFinishArch(double s)
        {
            if (world == null || finishArch != null)
            {
                return;
            }

            try
            {
                var finish = new RoadsideEvent(s, "FINISH", WorldContext.ZycleRed, 0f, 0f, 0f);
                finishArch = RoadsideProps.RaiseArch(world, transform, finish);
                confetti?.AddArch(finish);
                ZSimRuntime.Log.Info("World", "finish arch raised at " + s.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " m");
            }
            catch (Exception e)
            {
                ZSimRuntime.Log.Error("World", "finish arch not raised", e);
            }
        }

        private void Update()
        {
            float time = Time.time;
            float deltaTime = Time.deltaTime;
            spectators?.Tick(time, deltaTime);
            birds?.Tick(time, deltaTime);
            drifters?.Tick(time, deltaTime);
            confetti?.Tick(time, deltaTime);
            animals?.Tick(time);
        }

        private static Transform Child(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }
    }
}
