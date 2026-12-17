#nullable enable
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Demo;
using ZSim.Core.Ride;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Library;

namespace ZSim.Core.Tests.Ride
{
    /// <summary>The route catalogue with libraries: the picker lists descriptors by category, the ride engine resolves any of them by id.</summary>
    [TestFixture]
    public class RouteCatalogLibraryTests
    {
        private static RouteTrack Straight(string id, double lengthM = 100.0)
        {
            var samples = new List<RouteSample>();
            for (int i = 0; i * 5.0 <= lengthM; i++)
            {
                samples.Add(new RouteSample(5.0 * i, 0.0, 0.0, 5.0 * i, 0.0, RouteSurface.Asphalt, 6.0, 0.0, 2));
            }

            return new RouteTrack(id, "Route " + id, "test", 1, RouteDirection.Forward, samples);
        }

        private static RouteDescriptor Describe(string id, RouteCategory category)
        {
            return new RouteDescriptor(id, "Route " + id, category, RouteWorldTheme.City, 100.0, 0.0, 1, "Test.", RouteSourceKind.Authored, "Test.");
        }

        [Test]
        public void TheCatalogListsTheLibrarysDescriptorsByCategory()
        {
            var catalog = new RouteCatalog();
            catalog.AddLibrary(RouteLibrary.CreateBuiltIn());
            IRouteDirectory directory = catalog;

            Assert.Multiple(() =>
            {
                Assert.That(directory.Descriptors.Count, Is.EqualTo(29));
                Assert.That(directory.GetDescriptors(RouteCategory.GrandTours).Count, Is.EqualTo(14));
                Assert.That(directory.GetDescriptors(RouteCategory.Others).Select(d => d.Id), Is.EqualTo(new[] { "city_old_town", "mountain_alta_pass", "sea_azahar_coast" }));
                Assert.That(directory.GetDescriptors(RouteCategory.Custom), Is.Empty);
                Assert.That(directory.TryGetDescriptor("gt_stelvio_bormio", out RouteDescriptor? stelvio), Is.True);
                Assert.That(stelvio!.Source, Is.EqualTo(RouteSourceKind.ProfileApproximation));
                Assert.That(directory.TryGetDescriptor("nothing_here", out _), Is.False);
            });
        }

        [Test]
        public void TheCatalogResolvesLibraryRoutesByIdAndLoadsThemOnDemand()
        {
            RouteLibrary library = RouteLibrary.CreateBuiltIn();
            var catalog = new RouteCatalog();
            catalog.AddLibrary(library);
            IRouteResolver resolver = catalog;

            Assert.That(library.IsLoaded("gt_ventoux_bedoin"), Is.False);
            Assert.That(resolver.TryGetRoute("gt_ventoux_bedoin", out RouteTrack? ventoux), Is.True);

            Assert.Multiple(() =>
            {
                Assert.That(ventoux!.Id, Is.EqualTo("gt_ventoux_bedoin"));
                Assert.That(library.IsLoaded("gt_ventoux_bedoin"), Is.True);
                Assert.That(library.IsLoaded("gt_alpe_dhuez"), Is.False, "only the route asked for is built");
                Assert.That(catalog.TryGetRoute("gt_ventoux_bedoin", out RouteTrack? again), Is.True);
                Assert.That(again, Is.SameAs(ventoux));
                Assert.That(catalog.TryGetRoute("nothing_here", out RouteTrack? missing), Is.False);
                Assert.That(missing, Is.Null);
                Assert.That(catalog.TryGetRoute(null!, out _), Is.False);
            });
        }

        [Test]
        public void RoutesAddedDirectlyComeFirstAndKeepTheirCount()
        {
            var library = new RouteLibrary();
            library.Register(Describe("shared_id", RouteCategory.City), Straight("shared_id", 200.0));
            library.Register(Describe("library_only", RouteCategory.City), Straight("library_only"));
            RouteTrack direct = Straight("shared_id", 50.0);
            var catalog = new RouteCatalog(new[] { direct });
            catalog.AddLibrary(library);

            Assert.Multiple(() =>
            {
                Assert.That(catalog.Count, Is.EqualTo(1), "Count is the routes added directly, as before");
                Assert.That(catalog.TryGetRoute("shared_id", out RouteTrack? found), Is.True);
                Assert.That(found, Is.SameAs(direct));
                Assert.That(catalog.TryGetRoute("library_only", out RouteTrack? fromLibrary), Is.True);
                Assert.That(fromLibrary!.Id, Is.EqualTo("library_only"));
            });
        }

