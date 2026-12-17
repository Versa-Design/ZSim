#nullable enable
using System.Collections.Generic;
using ZSim.Core.Session;

namespace ZSim.Core.Npc
{
    /// <summary>
    /// Fictional rider names by country and fictional team kits for generated NPCs. Names are common given names
    /// with a surname initial ("Carmen V."); they are not meant to designate real people.
    /// </summary>
    public static class NpcNames
    {
        private static readonly Nationality[] Nationalities =
        {
            new Nationality("ES", new[] { "Pablo", "Lucia", "Javier", "Marta", "Sergio", "Elena", "Diego", "Nuria", "Raul", "Irene" }),
            new Nationality("IT", new[] { "Riccardo", "Giulia", "Luca", "Chiara", "Davide", "Sara", "Andrea", "Silvia", "Paolo", "Marta" }),
            new Nationality("FR", new[] { "Bastien", "Camille", "Thomas", "Lea", "Antoine", "Manon", "Hugo", "Chloe", "Romain", "Ines" }),
            new Nationality("BE", new[] { "Stijn", "Marieke", "Pieter", "Eline", "Jens", "Fien", "Arne", "Lien", "Bram", "Noor" }),
            new Nationality("NL", new[] { "Daan", "Sanne", "Bas", "Esmee", "Joris", "Lisa", "Ruben", "Anouk", "Thijs", "Iris" }),
            new Nationality("DE", new[] { "Moritz", "Lena", "Felix", "Anna", "Tobias", "Laura", "Niklas", "Mia", "Lukas", "Hanna" }),
            new Nationality("GB", new[] { "Oliver", "Emily", "Harry", "Grace", "Jack", "Sophie", "George", "Ella", "Callum", "Isla" }),
            new Nationality("US", new[] { "Tyler", "Megan", "Kyle", "Ashley", "Brandon", "Kayla", "Logan", "Paige", "Mason", "Brooke" }),
            new Nationality("CO", new[] { "Andres", "Valentina", "Camilo", "Daniela", "Santiago", "Paula", "Felipe", "Laura", "Mateo", "Juliana" }),
            new Nationality("DK", new[] { "Anders", "Freja", "Rasmus", "Ida", "Emil", "Signe", "Frederik", "Maja", "Soren", "Clara" }),
            new Nationality("NO", new[] { "Henrik", "Ingrid", "Sindre", "Thea", "Eirik", "Nora", "Halvor", "Sigrid", "Ola", "Ane" }),
            new Nationality("PT", new[] { "Tiago", "Beatriz", "Rui", "Mariana", "Joao", "Ines", "Nuno", "Carolina", "Pedro", "Rita" }),
            new Nationality("AU", new[] { "Hamish", "Chloe", "Mitchell", "Jess", "Riley", "Tahlia", "Jayden", "Mia", "Cooper", "Zoe" }),
            new Nationality("CH", new[] { "Silvan", "Nina", "Reto", "Lara", "Yannick", "Selina", "Dario", "Jana", "Gian", "Alina" }),
        };

        private static readonly string[] KitList =
        {
            "zycle_red", "zycle_white", "azahar_orange", "albufera_teal", "calderona_green", "alta_blue",
            "pirineo_white", "costa_yellow", "velodromo_black", "levante_purple", "meseta_ochre", "polder_teal",
            "atlantico_green", "sierra_grey",
        };

        private const string Initials = "ABCDEFGHIJKLMNOPRSTVZ";

        /// <summary>The country codes names are drawn from.</summary>
        public static IReadOnlyList<string> Countries
        {
            get
            {
                var codes = new string[Nationalities.Length];
                for (int i = 0; i < codes.Length; i++)
                {
                    codes[i] = Nationalities[i].Country;
                }

                return codes;
            }
        }

        /// <summary>The kits generated riders wear.</summary>
        public static IReadOnlyList<string> Kits
        {
            get { return KitList; }
        }

        /// <summary>Draws a country and a name of that country; three draws.</summary>
        public static void Draw(IRandomSource random, out string country, out string name)
        {
            Nationality nationality = Nationalities[random.NextInt(0, Nationalities.Length)];
            string given = nationality.GivenNames[random.NextInt(0, nationality.GivenNames.Length)];
            char initial = Initials[random.NextInt(0, Initials.Length)];
            country = nationality.Country;
            name = given + " " + initial + ".";
        }

        /// <summary>Draws a kit; one draw.</summary>
        public static string DrawKit(IRandomSource random)
        {
            return KitList[random.NextInt(0, KitList.Length)];
        }

        private sealed class Nationality
        {
            public Nationality(string country, string[] givenNames)
            {
                Country = country;
                GivenNames = givenNames;
            }

            public string Country { get; }

            public string[] GivenNames { get; }
        }
    }
}
