#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;

namespace ZSim.Core.Garage
{
    /// <summary>
    /// Every item of the garage and the colour palettes. The built-in catalogue is
    /// <see cref="BuiltIn"/>; <see cref="ItemCatalogJson"/> writes and reads the same content (testdata/garage/catalog.json).
    /// A catalogue is checked when it is made, so an id that resolves here is always usable.
    /// </summary>
    public sealed class ItemCatalog
    {
        private static readonly Lazy<ItemCatalog> BuiltInCatalog = new Lazy<ItemCatalog>(GarageContent.Create);

        private readonly List<CatalogItem> items;
        private readonly Dictionary<string, CatalogItem> byId = new Dictionary<string, CatalogItem>(StringComparer.Ordinal);
        private readonly Dictionary<ItemCategory, List<CatalogItem>> byCategory = new Dictionary<ItemCategory, List<CatalogItem>>();

        public ItemCatalog(IEnumerable<CatalogItem> items, IReadOnlyList<string> skinTones, IReadOnlyList<string> hairColours, IReadOnlyList<string> frameColours)
        {
            this.items = new List<CatalogItem>(items ?? throw new ArgumentNullException(nameof(items)));
            SkinTones = CheckPalette(skinTones, nameof(skinTones));
            HairColours = CheckPalette(hairColours, nameof(hairColours));
            FrameColours = CheckPalette(frameColours, nameof(frameColours));
            foreach (ItemCategory category in (ItemCategory[])Enum.GetValues(typeof(ItemCategory)))
            {
                byCategory[category] = new List<CatalogItem>();
            }

            foreach (CatalogItem item in this.items)
            {
                if (byId.ContainsKey(item.Id))
                {
                    throw new ArgumentException("Item id '" + item.Id + "' appears twice.", nameof(items));
                }

                foreach (string colour in item.Colours)
                {
                    CheckColour(colour, item.Id);
                }

                byId.Add(item.Id, item);
                byCategory[item.Category].Add(item);
            }

            foreach (KeyValuePair<ItemCategory, List<CatalogItem>> pair in byCategory)
            {
                if (pair.Value.Count == 0)
                {
                    throw new ArgumentException("The catalogue has no " + pair.Key + " item.", nameof(items));
                }
            }

            foreach (CatalogItem item in this.items)
            {
                CheckEffect(item);
            }
        }

        /// <summary>The garage of v1.</summary>
        public static ItemCatalog BuiltIn => BuiltInCatalog.Value;

        public IReadOnlyList<CatalogItem> Items => items;

        /// <summary>Skin tones as "#RRGGBB" (8).</summary>
        public IReadOnlyList<string> SkinTones { get; }

        /// <summary>Hair colours as "#RRGGBB" (8).</summary>
        public IReadOnlyList<string> HairColours { get; }

        /// <summary>Frame colours as "#RRGGBB" (6).</summary>
        public IReadOnlyList<string> FrameColours { get; }

        /// <summary>The item with this id, or null.</summary>
        public CatalogItem? Find(string? id)
        {
            return id != null && byId.TryGetValue(id, out CatalogItem? item) ? item : null;
        }

        /// <summary>The item with this id when it is of this category, or null.</summary>
        public CatalogItem? Find(string? id, ItemCategory category)
        {
            CatalogItem? item = Find(id);
            return item != null && item.Category == category ? item : null;
        }

        /// <summary>The items of a category in catalogue order.</summary>
        public IReadOnlyList<CatalogItem> Of(ItemCategory category)
        {
            return byCategory[category];
        }

        /// <summary>The first item of a category: what an unknown or missing id falls back to.</summary>
        public CatalogItem First(ItemCategory category)
        {
            return byCategory[category][0];
        }

        private static IReadOnlyList<string> CheckPalette(IReadOnlyList<string> palette, string name)
        {
            if (palette == null || palette.Count == 0)
            {
                throw new ArgumentException("A palette needs at least one colour.", name);
            }

            var copy = new string[palette.Count];
            for (int i = 0; i < copy.Length; i++)
            {
                CheckColour(palette[i], name);
                copy[i] = palette[i];
            }

            return copy;
        }

        private static void CheckColour(string colour, string owner)
        {
            bool valid = colour != null && colour.Length == 7 && colour[0] == '#'
                && int.TryParse(colour.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _);
            if (!valid)
            {
                throw new ArgumentException("'" + colour + "' of " + owner + " is not a #RRGGBB colour.");
            }
        }

        private void CheckEffect(CatalogItem item)
        {
            switch (item.Category)
            {
                case ItemCategory.Jersey:
                    if (item.Cut == null || (item.Pattern == null && item.Print == null) || item.Colours.Count != 3)
                    {
                        throw new ArgumentException("Jersey " + item.Id + " needs a cut, a pattern or a print, and three colours.");
                    }

                    break;
                case ItemCategory.Frame:
                    if (item.Family == null || item.Position == null || !(item.MassKg > 0.0) || item.AllowedTyres.Count == 0 || item.AllowedWheels.Count == 0)
                    {
                        throw new ArgumentException("Frame " + item.Id + " needs a family, a position, a mass, tyres and wheels.");
                    }

                    foreach (string tyre in item.AllowedTyres)
                    {
                        if (Find(tyre, ItemCategory.Tyres) == null)
                        {
                            throw new ArgumentException("Frame " + item.Id + " lists an unknown tyre '" + tyre + "'.");
                        }
                    }

                    foreach (string wheels in item.AllowedWheels)
                    {
                        if (Find(wheels, ItemCategory.Wheels) == null)
                        {
                            throw new ArgumentException("Frame " + item.Id + " lists unknown wheels '" + wheels + "'.");
                        }
                    }

                    break;
                case ItemCategory.Wheels:
                    if (item.Wheels == null || item.MassKg < 0.0)
                    {
                        throw new ArgumentException("Wheels " + item.Id + " need a wheel set and a mass that is not negative.");
                    }

                    break;
                case ItemCategory.Tyres:
                    if (item.Tyre == null || item.WidthMm <= 0)
                    {
                        throw new ArgumentException("Tyre " + item.Id + " needs a class and a width.");
                    }

                    break;
            }

            if (item.AeroHelmet && item.Category != ItemCategory.Helmet)
            {
                throw new ArgumentException(item.Id + " is not a helmet and cannot be an aero helmet.");
            }
        }
    }
}
