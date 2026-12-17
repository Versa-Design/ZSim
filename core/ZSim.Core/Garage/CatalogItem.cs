#nullable enable
using System;
using System.Collections.Generic;
using ZSim.Core.Physics;

namespace ZSim.Core.Garage
{
    /// <summary>
    /// One item of the garage: an id, its category, a localisation key for its name, what it
    /// looks like (pattern, colours, variant) and, for the items that change the ride, its effect: a frame's riding position,
    /// mass and the tyres and wheels it takes; a wheel set and its extra mass; a tyre class; an aero helmet.
    /// </summary>
    public sealed class CatalogItem
    {
        private static readonly string[] None = Array.Empty<string>();

        public CatalogItem(string id, ItemCategory category)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                throw new ArgumentException("An item needs an id.", nameof(id));
            }

            Id = id;
            Category = category;
            NameKey = "garage.item." + id;
        }

        public string Id { get; }

        public ItemCategory Category { get; }

        /// <summary>Localisation key of the item's name ("garage.item.&lt;id&gt;").</summary>
        public string NameKey { get; internal set; }

        /// <summary>Pattern mask of a jersey (plain, hoops, sash, chevron, panels, fade, pinstripe, block, yoke, collar) or of socks.</summary>
        public string? Pattern { get; internal set; }

        /// <summary>
        /// A printed jersey's kit sheet: the name of its texture in the app's resources, drawn over the base
        /// colour in place of a pattern mask. Null for every other item.
        /// </summary>
        public string? Print { get; internal set; }

        /// <summary>Colours as "#RRGGBB": a jersey's base, second and third colour; one colour for most other items.</summary>
        public IReadOnlyList<string> Colours { get; internal set; } = None;

        /// <summary>A jersey's cut.</summary>
        public JerseyCut? Cut { get; internal set; }

        /// <summary>The item's shape among its kind: a sock length (low, mid, high), a glove (none, full), a helmet or hair style.</summary>
        public string? Variant { get; internal set; }

        /// <summary>A frame's family.</summary>
        public FrameFamily? Family { get; internal set; }

        /// <summary>A frame's riding position (base CdA).</summary>
        public RidingPosition? Position { get; internal set; }

        /// <summary>A frame's mass, or the mass a wheel set adds to the standard wheels, kg.</summary>
        public double MassKg { get; internal set; }

        /// <summary>The tyres a frame takes, by id; the first is its default.</summary>
        public IReadOnlyList<string> AllowedTyres { get; internal set; } = None;

        /// <summary>The wheel sets a frame takes, by id; the first is its default.</summary>
        public IReadOnlyList<string> AllowedWheels { get; internal set; } = None;

        /// <summary>A wheel set's aero class.</summary>
        public WheelSet? Wheels { get; internal set; }

        /// <summary>A tyre's rolling-resistance class.</summary>
        public TyreClass? Tyre { get; internal set; }

        /// <summary>A tyre's width, mm.</summary>
        public int WidthMm { get; internal set; }

        /// <summary>True for a helmet that cuts drag (-2 %).</summary>
        public bool AeroHelmet { get; internal set; }

        /// <summary>True for the "none" item of an optional category (no helmet, no glasses, no cap, no gloves).</summary>
        public bool IsNone { get; internal set; }

        public override string ToString()
        {
            return Category + " " + Id;
        }
    }
}
