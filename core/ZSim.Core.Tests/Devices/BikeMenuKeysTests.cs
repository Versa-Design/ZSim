#nullable enable
using NUnit.Framework;
using ZSim.Core.Devices.ZBike;
using ZSim.Core.Protocol.Zycle;

namespace ZSim.Core.Tests.Devices
{
    /// <summary>The bike's buttons as menu keys.</summary>
    [TestFixture]
    public class BikeMenuKeysTests
    {
        private static ZycleButtonEvent Press(byte function, ZycleButtonSource source = ZycleButtonSource.Button, ZycleButtonPress press = ZycleButtonPress.Short)
        {
            return new ZycleButtonEvent(1, 5, press, function, source);
        }

        [TestCase(ZycleButtonFunction.Left, MenuKey.Left)]
        [TestCase(ZycleButtonFunction.Up, MenuKey.Up)]
        [TestCase(ZycleButtonFunction.Right, MenuKey.Right)]
        [TestCase(ZycleButtonFunction.Down, MenuKey.Down)]
        [TestCase(ZycleButtonFunction.Select, MenuKey.Select)]
        [TestCase(ZycleButtonFunction.Back, MenuKey.Back)]
        [TestCase(ZycleButtonFunction.Enable, MenuKey.None)]
        [TestCase(ZycleButtonFunction.ThumbsUp, MenuKey.None)]
        [TestCase(ZycleButtonFunction.SprocketUp, MenuKey.None)]
        [TestCase(ZycleButtonFunction.SprocketDown, MenuKey.None)]
        public void EachFunctionIsItsKeyInAMenu(byte function, MenuKey expected)
        {
            Assert.Multiple(() =>
            {
                Assert.That(BikeMenuKeys.KeyFor(Press(function), MenuContext.Menu), Is.EqualTo(expected));
                Assert.That(BikeMenuKeys.KeyFor(Press(function), MenuContext.Paused), Is.EqualTo(expected), "the pause menu takes them all");
                Assert.That(BikeMenuKeys.KeyFor(Press(function, press: ZycleButtonPress.Long), MenuContext.Menu), Is.EqualTo(expected), "a long press acts once too");
            });
        }

        [TestCase(ZycleButtonFunction.Left)]
        [TestCase(ZycleButtonFunction.Up)]
        [TestCase(ZycleButtonFunction.Right)]
        [TestCase(ZycleButtonFunction.Down)]
        [TestCase(ZycleButtonFunction.Select)]
        public void RidingOnlyBackActsOnTheMenu(byte function)
        {
            Assert.Multiple(() =>
            {
                Assert.That(BikeMenuKeys.KeyFor(Press(function), MenuContext.Riding), Is.EqualTo(MenuKey.None));
                Assert.That(BikeMenuKeys.KeyFor(Press(ZycleButtonFunction.Back), MenuContext.Riding), Is.EqualTo(MenuKey.Back), "Back pauses the ride");
            });
        }

        [Test]
        public void AVirtualPressNeverActs()
        {
            Assert.That(BikeMenuKeys.KeyFor(Press(ZycleButtonFunction.Select, ZycleButtonSource.Virtual), MenuContext.Menu), Is.EqualTo(MenuKey.None));
        }
    }
}
