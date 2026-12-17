#nullable enable
namespace ZSim.Unity.App
{
    /// <summary>
    /// The text sizes of the menus and the ride HUD,
    /// in canvas units (1920 wide at 16:10). Every text takes one of these names; a text that was already larger than
    /// its role keeps its size (C never makes a text smaller than before), through <see cref="AtLeast"/> or one of the
    /// named larger sizes below. Nothing is drawn under <see cref="Floor"/>.
    /// </summary>
    public static class UiType
    {
        // Menus.
        /// <summary>Screen titles (Home "READY TO RIDE").</summary>
        public const float Title = 56f;
        /// <summary>Panel and card titles.</summary>
        public const float H2 = 36f;
        /// <summary>Card, row and tile titles.</summary>
        public const float H3 = 28f;
        /// <summary>List rows, descriptions, meta lines, the greeting.</summary>
        public const float Body = 22f;
        /// <summary>Buttons, tabs, field labels.</summary>
        public const float Label = 18f;
        /// <summary>Axis, legends, footnotes, tags, file paths.</summary>
        public const float Caption = 16f;

        // Ride HUD.
        /// <summary>The power figure's role size (the power figure itself stays at <see cref="Power"/>).</summary>
        public const float Hero = 80f;
        /// <summary>Gradient, gear.</summary>
        public const float Primary = 64f;
        /// <summary>Cadence, speed and the other values of the power card and the split strip.</summary>
        public const float Secondary = 32f;
        /// <summary>Rider names, gaps and W/kg in the riders lists.</summary>
        public const float List = 30f;
        /// <summary>Units, captions, hints, chips.</summary>
        public const float Notes = 22f;

        /// <summary>No text anywhere below this (checked by the UI layout tests).</summary>
        public const float Floor = 14f;

        // Texts that were already larger than their role and keep their size.
        /// <summary>The label of a solid (primary or call-to-action) button.</summary>
        public const float Action = 20f;
        /// <summary>The power figure of the ride HUD.</summary>
        public const float Power = 96f;
        /// <summary>The big screen titles of Routes and the loading screen.</summary>
        public const float Display = 72f;

        /// <summary>A role's size, or <paramref name="today"/> if the text was already larger (C never shrinks a text).</summary>
        public static float AtLeast(float role, float today)
        {
            return today > role ? today : role;
        }
    }
}