        [Test]
        public void TheFirstLibraryWinsForAnIdInListingsAndLookups()
        {
            var first = new RouteLibrary();
            first.Register(Describe("dup", RouteCategory.City), Straight("dup", 100.0));
            var second = new RouteLibrary();
            second.Register(Describe("dup", RouteCategory.Sea), Straight("dup", 200.0));
            second.Register(Describe("other", RouteCategory.Sea), Straight("other"));
            var catalog = new RouteCatalog();
            catalog.AddLibrary(first);
            catalog.AddLibrary(second);

            Assert.Multiple(() =>
            {
                Assert.That(catalog.Descriptors.Select(d => d.Id), Is.EqualTo(new[] { "dup", "other" }));
                Assert.That(catalog.GetDescriptors(RouteCategory.City).Select(d => d.Id), Is.EqualTo(new[] { "dup" }));
                Assert.That(catalog.GetDescriptors(RouteCategory.Sea).Select(d => d.Id), Is.EqualTo(new[] { "other" }), "the shadowed descriptor is not listed");
                Assert.That(catalog.TryGetDescriptor("dup", out RouteDescriptor? descriptor), Is.True);
                Assert.That(descriptor!.Category, Is.EqualTo(RouteCategory.City));
                Assert.That(catalog.TryGetRoute("dup", out RouteTrack? route), Is.True);
                Assert.That(route!.LengthM, Is.EqualTo(100.0));
            });
        }

        [Test]
        public void LibrariesCanBeAddedOnceAndRemoved()
        {
            RouteLibrary custom = new RouteLibrary();
            custom.Register(Describe("custom_ride", RouteCategory.Custom), Straight("custom_ride"));
            var catalog = new RouteCatalog();

            catalog.AddLibrary(custom);
            catalog.AddLibrary(custom);

            Assert.Multiple(() =>
            {
                Assert.That(catalog.Libraries.Count, Is.EqualTo(1));
                Assert.That(catalog.GetDescriptors(RouteCategory.Custom).Count, Is.EqualTo(1));
                Assert.That(catalog.RemoveLibrary(custom), Is.True);
                Assert.That(catalog.RemoveLibrary(custom), Is.False);
                Assert.That(catalog.TryGetRoute("custom_ride", out _), Is.False);
                Assert.That(catalog.Descriptors, Is.Empty);
            });
        }

        [Test]
        public void LibraryRoutesAreRiddenLikeAnyOther()
        {
            var catalog = new RouteCatalog();
            catalog.AddLibrary(RouteLibrary.CreateBuiltIn());
            Assert.That(catalog.TryGetRoute("gt_finale_madrid_style", out RouteTrack? finale), Is.True);
            Assert.That(catalog.TryGetRoute("gt_alpe_dhuez", out RouteTrack? alpe), Is.True);

            RideSetup flatSetup = RideTestSupport.Setup(RideMode.FreeRide, finale!);
            flatSetup.Routes = catalog;
            var flat = new HeadlessRide(flatSetup, new SteadyPowerProfile(250.0));
            flat.Run(180.0);
            RideSetup climbSetup = RideTestSupport.Setup(RideMode.FreeRide, alpe!);
            climbSetup.Routes = catalog;
            var climb = new HeadlessRide(climbSetup, new SteadyPowerProfile(250.0));
            climb.Run(180.0);

            Assert.Multiple(() =>
            {
                Assert.That(finale!.TryGetLapSpan(out double start, out double end), Is.True, "the finale is ridden in laps");
                Assert.That(end - start, Is.EqualTo(finale.LengthM).Within(1e-6));
                Assert.That(flat.Engine.Player.DistanceM, Is.GreaterThan(1200.0), "about 36 km/h round the flat circuit");
                Assert.That(climb.Engine.Player.DistanceM, Is.InRange(200.0, 700.0), "about 10 km/h up the first ramps of Alpe d'Huez");
            });
        }
    }
}
