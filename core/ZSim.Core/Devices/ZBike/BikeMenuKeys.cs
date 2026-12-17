#nullable enable
using ZSim.Core.Protocol.Zycle;

namespace ZSim.Core.Devices.ZBike
{
    /// <summary>A menu key a handlebar button stands for: the keyboard's arrows, Enter and Escape.</summary>
    public enum MenuKey
    {
        None = 0,
        Left = 1,
        Up = 2,
        Right = 3,
        Down = 4,

        /// <summary>Enter: confirms the selection.</summary>
        Select = 5,

        /// <summary>Escape: goes back, or opens and closes the pause menu in a ride.</summary>
        Back = 6,
    }

    /// <summary>Where the app is when a button is pressed.</summary>
    public enum MenuContext
    {
        /// <summary>A menu screen, the split-screen lobby, a ride's summary or results.</summary>
        Menu = 0,

        /// <summary>A ride in progress: the buttons shift, steer and boost; only Back acts on the menu (it pauses).</summary>
        Riding = 1,

        /// <summary>A ride's pause menu.</summary>
        Paused = 2,
    }

    /// <summary>
    /// The menu keys of the bike's buttons: the Button Event functions Left, Up, Right,
    /// Down, Select and Back (0x50 to 0x55) drive the menus through the same navigation as the keyboard. Short and long
    /// presses act once each. A Virtual Button Press (an app pressing for the rider) never does.
    /// </summary>
    public static class BikeMenuKeys
    {
        /// <summary>The key a press stands for where the app is; <see cref="MenuKey.None"/> when it does nothing there.</summary>
        public static MenuKey KeyFor(in ZycleButtonEvent press, MenuContext context)
        {
            if (press.Source != ZycleButtonSource.Button)
            {
                return MenuKey.None;
            }

            MenuKey key = press.Function switch
            {
                ZycleButtonFunction.Left => MenuKey.Left,
                ZycleButtonFunction.Up => MenuKey.Up,
                ZycleButtonFunction.Right => MenuKey.Right,
                ZycleButtonFunction.Down => MenuKey.Down,
                ZycleButtonFunction.Select => MenuKey.Select,
                ZycleButtonFunction.Back => MenuKey.Back,
                _ => MenuKey.None,
            };

            // Riding, the arrows would shift and steer as the keyboard's do: the bike has its own buttons for that.
            return context == MenuContext.Riding && key != MenuKey.Back ? MenuKey.None : key;
        }
    }
}
