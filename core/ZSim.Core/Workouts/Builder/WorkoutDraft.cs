#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ZSim.Core.Workouts.Builder
{
    /// <summary>A value of a draft block the builder can step or type.</summary>
    public enum DraftField
    {
        /// <summary>The block's time (not intervals, whose time is repeats x (on + off)).</summary>
        Duration = 0,

        /// <summary>The power of a steady block, or the start of a warm-up, ramp or cool-down.</summary>
        Power = 1,

        /// <summary>The end power of a warm-up, ramp or cool-down.</summary>
        PowerEnd = 2,

        Repeat = 3,

        OnDuration = 4,

        OnPower = 5,

        OffDuration = 6,

        OffPower = 7,

        /// <summary>The cadence (the "on" cadence of intervals); 0 = no cadence target.</summary>
        Cadence = 8,

        /// <summary>The "off" cadence of intervals; 0 = none.</summary>
        OffCadence = 9,
    }

    /// <summary>
    /// One block of a <see cref="WorkoutDraft"/>: every value of every block type, as plain numbers (power as a fraction of FTP).
    /// The draft keeps its blocks private and hands out copies, so a block changes only through the draft's operations.
    /// </summary>
    public sealed class DraftBlock : IEquatable<DraftBlock>
    {
        internal DraftBlock(WorkoutBlockType type)
        {
            Type = type;
        }

        public WorkoutBlockType Type { get; }

        /// <summary>Seconds of a non-interval block.</summary>
        public double DurationS { get; internal set; }

        /// <summary>Fraction of FTP: steady power, or the start of a ramp.</summary>
        public double Power { get; internal set; }

        /// <summary>Fraction of FTP at the end of a ramp (equal to <see cref="Power"/> for a steady block).</summary>
        public double PowerEnd { get; internal set; }

        public int Repeat { get; internal set; } = 1;

        public double OnDurationS { get; internal set; }

        public double OnPower { get; internal set; }

        public double OffDurationS { get; internal set; }

        public double OffPower { get; internal set; }

        public CadenceTarget? Cadence { get; internal set; }

        public CadenceTarget? OffCadence { get; internal set; }

        public WorkoutControlMode Mode { get; internal set; }

        /// <summary>The coach message shown when the block starts; empty for none.</summary>
        public string Message { get; internal set; } = string.Empty;

        /// <summary>How long the message stays on screen, in seconds (kept from a source workout, else the default).</summary>
        public double MessageDisplayS { get; internal set; } = WorkoutTextEvent.DefaultDisplayS;

        /// <summary>
        /// The other text events of a workout the draft was made from (not at 0 s). They are written back while they still fit in the
        /// block; the builder does not edit them.
        /// </summary>
        public IReadOnlyList<WorkoutTextEvent> KeptEvents { get; internal set; } = Array.Empty<WorkoutTextEvent>();

        /// <summary>The block's time; for intervals repeats x (on + off).</summary>
        public double TotalS
        {
            get { return Type == WorkoutBlockType.IntervalsT ? Repeat * (OnDurationS + OffDurationS) : DurationS; }
        }

        public bool HasPowerTarget
        {
            get { return Type != WorkoutBlockType.FreeRide && Type != WorkoutBlockType.MaxEffort; }
        }

        public bool IsRamped
        {
            get { return Type == WorkoutBlockType.Warmup || Type == WorkoutBlockType.Ramp || Type == WorkoutBlockType.Cooldown; }
        }

        /// <summary>Whether the block has the field (a steady block has no end power, a free ride no power at all ...).</summary>
        public bool Has(DraftField field)
        {
            switch (field)
            {
                case DraftField.Duration: return Type != WorkoutBlockType.IntervalsT;
                case DraftField.Power: return Type != WorkoutBlockType.IntervalsT && HasPowerTarget;
                case DraftField.PowerEnd: return IsRamped;
                case DraftField.Repeat:
                case DraftField.OnDuration:
                case DraftField.OnPower:
                case DraftField.OffDuration:
                case DraftField.OffPower:
                case DraftField.OffCadence:
                    return Type == WorkoutBlockType.IntervalsT;
                case DraftField.Cadence: return Type != WorkoutBlockType.MaxEffort;
                default: return false;
            }
        }

        internal DraftBlock Clone()
        {
            return (DraftBlock)MemberwiseClone();
        }

        public bool Equals(DraftBlock? other)
        {
            return other != null
                && Type == other.Type && DurationS.Equals(other.DurationS) && Power.Equals(other.Power) && PowerEnd.Equals(other.PowerEnd)
                && Repeat == other.Repeat && OnDurationS.Equals(other.OnDurationS) && OnPower.Equals(other.OnPower)
                && OffDurationS.Equals(other.OffDurationS) && OffPower.Equals(other.OffPower)
                && Nullable.Equals(Cadence, other.Cadence) && Nullable.Equals(OffCadence, other.OffCadence)
                && Mode == other.Mode && string.Equals(Message, other.Message, StringComparison.Ordinal) && MessageDisplayS.Equals(other.MessageDisplayS)
                && ReferenceEquals(KeptEvents, other.KeptEvents);
        }

        public override bool Equals(object? obj)
        {
            return Equals(obj as DraftBlock);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(Type, TotalS, Power, OnPower, Mode);
        }
    }

    /// <summary>
    /// The workout the builder edits: a name and blocks, with the builder's steps and limits, insert /
    /// move / duplicate / delete, a selection, and undo. <see cref="ToWorkout"/> makes a <see cref="Workout"/> for the .zwo writer.
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item><description>Steps: time 15 s below 5 min, 30 s below 20 min, then 1 min (a step lands on that grid); power 5 % of FTP
    /// (on the 5 % grid); repeats 1; cadence 5 rpm, with "off" below the lowest (+ from off gives
    /// <see cref="CadenceFromOffRpm"/>).</description></item>
    /// <item><description>Limits for edits: power 30-200 % FTP, cadence 50-130 rpm, repeats 1-50, interval parts 10 s-30 min, blocks
    /// 10 s-6 h, at most <see cref="MaxBlocks"/> blocks and <see cref="MaxTotalS"/> in all. Values out of range are clamped, never
    /// refused. A workout opened with <see cref="FromWorkout"/> keeps its values as they are until they are edited.</description></item>
    /// <item><description>Free ride and max effort are always SIM; max effort has no cadence.</description></item>
    /// <item><description>Undo restores the name, blocks and selection of the state before each change (50 deep).
    /// <see cref="Changed"/> compares with the state last saved.</description></item>
    /// </list>
    /// </remarks>
    public sealed class WorkoutDraft
    {
        public const int MaxBlocks = 100;
        public const double MaxTotalS = 6.0 * 3600.0;
        public const double MinPower = 0.30;
        public const double MaxPower = 2.00;
        public const double PowerStep = 0.05;
        public const double WattStep = 5.0;
        public const int MinCadenceRpm = 50;
        public const int MaxCadenceRpm = 130;
        public const int CadenceStepRpm = 5;
        public const int CadenceFromOffRpm = 90;
        public const int MaxRepeat = 50;
        public const double MinPartS = 10.0;
        public const double MaxPartS = 30.0 * 60.0;
        public const double MinBlockS = 10.0;
        public const int MaxNameLength = 80;
        public const int MaxMessageLength = 140;
        public const int UndoDepth = 50;

        private List<DraftBlock> blocks = new List<DraftBlock>();
        private readonly LinkedList<State> undo = new LinkedList<State>();
        private State saved;

        private WorkoutDraft(string name)
        {
            Name = CleanName(name);
            saved = Capture();
        }

        public string Name { get; private set; }

        /// <summary>Kept from the source workout and written back (the builder does not edit it).</summary>
        public string Description { get; private set; } = string.Empty;

        public IReadOnlyList<string> Tags { get; private set; } = Array.Empty<string>();

        /// <summary>Copies of the blocks, in order.</summary>
        public IReadOnlyList<DraftBlock> Blocks
        {
            get { return blocks.Select(b => b.Clone()).ToList(); }
        }

        public int Count
        {
            get { return blocks.Count; }
        }

        /// <summary>The selected block, -1 for none.</summary>
        public int Selected { get; private set; } = -1;

        public double TotalS
        {
            get { return blocks.Sum(b => b.TotalS); }
        }

        public bool CanUndo
        {
            get { return undo.Count > 0; }
        }

        /// <summary>True when the draft differs from the state last saved (or opened).</summary>
        public bool Changed
        {
            get { return !Capture().SameAs(saved); }
        }

        /// <summary>True when <see cref="FromWorkout"/> turned targets in watts into fractions of FTP.</summary>
        public bool ConvertedFromWatts { get; private set; }

        public DraftBlock this[int index]
        {
            get { return blocks[index].Clone(); }
        }

        /// <summary>A new workout: a 10 min warm-up from 45 to 75 % and a 5 min cool-down from 65 to 40 %, the warm-up selected.</summary>
        public static WorkoutDraft CreateNew(string name)
        {
            var draft = new WorkoutDraft(name);
            draft.blocks.Add(DefaultBlock(WorkoutBlockType.Warmup));
            draft.blocks.Add(DefaultBlock(WorkoutBlockType.Cooldown));
            draft.Selected = 0;
            draft.saved = draft.Capture();
            return draft;
        }

        /// <summary>
        /// A draft of an existing workout, every value as it is. Targets in watts become fractions of <paramref name="ftpW"/>
        /// (<see cref="ConvertedFromWatts"/>). <paramref name="text"/> maps the workout's texts (name, description, tags, messages),
        /// e.g. to the app's language for a copy of a built-in workout; <paramref name="name"/> replaces the name when given.
        /// </summary>
        public static WorkoutDraft FromWorkout(Workout workout, double ftpW, Func<string, string>? text = null, string? name = null)
        {
            if (workout == null)
            {
                throw new ArgumentNullException(nameof(workout));
            }

            Func<string, string> map = text ?? (s => s);
            var draft = new WorkoutDraft(name ?? map(workout.Name))
            {
                Description = map(workout.Description),
                Tags = workout.Tags.Select(map).ToList().AsReadOnly(),
            };
            foreach (WorkoutBlock source in workout.Blocks)
            {
                var block = new DraftBlock(source.Type)
                {
                    Mode = source.Mode,
                    Cadence = source.Cadence,
                    OffCadence = source.OffCadence,
                };
                if (source.Type == WorkoutBlockType.IntervalsT)
                {
                    block.Repeat = source.Repeat;
                    block.OnDurationS = source.OnDurationS;
                    block.OffDurationS = source.OffDurationS;
                    block.OnPower = draft.Fraction(source.OnPower!.Value, ftpW);
                    block.OffPower = draft.Fraction(source.OffPower!.Value, ftpW);
                }
                else
                {
                    block.DurationS = source.DurationS;
                    if (source.HasPowerTarget)
                    {
                        block.Power = draft.Fraction(source.PowerStart!.Value, ftpW);
                        block.PowerEnd = draft.Fraction(source.PowerEnd!.Value, ftpW);
                    }
                }

                WorkoutTextEvent? first = source.TextEvents.FirstOrDefault(e => e.OffsetS <= 0.0);
                if (first != null)
                {
                    block.Message = map(first.Message);
                    block.MessageDisplayS = first.DisplayDurationS;
                }

                block.KeptEvents = source.TextEvents
                    .Where(e => !ReferenceEquals(e, first))
                    .Select(e => new WorkoutTextEvent(e.OffsetS, map(e.Message), e.DisplayDurationS))
                    .ToList()
                    .AsReadOnly();
                draft.blocks.Add(block);
            }

            draft.Selected = draft.blocks.Count > 0 ? 0 : -1;
            draft.saved = draft.Capture();
            return draft;
        }

        /// <summary>The block the palette adds for each type.</summary>
        public static DraftBlock DefaultBlock(WorkoutBlockType type)
        {
            var block = new DraftBlock(type);
            switch (type)
            {
                case WorkoutBlockType.Warmup:
                    block.DurationS = 600.0;
                    block.Power = 0.45;
                    block.PowerEnd = 0.75;
                    break;
                case WorkoutBlockType.SteadyState:
                    block.DurationS = 300.0;
                    block.Power = block.PowerEnd = 0.75;
                    break;
                case WorkoutBlockType.IntervalsT:
                    block.Repeat = 4;
                    block.OnDurationS = 180.0;
                    block.OnPower = 1.05;
                    block.OffDurationS = 120.0;
                    block.OffPower = 0.55;
                    break;
                case WorkoutBlockType.Ramp:
                    block.DurationS = 300.0;
                    block.Power = 0.60;
                    block.PowerEnd = 0.90;
                    break;
                case WorkoutBlockType.FreeRide:
                    block.DurationS = 600.0;
                    block.Mode = WorkoutControlMode.Sim;
                    break;
                case WorkoutBlockType.MaxEffort:
                    block.DurationS = 30.0;
                    block.Mode = WorkoutControlMode.Sim;
                    break;
                case WorkoutBlockType.Cooldown:
                    block.DurationS = 300.0;
                    block.Power = 0.65;
                    block.PowerEnd = 0.40;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown block type.");
            }

            return block;
        }

        /// <summary>The time step at a value: 15 s below 5 min, 30 s below 20 min, then 1 min.</summary>
        public static double DurationStep(double seconds)
        {
            return seconds < 300.0 ? 15.0 : seconds < 1200.0 ? 30.0 : 60.0;
        }

        // ---- operations -------------------------------------------------------------------------------------------------

        public void Select(int index)
        {
            Selected = index >= 0 && index < blocks.Count ? index : -1;
        }

        public void SetName(string name)
        {
            string clean = CleanName(name);
            if (!string.Equals(clean, Name, StringComparison.Ordinal))
            {
                Remember();
                Name = clean;
            }
        }

        /// <summary>Adds a block of the type after the selected one (at the end when nothing is selected) and selects it; false when full.</summary>
        public bool Add(WorkoutBlockType type)
        {
            return Insert(type, Selected >= 0 ? Selected + 1 : blocks.Count);
        }

        /// <summary>Inserts a block of the type at <paramref name="index"/> (clamped to 0..Count) and selects it; false when full.</summary>
        public bool Insert(WorkoutBlockType type, int index)
        {
            DraftBlock block = DefaultBlock(type);
            if (blocks.Count >= MaxBlocks || TotalS + MinBlockS > MaxTotalS)
            {
                return false;
            }

            Remember();
            FitTotal(block, TotalS);
            int at = Math.Max(0, Math.Min(index, blocks.Count));
            blocks.Insert(at, block);
            Selected = at;
            return true;
        }

        /// <summary>Removes a block; the selection moves to its neighbour.</summary>
        public void Remove(int index)
        {
            Check(index);
            Remember();
            blocks.RemoveAt(index);
            Selected = blocks.Count == 0 ? -1 : Math.Min(index, blocks.Count - 1);
        }

        /// <summary>Puts a copy of a block right after it and selects the copy; false when full.</summary>
        public bool Duplicate(int index)
        {
            Check(index);
            DraftBlock copy = blocks[index].Clone();
            if (blocks.Count >= MaxBlocks || TotalS + copy.TotalS > MaxTotalS)
            {
                return false;
            }

            Remember();
            blocks.Insert(index + 1, copy);
            Selected = index + 1;
            return true;
        }

        /// <summary>Moves a block so it ends up at <paramref name="to"/> (clamped) and keeps it selected; false when it does not move.</summary>
        public bool Move(int from, int to)
        {
            Check(from);
            int target = Math.Max(0, Math.Min(to, blocks.Count - 1));
            if (target == from)
            {
                return false;
            }

            Remember();
            DraftBlock block = blocks[from];
            blocks.RemoveAt(from);
            blocks.Insert(target, block);
            Selected = target;
            return true;
        }

        /// <summary>One step of a field up (+1) or down (-1), on the builder's grid and inside the limits.</summary>
        public void Step(int index, DraftField field, int direction)
        {
            Check(index);
            DraftBlock block = blocks[index];
            if (!block.Has(field) || direction == 0)
            {
                return;
            }

            bool up = direction > 0;
            switch (field)
            {
                case DraftField.Duration:
                case DraftField.OnDuration:
                case DraftField.OffDuration:
                    Set(index, field, StepDuration(Get(block, field), up));
                    break;
                case DraftField.Repeat:
                    Set(index, field, block.Repeat + (up ? 1 : -1));
                    break;
                case DraftField.Cadence:
                case DraftField.OffCadence:
                    Set(index, field, StepCadence(field == DraftField.Cadence ? block.Cadence : block.OffCadence, up));
                    break;
                default:
                    Set(index, field, StepPower(Get(block, field), up));
                    break;
            }
        }

        /// <summary>
        /// Sets a field to a typed value, clamped to its limits: seconds for times, a fraction of FTP for power (1.05 is 105 %), a count
        /// for repeats, rpm for cadence (0 = no cadence target). A time is clamped so the workout stays within 6 h.
        /// </summary>
        public void Set(int index, DraftField field, double value)
        {
            Check(index);
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                return;
            }

            DraftBlock block = blocks[index].Clone();
            if (!block.Has(field))
            {
                return;
            }

            double others = TotalS - blocks[index].TotalS;
            switch (field)
            {
                case DraftField.Duration:
                    block.DurationS = Math.Round(Clamp(value, MinBlockS, MaxTotalS - others));
                    break;
                case DraftField.Power:
                    block.Power = ClampPower(value);
                    if (!block.IsRamped)
                    {
                        block.PowerEnd = block.Power;
                    }

                    break;
                case DraftField.PowerEnd:
                    block.PowerEnd = ClampPower(value);
                    break;
                case DraftField.Repeat:
                    block.Repeat = (int)Clamp(Math.Round(value), 1, MaxRepeat);
                    break;
                case DraftField.OnDuration:
                    block.OnDurationS = Math.Round(Clamp(value, MinPartS, MaxPartS));
                    break;
                case DraftField.OffDuration:
                    block.OffDurationS = Math.Round(Clamp(value, MinPartS, MaxPartS));
                    break;
                case DraftField.OnPower:
                    block.OnPower = ClampPower(value);
                    break;
                case DraftField.OffPower:
                    block.OffPower = ClampPower(value);
                    break;
                case DraftField.Cadence:
                    block.Cadence = ToCadence(value);
                    break;
                case DraftField.OffCadence:
                    block.OffCadence = ToCadence(value);
                    break;
            }

            if (block.Type == WorkoutBlockType.IntervalsT)
            {
                FitTotal(block, others);
            }

            if (!block.Equals(blocks[index]))
            {
                Remember();
                blocks[index] = block;
            }
        }

        /// <summary>Whether a field is a power target (it can then be shown and set in watts as well as in % of FTP).</summary>
        public static bool IsPower(DraftField field)
        {
            return field == DraftField.Power || field == DraftField.PowerEnd || field == DraftField.OnPower || field == DraftField.OffPower;
        }

        /// <summary>
        /// Sets a power field in watts at the rider's FTP: the draft keeps the fraction (watts / FTP), so the two views always agree
        /// and the workout follows the rider's FTP later. Clamped like <see cref="Set"/> (30-200 % of FTP).
        /// </summary>
        public void SetWatts(int index, DraftField field, double watts, double ftpW)
        {
            if (!IsPower(field))
            {
                throw new ArgumentException("Only a power field has watts.", nameof(field));
            }

            if (!(ftpW > 0.0))
            {
                throw new ArgumentOutOfRangeException(nameof(ftpW), "The FTP must be positive.");
            }

            Set(index, field, watts / ftpW);
        }

        /// <summary>One step of a power field in watts: the next multiple of <see cref="WattStep"/> up or down at the rider's FTP.</summary>
        public void StepWatts(int index, DraftField field, int direction, double ftpW)
        {
            Check(index);
            if (!IsPower(field) || !(ftpW > 0.0) || direction == 0 || !blocks[index].Has(field))
            {
                return;
            }

            double watts = Get(blocks[index], field) * ftpW;
            double grid = watts / WattStep;
            // The fraction is kept to 4 decimals, a few hundredths of a watt off the grid: a step lands on the next multiple beyond that.
            double next = direction > 0 ? Math.Floor(grid + 0.01) + 1.0 : Math.Ceiling(grid - 0.01) - 1.0;
            SetWatts(index, field, next * WattStep, ftpW);
        }

        /// <summary>ERG or SIM for a block; free ride and max effort stay SIM.</summary>
        public void SetMode(int index, WorkoutControlMode mode)
        {
            Check(index);
            DraftBlock block = blocks[index];
            if (!block.HasPowerTarget || block.Mode == mode)
            {
                return;
            }

            Remember();
            DraftBlock changed = block.Clone();
            changed.Mode = mode;
            blocks[index] = changed;
        }

        /// <summary>The coach message at the start of a block (trimmed, at most 140 characters; empty for none).</summary>
        public void SetMessage(int index, string message)
        {
            Check(index);
            string clean = (message ?? string.Empty).Trim();
            if (clean.Length > MaxMessageLength)
            {
                clean = clean.Substring(0, MaxMessageLength).TrimEnd();
            }

            if (string.Equals(clean, blocks[index].Message, StringComparison.Ordinal))
            {
                return;
            }

            Remember();
            DraftBlock changed = blocks[index].Clone();
            changed.Message = clean;
            blocks[index] = changed;
        }

        /// <summary>Goes back to the state before the last change; false when there is nothing to undo.</summary>
        public bool Undo()
        {
            if (undo.Count == 0)
            {
                return false;
            }

            State state = undo.Last!.Value;
            undo.RemoveLast();
            Restore(state);
            return true;
        }

        /// <summary>Marks the current state as saved (<see cref="Changed"/> becomes false).</summary>
        public void MarkSaved()
        {
            saved = Capture();
        }

        /// <summary>The workout to save or ride; throws <see cref="InvalidOperationException"/> when the draft has no block.</summary>
        public Workout ToWorkout(string id, string author = "")
        {
            if (blocks.Count == 0)
            {
                throw new InvalidOperationException("A workout needs at least one block.");
            }

            return new Workout(id, Name, blocks.Select(ToBlock), author, Description, "bike", Tags);
        }

        // ---- helpers ----------------------------------------------------------------------------------------------------

        private static WorkoutBlock ToBlock(DraftBlock b)
        {
            var events = new List<WorkoutTextEvent>();
            if (b.Message.Length > 0)
            {
                events.Add(new WorkoutTextEvent(0.0, b.Message, b.MessageDisplayS));
            }

            events.AddRange(b.KeptEvents.Where(e => e.OffsetS <= b.TotalS));
            switch (b.Type)
            {
                case WorkoutBlockType.Warmup:
                    return WorkoutBlock.Warmup(b.DurationS, PowerTarget.Fraction(b.Power), PowerTarget.Fraction(b.PowerEnd), b.Cadence, events, b.Mode);
                case WorkoutBlockType.Cooldown:
                    return WorkoutBlock.Cooldown(b.DurationS, PowerTarget.Fraction(b.Power), PowerTarget.Fraction(b.PowerEnd), b.Cadence, events, b.Mode);
                case WorkoutBlockType.Ramp:
                    return WorkoutBlock.Ramp(b.DurationS, PowerTarget.Fraction(b.Power), PowerTarget.Fraction(b.PowerEnd), b.Cadence, events, b.Mode);
                case WorkoutBlockType.SteadyState:
                    return WorkoutBlock.SteadyState(b.DurationS, PowerTarget.Fraction(b.Power), b.Cadence, events, b.Mode);
                case WorkoutBlockType.IntervalsT:
                    return WorkoutBlock.IntervalsT(b.Repeat, b.OnDurationS, PowerTarget.Fraction(b.OnPower), b.OffDurationS, PowerTarget.Fraction(b.OffPower), b.Cadence, b.OffCadence, events, b.Mode);
                case WorkoutBlockType.FreeRide:
                    return WorkoutBlock.FreeRide(b.DurationS, b.Cadence, events);
                default:
                    return WorkoutBlock.MaxEffort(b.DurationS, events);
            }
        }

        private double Fraction(PowerTarget target, double ftpW)
        {
            if (target.IsAbsolute)
            {
                ConvertedFromWatts = true;
            }

            return target.ToFraction(ftpW);
        }

        /// <summary>Shortens a block (repeats first for intervals) so the workout stays within <see cref="MaxTotalS"/>.</summary>
        private static void FitTotal(DraftBlock block, double others)
        {
            double room = MaxTotalS - others;
            if (block.Type == WorkoutBlockType.IntervalsT)
            {
                while (block.Repeat > 1 && block.TotalS > room)
                {
                    block.Repeat--;
                }

                if (block.TotalS > room)
                {
                    block.OffDurationS = Math.Max(MinPartS, Math.Floor(room - block.OnDurationS));
                    block.OnDurationS = Math.Max(MinPartS, Math.Min(block.OnDurationS, Math.Floor(room - block.OffDurationS)));
                }
            }
            else if (block.DurationS > room)
            {
                block.DurationS = Math.Max(MinBlockS, Math.Floor(room));
            }
        }

        private static double Get(DraftBlock block, DraftField field)
        {
            switch (field)
            {
                case DraftField.Duration: return block.DurationS;
                case DraftField.OnDuration: return block.OnDurationS;
                case DraftField.OffDuration: return block.OffDurationS;
                case DraftField.Power: return block.Power;
                case DraftField.PowerEnd: return block.PowerEnd;
                case DraftField.OnPower: return block.OnPower;
                case DraftField.OffPower: return block.OffPower;
                default: return 0.0;
            }
        }

        private static double StepDuration(double seconds, bool up)
        {
            if (up)
            {
                double step = DurationStep(seconds);
                return (Math.Floor(seconds / step + 1e-9) + 1.0) * step;
            }

            double below = DurationStep(seconds - 1e-6);
            return (Math.Ceiling(seconds / below - 1e-9) - 1.0) * below;
        }

        private static double StepPower(double fraction, bool up)
        {
            double grid = fraction / PowerStep;
            double next = up ? Math.Floor(grid + 1e-9) + 1.0 : Math.Ceiling(grid - 1e-9) - 1.0;
            return Math.Round(next * PowerStep, 4);
        }

        private static double StepCadence(CadenceTarget? cadence, bool up)
        {
            if (!cadence.HasValue)
            {
                return up ? CadenceFromOffRpm : 0.0;
            }

            double rpm = cadence.Value.MidRpm;
            double next = up ? (Math.Floor(rpm / CadenceStepRpm + 1e-9) + 1) * CadenceStepRpm : (Math.Ceiling(rpm / CadenceStepRpm - 1e-9) - 1) * CadenceStepRpm;
            if (!up && next < MinCadenceRpm)
            {
                return 0.0;
            }

            return next;
        }

        private static CadenceTarget? ToCadence(double rpm)
        {
            if (rpm <= 0.0)
            {
                return null;
            }

            return CadenceTarget.Exact((int)Clamp(Math.Round(rpm), MinCadenceRpm, MaxCadenceRpm));
        }

        private static double ClampPower(double fraction)
        {
            return Math.Round(Clamp(fraction, MinPower, MaxPower), 4);
        }

        private static double Clamp(double value, double low, double high)
        {
            return value < low ? low : value > high ? high : value;
        }

        private static string CleanName(string name)
        {
            string clean = (name ?? string.Empty).Trim();
            if (clean.Length > MaxNameLength)
            {
                clean = clean.Substring(0, MaxNameLength).TrimEnd();
            }

            return clean.Length > 0 ? clean : "My workout";
        }

        private void Check(int index)
        {
            if (index < 0 || index >= blocks.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(index), index, "No block " + index + " in a workout of " + blocks.Count + ".");
            }
        }

        private void Remember()
        {
            undo.AddLast(Capture());
            if (undo.Count > UndoDepth)
            {
                undo.RemoveFirst();
            }
        }

        private State Capture()
        {
            return new State(Name, blocks.Select(b => b.Clone()).ToList(), Selected);
        }

        private void Restore(State state)
        {
            Name = state.Name;
            blocks = state.Blocks.Select(b => b.Clone()).ToList();
            Selected = state.Selected;
        }

        private sealed class State
        {
            public State(string name, List<DraftBlock> blocks, int selected)
            {
                Name = name;
                Blocks = blocks;
                Selected = selected;
            }

            public string Name { get; }

            public List<DraftBlock> Blocks { get; }

            public int Selected { get; }

            /// <summary>The same workout (the selection does not count).</summary>
            public bool SameAs(State other)
            {
                return string.Equals(Name, other.Name, StringComparison.Ordinal) && Blocks.SequenceEqual(other.Blocks);
            }
        }
    }

    /// <summary>The builder's numbers as text: what a field shows, and what the rider may type into it.</summary>
    public static class DraftText
    {
        /// <summary>
        /// The value of a field for display: times as m:ss or h:mm:ss, power as a whole percent of FTP, repeats as a count, cadence in
        /// rpm; null for a cadence that is off (the app shows its own word).
        /// </summary>
        public static string? Format(DraftBlock block, DraftField field)
        {
            if (block == null)
            {
                throw new ArgumentNullException(nameof(block));
            }

            switch (field)
            {
                case DraftField.Duration: return Clock(block.DurationS);
                case DraftField.OnDuration: return Clock(block.OnDurationS);
                case DraftField.OffDuration: return Clock(block.OffDurationS);
                case DraftField.Repeat: return block.Repeat.ToString(CultureInfo.InvariantCulture);
                case DraftField.Power: return Percent(block.Power);
                case DraftField.PowerEnd: return Percent(block.PowerEnd);
                case DraftField.OnPower: return Percent(block.OnPower);
                case DraftField.OffPower: return Percent(block.OffPower);
                case DraftField.Cadence: return Rpm(block.Cadence);
                case DraftField.OffCadence: return Rpm(block.OffCadence);
                default: return null;
            }
        }

        /// <summary>A power field in whole watts at the rider's FTP; null for a field that is not a power target.</summary>
        public static string? FormatWatts(DraftBlock block, DraftField field, double ftpW)
        {
            if (block == null)
            {
                throw new ArgumentNullException(nameof(block));
            }

            double fraction;
            switch (field)
            {
                case DraftField.Power: fraction = block.Power; break;
                case DraftField.PowerEnd: fraction = block.PowerEnd; break;
                case DraftField.OnPower: fraction = block.OnPower; break;
                case DraftField.OffPower: fraction = block.OffPower; break;
                default: return null;
            }

            return Math.Round(fraction * ftpW).ToString("0", CultureInfo.InvariantCulture);
        }

        /// <summary>Reads watts typed into a power field ("230" or "230 W"); false unless it is a number above 0.</summary>
        public static bool TryParseWatts(string text, out double watts)
        {
            string t = (text ?? string.Empty).Trim().ToLowerInvariant().Replace("w", string.Empty).Trim();
            return TryNumber(t, out watts) && watts > 0.0;
        }

        /// <summary>m:ss under an hour, h:mm:ss from an hour.</summary>
        public static string Clock(double seconds)
        {
            int total = (int)Math.Round(Math.Max(0.0, seconds));
            int h = total / 3600;
            int m = total / 60 % 60;
            int s = total % 60;
            return h > 0
                ? h + ":" + m.ToString("00", CultureInfo.InvariantCulture) + ":" + s.ToString("00", CultureInfo.InvariantCulture)
                : m + ":" + s.ToString("00", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Reads what the rider typed into a field, as the value <see cref="WorkoutDraft.Set"/> takes. Times: m:ss, h:mm:ss, or a plain
        /// number of minutes ("5", "4.5" or "4,5"). Power: a percent of FTP ("95" or "95 %"). Repeats: a count. Cadence: rpm, with 0, an
        /// empty text or a word ("off", "no") meaning no cadence. False when the text cannot be read.
        /// </summary>
        public static bool TryParse(DraftField field, string text, out double value)
        {
            value = 0.0;
            string t = (text ?? string.Empty).Trim().ToLowerInvariant().Replace("%", string.Empty).Replace("rpm", string.Empty).Trim();
            switch (field)
            {
                case DraftField.Duration:
                case DraftField.OnDuration:
                case DraftField.OffDuration:
                    return TryParseTime(t, out value);
                case DraftField.Cadence:
                case DraftField.OffCadence:
                    if (t.Length == 0 || t.All(char.IsLetter))
                    {
                        value = 0.0;
                        return true;
                    }

                    return TryNumber(t, out value) && value >= 0.0;
                case DraftField.Repeat:
                    return TryNumber(t, out value) && value >= 1.0;
                default:
                    if (!TryNumber(t, out double percent) || percent <= 0.0)
                    {
                        return false;
                    }

                    value = percent / 100.0;
                    return true;
            }
        }

        private static bool TryParseTime(string t, out double seconds)
        {
            seconds = 0.0;
            if (t.Length == 0)
            {
                return false;
            }

            if (t.IndexOf(':') < 0)
            {
                if (!TryNumber(t, out double minutes) || minutes <= 0.0)
                {
                    return false;
                }

                seconds = Math.Round(minutes * 60.0);
                return true;
            }

            string[] parts = t.Split(':');
            if (parts.Length > 3)
            {
                return false;
            }

            double total = 0.0;
            for (int i = 0; i < parts.Length; i++)
            {
                if (!int.TryParse(parts[i].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int part) || (i > 0 && part >= 60))
                {
                    return false;
                }

                total = total * 60.0 + part;
            }

            seconds = total;
            return total > 0.0;
        }

        private static bool TryNumber(string t, out double value)
        {
            return double.TryParse(t.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static string Percent(double fraction)
        {
            return Math.Round(fraction * 100.0).ToString("0", CultureInfo.InvariantCulture);
        }

        private static string? Rpm(CadenceTarget? cadence)
        {
            if (!cadence.HasValue)
            {
                return null;
            }

            CadenceTarget c = cadence.Value;
            return c.IsRange
                ? c.LowRpm.ToString(CultureInfo.InvariantCulture) + "-" + c.HighRpm.ToString(CultureInfo.InvariantCulture)
                : c.LowRpm.ToString(CultureInfo.InvariantCulture);
        }
    }
}
