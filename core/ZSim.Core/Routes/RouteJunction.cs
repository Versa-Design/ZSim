#nullable enable
using System;
using System.Collections.Generic;

namespace ZSim.Core.Routes
{
    /// <summary>The arrow shown for a way out of a junction (route format section 4).</summary>
    public enum RouteTurn
    {
        /// <summary>No arrow given; the presentation works it out from the roads.</summary>
        None = 0,

        Straight = 1,

        Left = 2,

        Right = 3,
    }

    /// <summary>
    /// One way out of a junction: the route the rider joins, the lane of that route where they are placed, where on it they join
    /// (<see cref="ToS"/>, so a loop can be joined in the middle) and, for the prompt, an arrow and a label. In a world network
    /// the rider gets there through <see cref="TurnIn"/>, a short track that rounds the turn.
    /// </summary>
    public sealed class RouteBranch
    {
        public RouteBranch(string route, int lane, double toS = 0.0, RouteTurn turn = RouteTurn.None, string? label = null, RouteTrack? turnIn = null, double turnInToS = 0.0)
        {
            Route = route ?? throw new ArgumentNullException(nameof(route));
            Lane = lane;
            ToS = toS;
            Turn = turn;
            Label = label;
            TurnIn = turnIn;
            TurnInToS = turnInToS;
        }

        /// <summary>Id of the target route.</summary>
        public string Route { get; }

        /// <summary>Lane index on the target route, counted from the left in the direction of travel (0 is the leftmost lane).</summary>
        public int Lane { get; }

        /// <summary>Distance along the target route where the rider joins it, in metres from its first sample (default 0).</summary>
        public double ToS { get; }

        /// <summary>The arrow for the prompt.</summary>
        public RouteTurn Turn { get; }

        /// <summary>The name shown for this way out (a road or a place), or null.</summary>
        public string? Label { get; }

        /// <summary>
        /// The turn-in track the rider takes first, or null to join <see cref="Route"/> directly: the last stretch of the road
        /// they are on, the rounded turn, then the first metres of <see cref="Route"/>'s road, which hands them on to
        /// <see cref="Route"/> where the two are the same line (a single-way junction). Not part of the route format.
        /// </summary>
        public RouteTrack? TurnIn { get; }

        /// <summary>Where on <see cref="TurnIn"/> the rider joins it, in metres from its first sample (the junction's <see cref="RouteJunction.SwitchS"/>).</summary>
        public double TurnInToS { get; }
    }

    public static class RouteTurnIds
    {
        public static string? ToId(RouteTurn turn)
        {
            switch (turn)
            {
                case RouteTurn.Straight:
                    return "straight";
                case RouteTurn.Left:
                    return "left";
                case RouteTurn.Right:
                    return "right";
                default:
                    return null;
            }
        }

        public static bool TryParse(string? id, out RouteTurn turn)
        {
            switch (id == null ? string.Empty : id.Trim().ToLowerInvariant())
            {
                case "straight":
                    turn = RouteTurn.Straight;
                    return true;
                case "left":
                    turn = RouteTurn.Left;
                    return true;
                case "right":
                    turn = RouteTurn.Right;
                    return true;
                default:
                    turn = RouteTurn.None;
                    return false;
            }
        }
    }

    /// <summary>The outcome of <see cref="RouteJunction.Resolve"/>: stay on the current route or join a branch.</summary>
    public readonly struct JunctionResolution
    {
        internal JunctionResolution(bool continues, string? routeId, int lane, bool usedDefault, double toS = 0.0, RouteTrack? turnIn = null, double turnInToS = 0.0)
        {
            Continues = continues;
            RouteId = routeId;
            Lane = lane;
            UsedDefault = usedDefault;
            ToS = toS;
            TurnIn = turnIn;
            TurnInToS = turnInToS;
        }

        /// <summary>True when the rider stays on the current route; <see cref="RouteId"/> is then null.</summary>
        public bool Continues { get; }

        /// <summary>Id of the route to join, or null when <see cref="Continues"/>.</summary>
        public string? RouteId { get; }

        /// <summary>Lane on the target route (0 when continuing).</summary>
        public int Lane { get; }

        /// <summary>True when the rider made no valid choice and the junction's default was applied.</summary>
        public bool UsedDefault { get; }

        /// <summary>Where the rider joins the target route (<see cref="RouteBranch.ToS"/>; 0 when continuing).</summary>
        public double ToS { get; }

        /// <summary>The branch's <see cref="RouteBranch.TurnIn"/>, ridden before <see cref="RouteId"/>, or null.</summary>
        public RouteTrack? TurnIn { get; }

        /// <summary>Where the rider joins <see cref="TurnIn"/> (<see cref="RouteBranch.TurnInToS"/>).</summary>
        public double TurnInToS { get; }
    }

