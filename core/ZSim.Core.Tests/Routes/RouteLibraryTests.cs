#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Library;

namespace ZSim.Core.Tests.Routes
{
    /// <summary>The route library: listing by category, lazy and cached loading, registration rules, descriptors.</summary>
    [TestFixture]
    public class RouteLibraryTests
    {
        private static readonly string[] GrandTourIds =
        {
            "gt_alpe_dhuez", "gt_tourmalet_sainte_marie", "gt_ventoux_bedoin", "gt_galibier_valloire", "gt_stelvio_bormio",
            "gt_mortirolo_mazzo", "gt_gavia_ponte_di_legno", "gt_zoncolan_ovaro", "gt_angliru_la_vega", "gt_lagos_covadonga",
            "gt_velefique", "gt_ancares", "gt_finale_champs_style", "gt_finale_madrid_style",
        };

        private static RouteDescriptor Descriptor(string id, RouteCategory category = RouteCategory.Custom)
        {
            return new RouteDescriptor(id, "Route " + id, category, RouteWorldTheme.City, 100.0, 0.0, 1, "Test route.", RouteSourceKind.Authored, "Test.");
        }

        private static RouteTrack Track(string id)
        {
            var samples = new List<RouteSample>();
            for (int i = 0; i <= 20; i++)
            {
                samples.Add(new RouteSample(5.0 * i, 0.0, 0.0, 5.0 * i, 0.0, RouteSurface.Asphalt, 6.0, 0.0, 2));
            }

            return new RouteTrack(id, "Route " + id, "test", 1, RouteDirection.Forward, samples);
        }

        // ---- listing -------------------------------------------------------------------------------------------------

        [Test]
        public void TheBuiltInLibraryFillsEveryShelfButCustom()
        {
            RouteLibrary library = RouteLibrary.CreateBuiltIn();

            Assert.Multiple(() =>
            {
                Assert.That(library.Count, Is.EqualTo(29));
                Assert.That(library.Categories, Is.EqualTo(new[] { RouteCategory.CostaAzahar, RouteCategory.AltaMontana, RouteCategory.GrandTours, RouteCategory.Others }));
                Assert.That(library.GetByCategory(RouteCategory.AltaMontana).Select(d => d.Id), Is.EqualTo(ZSim.Core.Routes.Worlds.W2AltaMontana.Descriptors.Select(d => d.Id)), "the NORTHERN VALLEYS shelf");
                Assert.That(library.GetByCategory(RouteCategory.Others).Select(d => d.Id), Is.EqualTo(new[] { "city_old_town", "mountain_alta_pass", "sea_azahar_coast" }), "the three authored routes share OTHERS");
                Assert.That(library.GetByCategory(RouteCategory.City), Is.Empty);
                Assert.That(library.GetByCategory(RouteCategory.Mountains), Is.Empty);
                Assert.That(library.GetByCategory(RouteCategory.Sea), Is.Empty);
                Assert.That(library.GetByCategory(RouteCategory.GrandTours).Select(d => d.Id), Is.EqualTo(GrandTourIds));
                Assert.That(library.GetByCategory(RouteCategory.Custom), Is.Empty);
            });
        }

        [Test]
        public void DescriptorsComeInRegistrationOrderWithUniqueValidIds()
        {
            IReadOnlyList<RouteDescriptor> descriptors = RouteLibrary.CreateBuiltIn().Descriptors;

            Assert.Multiple(() =>
            {
                Assert.That(descriptors.Select(d => d.Id).Take(8), Is.EqualTo(ZSim.Core.Routes.Worlds.W1CostaAzahar.Descriptors.Select(d => d.Id)));
                Assert.That(descriptors.Select(d => d.Id).Skip(8).Take(4), Is.EqualTo(ZSim.Core.Routes.Worlds.W2AltaMontana.Descriptors.Select(d => d.Id)));
                Assert.That(descriptors.Select(d => d.Id).Skip(12).Take(3), Is.EqualTo(new[] { "city_old_town", "mountain_alta_pass", "sea_azahar_coast" }));
                Assert.That(descriptors.Select(d => d.Id).Skip(15), Is.EqualTo(GrandTourIds));
                Assert.That(descriptors.Select(d => d.Id), Is.Unique);
                Assert.That(descriptors.All(d => RouteDescriptor.IsValidId(d.Id)), Is.True);
            });
        }

