#nullable enable
using System;
using ZSim.Core.Gears;

namespace ZSim.Core.Devices.ZBike
{
    /// <summary>
    /// Resolves the gear reports of both channels against the bike's <see cref="GearTable"/> and keeps the reconciled
    /// <see cref="GearState"/>. Each channel raises an event when its own report changes: the
    /// instant BTP octet at once, the periodic Zycle Information indices within a tick. The periodic report is the
    /// bike's own indices, so it wins: it confirms an instant state that agrees and replaces one that does not, with a
    /// diagnostic line and an event, never anything the rider sees. Reports that arrive before the table is known are
    /// left for the next tick (both channels repeat every tick). Single-threaded, on the dispatcher thread.
    /// </summary>
    internal sealed class GearTracker
    {
        private readonly Action<string> report;
        private readonly Action<GearEvent> raise;
        private byte? lastRatioByte;
        private bool hasPeriodic;
        private int lastChainring;
        private int lastSprocket;

        public GearTracker(Action<string> report, Action<GearEvent> raise)
        {
            this.report = report;
            this.raise = raise;
        }

        /// <summary>The bike's gear table; null until known (and for a trainer without gears).</summary>
        public GearTable? Table { get; private set; }

        /// <summary>The reconciled gear; null until a report could be resolved.</summary>
        public GearState? State { get; private set; }

        /// <summary>A new connection: the table when already known (the ZBike 2.0's is fixed), else null until set.</summary>
        public void Reset(GearTable? table)
        {
            Table = table;
            State = null;
            ForgetReports();
        }

        /// <summary>
        /// The table was read or written. A ladder that differs from the one held (or <paramref name="gearReset"/>: the bike
        /// moved to its first gear) forgets the state, whose index referred to the old ladder; true in that case.
        /// </summary>
        public bool SetTable(GearTable table, bool gearReset)
        {
            bool changed = Table == null || !HaveSameLadder(Table, table);
            Table = table;
            if (changed || gearReset)
            {
                State = null;
                ForgetReports();
            }

            return changed;
        }

        /// <summary>Zycle Information in simulation mode: the engaged chainring and sprocket, 1-based.</summary>
        public void OnPeriodic(int chainring, int sprocket, TimeSpan arrival)
        {
            GearTable? table = Table;
            if (table == null)
            {
                return;
            }

            bool reportChanged = !hasPeriodic || chainring != lastChainring || sprocket != lastSprocket;
            hasPeriodic = true;
            lastChainring = chainring;
            lastSprocket = sprocket;
            GearEvent gear = GearEvent.FromIndices(chainring, sprocket, arrival, table);
            if (reportChanged && !gear.TableIndex.HasValue)
            {
                report("Zycle Information reports chainring " + chainring + ", sprocket " + sprocket + ", which the gear table (" + table + ") does not have.");
            }

            var next = new GearState(chainring, sprocket, gear.TableIndex, gear.TableRatio, GearEventSource.Periodic, arrival);
            GearState? previous = State;
            bool corrects = previous.HasValue && !previous.Value.IsSameGear(next);
            if (corrects && previous!.Value.Source == GearEventSource.Instant)
            {
                report("Instant gear report (" + previous.Value + ") disagrees with Zycle Information (" + next + "); Zycle Information wins.");
            }

            State = next;
            if (reportChanged || corrects)
            {
                raise(gear);
            }
        }

        /// <summary>BTP page 0x37: the ratio octet (ratio / 0.03, truncated by the firmware).</summary>
        public void OnInstant(byte ratioByte, TimeSpan arrival)
        {
            GearTable? table = Table;
            if (table == null || lastRatioByte == ratioByte)
            {
                return;
            }

            lastRatioByte = ratioByte;
            GearEvent gear = GearEvent.FromRatioByte(ratioByte, arrival, table);
            GearTableEntry entry = table.GetGear(gear.TableIndex!.Value);
            var next = new GearState(entry.Chainring, entry.Sprocket, entry.Index, entry.Ratio, GearEventSource.Instant, arrival);
            GearState? previous = State;
            if (!previous.HasValue || !previous.Value.IsSameGear(next))
            {
                State = next;
            }

            raise(gear);
        }

        private static bool HaveSameLadder(GearTable a, GearTable b)
        {
            if (ReferenceEquals(a, b))
            {
                return true;
            }

            if (a.Count != b.Count)
            {
                return false;
            }

            for (int k = 0; k < a.Count; k++)
            {
                GearTableEntry x = a.Gears[k];
                GearTableEntry y = b.Gears[k];
                if (x.Chainring != y.Chainring || x.Sprocket != y.Sprocket || x.Ratio.CompareTo(y.Ratio) != 0)
                {
                    return false;
                }
            }

            return true;
        }

        private void ForgetReports()
        {
            lastRatioByte = null;
            hasPeriodic = false;
        }
    }
}