    /// <summary>
    /// A fork in the road at route distance <see cref="S"/>. The ride prompts the rider
    /// <see cref="PromptDistanceM"/> ahead and applies <see cref="Default"/> when no choice has been made by
    /// the junction (free ride); the choice is settled at <see cref="SwitchS"/>, where a branch's turn
    /// starts, at the junction itself otherwise.
    /// </summary>
    public sealed class RouteJunction
    {
        /// <summary>The default id that means "stay on the current route".</summary>
        public const string ContinueId = "continue";

        /// <summary>Distance before the junction at which the rider is prompted to choose, in metres.</summary>
        public const double PromptDistanceM = 150.0;

        public RouteJunction(
            double s,
            IEnumerable<RouteBranch> branches,
            string defaultChoice = ContinueId,
            RouteTurn continueTurn = RouteTurn.None,
            string? continueLabel = null,
            double switchS = double.NaN,
            bool singleWay = false)
        {
            if (branches == null)
            {
                throw new ArgumentNullException(nameof(branches));
            }

            S = s;
            Branches = new List<RouteBranch>(branches).AsReadOnly();
            Default = defaultChoice ?? throw new ArgumentNullException(nameof(defaultChoice));
            ContinueTurn = continueTurn;
            ContinueLabel = continueLabel;
            SwitchS = double.IsNaN(switchS) ? s : switchS;
            IsSingleWay = singleWay;
        }

        /// <summary>Route distance of the junction in metres.</summary>
        public double S { get; }

        public IReadOnlyList<RouteBranch> Branches { get; }

        /// <summary>Either <see cref="ContinueId"/> or the route id of one of the branches.</summary>
        public string Default { get; }

        /// <summary>The arrow for staying on the route (the prompt's own-way tile); <see cref="RouteTurn.None"/> when not given.</summary>
        public RouteTurn ContinueTurn { get; }

        /// <summary>Where staying on the route leads (a place), or null when not given.</summary>
        public string? ContinueLabel { get; }

        /// <summary>
        /// Route distance where the junction is settled and a branch is taken: up to a few tens of metres before <see cref="S"/>
        /// where a branch's turn-in track leaves the road, <see cref="S"/> otherwise. Not part of the route format.
        /// </summary>
        public double SwitchS { get; }

        /// <summary>
        /// True at the end of a turn-in track: one way on, no prompt and no choice, handing the rider to the road the turn led
        /// onto. Not part of the route format.
        /// </summary>
        public bool IsSingleWay { get; }

        /// <summary>
        /// Resolves the rider's choice. <paramref name="choice"/> is <see cref="ContinueId"/> or the route id of a
        /// branch; null, empty or unknown choices fall back to <see cref="Default"/> (and to staying on the route
        /// when the default is itself unusable), so a missed prompt never strands the rider.
        /// </summary>
        public JunctionResolution Resolve(string? choice)
        {
            if (!IsSingleWay && !string.IsNullOrWhiteSpace(choice) && TryMatch(choice!, false, out JunctionResolution chosen))
            {
                return chosen;
            }

            if (TryMatch(Default, true, out JunctionResolution fallback))
            {
                return fallback;
            }

            return new JunctionResolution(true, null, 0, true);
        }

        private bool TryMatch(string id, bool usedDefault, out JunctionResolution result)
        {
            string trimmed = id.Trim();
            if (string.Equals(trimmed, ContinueId, StringComparison.OrdinalIgnoreCase))
            {
                result = new JunctionResolution(true, null, 0, usedDefault);
                return true;
            }

            for (int i = 0; i < Branches.Count; i++)
            {
                RouteBranch branch = Branches[i];
                if (string.Equals(branch.Route, trimmed, StringComparison.Ordinal))
                {
                    result = new JunctionResolution(false, branch.Route, branch.Lane, usedDefault, branch.ToS, branch.TurnIn, branch.TurnInToS);
                    return true;
                }
            }

            result = default;
            return false;
        }
    }
}