        [Test]
        public void EveryShelfMatchesItsScenery()
        {
            RouteLibrary library = RouteLibrary.CreateBuiltIn();

            Assert.Multiple(() =>
            {
                Assert.That(library.GetByCategory(RouteCategory.Others).Select(d => d.WorldTheme), Is.EqualTo(new[] { RouteWorldTheme.City, RouteWorldTheme.Mountain, RouteWorldTheme.Coast }), "the shelf changed, the scenery did not");
                Assert.That(library.GetByCategory(RouteCategory.AltaMontana).Select(d => d.WorldTheme), Is.All.EqualTo(RouteWorldTheme.Mountain));
                Assert.That(
                    library.GetByCategory(RouteCategory.GrandTours).Where(d => d.IsLoop).Select(d => d.WorldTheme),
                    Is.EqualTo(new[] { RouteWorldTheme.City, RouteWorldTheme.City }),
                    "the two finishing circuits are city loops");
                Assert.That(
                    library.GetByCategory(RouteCategory.GrandTours).Where(d => !d.IsLoop).Select(d => d.WorldTheme),
                    Is.All.EqualTo(RouteWorldTheme.Mountain));
            });
        }

        // ---- lazy and cached loading ---------------------------------------------------------------------------------

        [Test]
        public void NothingIsBuiltUntilARouteIsAskedFor()
        {
            RouteLibrary library = RouteLibrary.CreateBuiltIn();

            Assert.That(library.Descriptors.Select(d => library.IsLoaded(d.Id)), Is.All.False);

            RouteTrack route = library.GetRoute("sea_azahar_coast");

            Assert.Multiple(() =>
            {
                Assert.That(route.Id, Is.EqualTo("sea_azahar_coast"));
                Assert.That(library.IsLoaded("sea_azahar_coast"), Is.True);
                Assert.That(library.Descriptors.Count(d => library.IsLoaded(d.Id)), Is.EqualTo(1));
            });
        }

        [Test]
        public void ALoadedRouteIsCachedUntilTheCacheIsCleared()
        {
            var library = new RouteLibrary();
            int builds = 0;
            library.Register(Descriptor("counted"), () =>
            {
                builds++;
                return Track("counted");
            });

            Assert.That(library.TryGetRoute("counted", out RouteTrack? first), Is.True);
            Assert.That(library.TryGetRoute("counted", out RouteTrack? second), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(builds, Is.EqualTo(1));
                Assert.That(second, Is.SameAs(first));
            });

            library.ClearCache();

            Assert.Multiple(() =>
            {
                Assert.That(library.IsLoaded("counted"), Is.False);
                Assert.That(library.GetRoute("counted"), Is.Not.SameAs(first));
                Assert.That(builds, Is.EqualTo(2));
            });
        }

        [Test]
        public void ARouteRegisteredLoadedStaysLoadedAfterClearingTheCache()
        {
            var library = new RouteLibrary();
            RouteTrack track = Track("imported");
            library.Register(Descriptor("imported"), track);

            library.ClearCache();

            Assert.Multiple(() =>
            {
                Assert.That(library.IsLoaded("imported"), Is.True);
                Assert.That(library.GetRoute("imported"), Is.SameAs(track));
            });
        }

        [Test]
        public void AFailingLoaderIsTriedAgainNextTime()
        {
            var library = new RouteLibrary();
            int calls = 0;
            library.Register(Descriptor("flaky"), () =>
            {
                calls++;
                if (calls == 1)
                {
                    throw new InvalidOperationException("first call fails");
                }

                return Track("flaky");
            });

            Assert.Throws<InvalidOperationException>(() => library.TryGetRoute("flaky", out _));
            Assert.That(library.IsLoaded("flaky"), Is.False);
            Assert.That(library.GetRoute("flaky").Id, Is.EqualTo("flaky"));
            Assert.That(calls, Is.EqualTo(2));
        }

