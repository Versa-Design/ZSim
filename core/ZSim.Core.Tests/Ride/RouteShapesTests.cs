#nullable enable
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Ride;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Worlds;

namespace ZSim.Core.Tests.Ride
{
    /// <summary>
    /// Every route has a shape version; bests and ghosts keep it, and one set on a road that has
    /// changed since is dropped.
    /// </summary>
    [TestFixture]
    public class RouteShapesTests
    {
        private static RouteCatalog Catalog()
        {
            return new RouteCatalog(W2AltaMontana.Network.Routes.Concat(W1CostaAzahar.Network.Routes));
        }

        [Test]
        public void TheShapeIsStableAndDiffersBetweenRoutes()
        {
            RouteTrack pass = W2AltaMontana.Network.Routes.Single(r => r.Id == "w2_the_pass");
            RouteTrack hard = W2AltaMontana.Network.Routes.Single(r => r.Id == "w2_hard_side");
            Assert.Multiple(() =>
            {
                Assert.That(RouteShapes.Of(pass), Has.Length.EqualTo(16));
                Assert.That(RouteShapes.Of(pass), Is.EqualTo(RouteShapes.Of(pass)));
                Assert.That(RouteShapes.Of(pass), Is.Not.EqualTo(RouteShapes.Of(hard)));
            });
        }

        [Test]
        public void AWorldSegmentTakesItsShapeFromTheFirstRouteThatRidesIt()
        {
            var shapes = new RouteShapes(Catalog());
            RouteTrack first = W2AltaMontana.Network.Routes.First(r => r.Segments.Any(s => WorldNetworkBuilder.WorldSegmentId(s.Id) == "kom_brana"));
            string? onFirst = shapes.ShapeOfKey(PersonalBestStore.SegmentKey(first.Id, first.Segments.First(s => WorldNetworkBuilder.WorldSegmentId(s.Id) == "kom_brana").Id));
            Assert.Multiple(() =>
            {
                Assert.That(onFirst, Is.Not.Null);
                Assert.That(shapes.ShapeOfKey(PersonalBestStore.WorldSegmentKey(W2AltaMontana.WorldId, "kom_brana")), Is.EqualTo(onFirst));
                Assert.That(shapes.ShapeOfKey(PersonalBestStore.WorldSegmentKey(W2AltaMontana.WorldId, "nowhere")), Is.Null);
                Assert.That(shapes.ShapeOfKey(PersonalBestStore.RouteKey("nowhere", 1)), Is.Null);
            });
        }

        [Test]
        public void StaleAndUnversionedHeroBestsAreDroppedAndTheRestKept()
        {
            var shapes = new RouteShapes(Catalog());
            var store = new PersonalBestStore();
            store.SetRouteBest("w2_the_pass", 1, 2500.0);
            store.SetSegmentBest("w2_the_pass", "kom_brana", 2400.0);
            store.SetRouteBest("custom_gpx_route", 1, 900.0);
            var file = new PersonalBestFile();
            file.Update("rider", store, shapes.ShapeOfKey);
            string routeKey = PersonalBestStore.RouteKey("w2_the_pass", 1);
            Assert.That(file.ShapeOf("rider", routeKey), Is.EqualTo(shapes.ShapeOfRoute("w2_the_pass")));

            // Written today: everything stays.
            PersonalBestFile read = PersonalBestFile.Parse(file.ToJson());
            Assert.That(read.DropStale(shapes.IsCurrent), Is.EqualTo(0));
            Assert.That(read.StoreFor("rider").Count, Is.EqualTo(3));

            // The pass changed since: its bests go, the unknown route keeps its time.
            string json = file.ToJson().Replace(file.ShapeOf("rider", routeKey)!, "0000000000000000");
            PersonalBestFile changed = PersonalBestFile.Parse(json);
            Assert.That(changed.DropStale(shapes.IsCurrent), Is.EqualTo(1));
            Assert.That(changed.StoreFor("rider").TryGetRouteBest("w2_the_pass", 1, out _), Is.False);
            Assert.That(changed.StoreFor("rider").TryGetSegmentBest("w2_the_pass", "kom_brana", out _), Is.True);

            // A file from before shape versions: hero-world bests go, others stay.
            PersonalBestFile old = PersonalBestFile.Parse("{\"version\": 1, \"riders\": {\"rider\": {\"route:w2_the_pass/1\": 2500.0, \"route:custom_gpx_route/1\": 900.0}}}");
            Assert.That(old.DropStale(shapes.IsCurrent), Is.EqualTo(1));
            Assert.That(old.StoreFor("rider").TryGetRouteBest("custom_gpx_route", 1, out _), Is.True);
        }

        [Test]
        public void AnUnchangedBestKeepsItsShapeAndANewOneTakesTodays()
        {
            var store = new PersonalBestStore();
            store.SetRouteBest("w2_the_pass", 1, 2500.0);
            var file = new PersonalBestFile();
            file.Update("rider", store, key => "aaaaaaaaaaaaaaaa");
            store.SetRouteBest("w2_hard_side", 1, 2000.0);
            file.Update("rider", store, key => "bbbbbbbbbbbbbbbb");
            Assert.Multiple(() =>
            {
                Assert.That(file.ShapeOf("rider", PersonalBestStore.RouteKey("w2_the_pass", 1)), Is.EqualTo("aaaaaaaaaaaaaaaa"));
                Assert.That(file.ShapeOf("rider", PersonalBestStore.RouteKey("w2_hard_side", 1)), Is.EqualTo("bbbbbbbbbbbbbbbb"));
            });
        }

        [Test]
        public void AGhostKeepsItsShapeAndAnOldGhostHasNone()
        {
            var trace = new GhostTrace("pb", "PB", new List<double> { 0, 1 }, new List<double> { 0, 8 });
            GhostFile ghost = new GhostFile("w2_the_pass", 1, 1.0, trace).WithShape("0123456789abcdef");
            GhostFile? read = GhostFile.Parse(ghost.Write());
            GhostFile? old = GhostFile.Parse("{\"version\": 1, \"routeId\": \"w2_the_pass\", \"laps\": 1, \"timeS\": 1, \"t\": [0, 1], \"d\": [0, 8]}");
            var shapes = new RouteShapes(Catalog());
            string key = PersonalBestStore.RouteKey("w2_the_pass", 1);
            Assert.Multiple(() =>
            {
                Assert.That(read!.Shape, Is.EqualTo("0123456789abcdef"));
                Assert.That(old!.Shape, Is.Null);
                Assert.That(shapes.IsCurrent(key, read.Shape), Is.False, "another road");
                Assert.That(shapes.IsCurrent(key, old.Shape), Is.False, "a hero-world ghost from before shape versions");
                Assert.That(shapes.IsCurrent(key, shapes.ShapeOfRoute("w2_the_pass")), Is.True);
            });
        }
    }
}