        [Test]
        public void ATrackMustCarryItsDescriptorsId()
        {
            var library = new RouteLibrary();
            library.Register(Descriptor("expected"), () => Track("something_else"));

            Assert.Multiple(() =>
            {
                Assert.Throws<InvalidOperationException>(() => library.GetRoute("expected"));
                Assert.Throws<InvalidOperationException>(() => library.Register(Descriptor("expected"), Track("other")));
            });
        }

        [Test]
        public void ConcurrentRequestsBuildARouteOnce()
        {
            var library = new RouteLibrary();
            int builds = 0;
            library.Register(Descriptor("shared"), () =>
            {
                Interlocked.Increment(ref builds);
                Thread.Sleep(20);
                return Track("shared");
            });

            var tracks = new RouteTrack[16];
            Parallel.For(0, tracks.Length, i => tracks[i] = library.GetRoute("shared"));

            Assert.Multiple(() =>
            {
                Assert.That(builds, Is.EqualTo(1));
                Assert.That(tracks.Distinct().Count(), Is.EqualTo(1));
            });
        }

        // ---- registration --------------------------------------------------------------------------------------------

        [Test]
        public void RegisteringAnIdAgainReplacesTheRouteInPlace()
        {
            var library = new RouteLibrary();
            library.Register(Descriptor("first"), Track("first"));
            library.Register(Descriptor("second"), Track("second"));
            library.Register(Descriptor("third"), Track("third"));
            RouteTrack replacement = Track("second");
            var renamed = new RouteDescriptor("second", "Renamed", RouteCategory.City, RouteWorldTheme.City, 100.0, 0.0, 2, "New.", RouteSourceKind.Authored, "Test.");

            library.Register(renamed, replacement);

            Assert.Multiple(() =>
            {
                Assert.That(library.Count, Is.EqualTo(3));
                Assert.That(library.Descriptors.Select(d => d.Id), Is.EqualTo(new[] { "first", "second", "third" }));
                Assert.That(library.Descriptors[1], Is.SameAs(renamed));
                Assert.That(library.GetRoute("second"), Is.SameAs(replacement));
                Assert.That(library.GetByCategory(RouteCategory.City).Single().Name, Is.EqualTo("Renamed"));
            });
        }

        [Test]
        public void RemoveForgetsARoute()
        {
            var library = new RouteLibrary();
            library.Register(Descriptor("keep"), Track("keep"));
            library.Register(Descriptor("drop"), Track("drop"));

            Assert.Multiple(() =>
            {
                Assert.That(library.Remove("drop"), Is.True);
                Assert.That(library.Remove("drop"), Is.False);
                Assert.That(library.Contains("drop"), Is.False);
                Assert.That(library.Descriptors.Select(d => d.Id), Is.EqualTo(new[] { "keep" }));
            });
        }

        [Test]
        public void UnknownIdsAreNotFound()
        {
            RouteLibrary library = RouteLibrary.CreateBuiltIn();

            Assert.Multiple(() =>
            {
                Assert.That(library.Contains("no_such_route"), Is.False);
                Assert.That(library.TryGetDescriptor("no_such_route", out RouteDescriptor? descriptor), Is.False);
                Assert.That(descriptor, Is.Null);
                Assert.That(library.TryGetRoute("no_such_route", out RouteTrack? route), Is.False);
                Assert.That(route, Is.Null);
                Assert.That(library.TryGetRoute(null!, out _), Is.False);
                Assert.That(library.IsLoaded("no_such_route"), Is.False);
                Assert.Throws<KeyNotFoundException>(() => library.GetRoute("no_such_route"));
            });
        }

        [Test]
        public void RegisterChecksItsArguments()
        {
            var library = new RouteLibrary();

            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentNullException>(() => library.Register(null!, () => Track("x1")));
                Assert.Throws<ArgumentNullException>(() => library.Register(Descriptor("x1"), (Func<RouteTrack>)null!));
                Assert.Throws<ArgumentNullException>(() => library.Register(Descriptor("x1"), (RouteTrack)null!));
                Assert.Throws<ArgumentNullException>(() => library.Register((ProfileRoute)null!));
            });
        }

        // ---- descriptors ---------------------------------------------------------------------------------------------

        [Test]
        public void DescriptorsRejectValuesThePickerCannotShow()
        {
            RouteDescriptor Make(string id = "valid_id", string name = "Name", double length = 1000.0, double ascent = 10.0, int difficulty = 3)
            {
                return new RouteDescriptor(id, name, RouteCategory.City, RouteWorldTheme.City, length, ascent, difficulty, "Text.", RouteSourceKind.Authored, "Credit.");
            }

            Assert.Multiple(() =>
            {
                Assert.That(Make().Difficulty, Is.EqualTo(3));
                Assert.Throws<ArgumentException>(() => Make(id: "Bad-Id"));
                Assert.Throws<ArgumentException>(() => Make(name: " "));
                Assert.Throws<ArgumentOutOfRangeException>(() => Make(length: 0.0));
                Assert.Throws<ArgumentOutOfRangeException>(() => Make(length: double.NaN));
                Assert.Throws<ArgumentOutOfRangeException>(() => Make(ascent: -1.0));
                Assert.Throws<ArgumentOutOfRangeException>(() => Make(difficulty: 0));
                Assert.Throws<ArgumentOutOfRangeException>(() => Make(difficulty: 6));
            });
        }

        [TestCase("ab", true)]
        [TestCase("city_old_town", true)]
        [TestCase("gt_2026", true)]
        [TestCase("a", false)]
        [TestCase("1route", false)]
        [TestCase("_route", false)]
        [TestCase("Route", false)]
        [TestCase("my-route", false)]
        [TestCase("my route", false)]
        [TestCase("", false)]
        [TestCase(null, false)]
        public void IdsFollowTheRouteFormat(string? id, bool valid)
        {
            Assert.That(RouteDescriptor.IsValidId(id), Is.EqualTo(valid));
        }

        [Test]
        public void IdsAreAtMostSixtyFourCharacters()
        {
            Assert.Multiple(() =>
            {
                Assert.That(RouteDescriptor.IsValidId("a" + new string('b', 63)), Is.True);
                Assert.That(RouteDescriptor.IsValidId("a" + new string('b', 64)), Is.False);
            });
        }

        // ---- difficulty ----------------------------------------------------------------------------------------------

        [Test]
        public void TheDifficultyEstimateGrowsWithClimbingAndStaysInRange()
        {
            Assert.Multiple(() =>
            {
                Assert.That(RouteDifficulty.Estimate(15000.0, 40.0, 30.0), Is.EqualTo(1), "a flat city loop");
                Assert.That(RouteDifficulty.Estimate(100000.0, 0.0, 10.0), Is.EqualTo(2), "a long flat ride");
                Assert.That(RouteDifficulty.Estimate(13800.0, 1120.0, 1850.0), Is.EqualTo(4), "Alpe d'Huez");
                Assert.That(RouteDifficulty.Estimate(10100.0, 1210.0, 1735.0), Is.EqualTo(5), "Zoncolan");
                Assert.That(RouteDifficulty.Estimate(1000.0, 5000.0, 9000.0), Is.EqualTo(5));
                Assert.That(RouteDifficulty.Estimate(1000.0, -5.0, 0.0), Is.EqualTo(1), "a negative ascent counts as none");
                Assert.Throws<ArgumentOutOfRangeException>(() => RouteDifficulty.Estimate(0.0, 10.0, 10.0));
            });

            int previous = 1;
            for (double ascent = 0.0; ascent <= 2000.0; ascent += 50.0)
            {
                int difficulty = RouteDifficulty.Estimate(15000.0, ascent, 500.0 + ascent);
                Assert.That(difficulty, Is.InRange(previous, 5), "ascent " + ascent);
                previous = difficulty;
            }
        }
    }
}
