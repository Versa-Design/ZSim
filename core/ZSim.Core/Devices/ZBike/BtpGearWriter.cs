#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ZSim.Core.Devices.Ble;
using ZSim.Core.Gears;
using ZSim.Core.Protocol.Btp;

namespace ZSim.Core.Devices.ZBike
{
    /// <summary>
    /// The interim gear and rider-mass write: BTP page 0x37, write without response on f03ee002-...,
    /// carrying the rider mass, the bike mass and a ratio octet that the firmware snaps to its gear table
    /// (Z20 identical). The rules come from that firmware:
    /// <list type="bullet">
    /// <item>The page always carries a ratio, so a write that only changes the masses carries an octet that lands on the
    /// current gear and the gear does not move; such a write waits until the bike has reported its gear.</item>
    /// <item>The firmware ignores a ratio equal to the last one it received, so two consecutive writes never carry the same
    /// octet: when a gear's octet equals the one written last, another octet that lands on the same gear is used (a write
    /// of the masses alone may repeat it only when no other octet exists, which is harmless: the gear stays).</item>
    /// <item>Requests are debounced: the first one of a burst waits <c>interval</c> while later ones replace it, so a burst
    /// writes only the final target, and two writes are never closer than <c>interval</c> (10 Hz by default).</item>
    /// <item>The masses written are those the app set, else those the bike reported in its own page 0x37 notifications (when
    /// another client set them), else the firmware defaults, 75 kg and 10 kg.</item>
    /// </list>
    /// A write reports Success once the platform has sent it; the bike confirms the gear through its notifications.
    /// Single-threaded, on the dispatcher thread; time from the injected clock.
    /// </summary>
    internal sealed class BtpGearWriter
    {
        // How long after a write a gear report may still predate it (one connection interval and some processing).
        private static readonly TimeSpan ReportLatency = TimeSpan.FromMilliseconds(150);

        private readonly IClock clock;
        private readonly TimerQueue timers;
        private readonly TimeSpan interval;
        private readonly Func<GearTable?> table;
        private readonly Func<GearState?> reportedGear;
        private readonly Action<string> report;
        private readonly List<TaskCompletionSource<ControlResult>> shiftCallers = new List<TaskCompletionSource<ControlResult>>();
        private readonly List<TaskCompletionSource<ControlResult>> riderCallers = new List<TaskCompletionSource<ControlResult>>();
        private DeviceSession? session;
        private GattCharacteristic? characteristic;
        private ScheduledTimer? flush;
        private TimeSpan? lastWriteAt;
        private int? target;
        private int? expected;
        private TimeSpan expectedSince;
        private bool riderDue;
        private bool waitingForGear;
        private Masses? appMasses;
        private Masses? bikeMasses;
        private Masses? lastMasses;

        public BtpGearWriter(IClock clock, TimerQueue timers, TimeSpan interval, Func<GearTable?> table, Func<GearState?> reportedGear, Action<string> report)
        {
            this.clock = clock;
            this.timers = timers;
            this.interval = interval > TimeSpan.Zero ? interval : TimeSpan.Zero;
            this.table = table;
            this.reportedGear = reportedGear;
            this.report = report;
        }

        /// <summary>The ratio octet written last, on any connection: the firmware keeps it across disconnects.</summary>
        public byte? LastRatioByte { get; private set; }

        /// <summary>The gear shifting is heading for: the request waiting for the debounce, else a written gear the bike has not reported yet, else the reported gear.</summary>
        public int? Target
        {
            get { return target ?? CurrentGear(); }
        }

        private bool IsAttached
        {
            get { return session != null && characteristic != null && session.IsActive; }
        }

        /// <summary>A new connection; <paramref name="btpCommand"/> is null when the bike has no BTP command or the flag is off.</summary>
        public void Attach(DeviceSession linkSession, GattCharacteristic? btpCommand)
        {
            CancelPending(ControlResult.Disconnected);
            session = linkSession;
            characteristic = btpCommand;
            expected = null;
        }

        /// <summary>The connection is configured: the masses the app set go out again once the bike reports its gear.</summary>
        public void OnConfigured()
        {
            if (IsAttached && appMasses.HasValue)
            {
                riderDue = true;
                Schedule(interval);
            }
        }

        /// <summary>The connection of <paramref name="ended"/> is gone: pending requests complete with <paramref name="result"/>.</summary>
        public void Detach(DeviceSession ended, ControlResult result)
        {
            if (!ReferenceEquals(session, ended))
            {
                return;
            }

            CancelPending(result);
            session = null;
            characteristic = null;
        }

        /// <summary>Drops whatever waits for the debounce; its callers get <paramref name="result"/>.</summary>
        public void CancelPending(ControlResult result)
        {
            flush?.Cancel();
            flush = null;
            target = null;
            riderDue = false;
            waitingForGear = false;
            Complete(shiftCallers, result);
            Complete(riderCallers, result);
        }

        /// <summary>The gear table changed: a request or an expectation made against the old ladder is void.</summary>
        public void OnTableChanged()
        {
            expected = null;
            if (target.HasValue)
            {
                target = null;
                Complete(shiftCallers, ControlResult.OperationFailed);
            }
        }

        public Task<ControlResult> RequestShift(int tableIndex)
        {
            GearTable? gears = table();
            if (!IsAttached || gears == null)
            {
                return Task.FromResult(ControlResult.NotSupported);
            }

            if (tableIndex < 1 || tableIndex > gears.Count)
            {
                return Task.FromResult(ControlResult.InvalidParameter);
            }

            if (!gears.TryGetBtpRatioByte(tableIndex, out _))
            {
                report("Gear " + tableIndex + " cannot be selected through the ratio octet: its ratio is within 0.03 of an easier gear's.");
                return Task.FromResult(ControlResult.InvalidParameter);
            }

            target = tableIndex;
            var caller = new TaskCompletionSource<ControlResult>();
            shiftCallers.Add(caller);
            Schedule(interval);
            return caller.Task;
        }

        /// <summary>Keeps the masses for the next connection without a write (not connected); false when the firmware would refuse them.</summary>
        public bool KeepRider(double userKg, double bikeKg)
        {
            if (!TryGetMasses(userKg, bikeKg, out Masses masses))
            {
                return false;
            }

            appMasses = masses;
            return true;
        }

        public Task<ControlResult> RequestRider(double userKg, double bikeKg)
        {
            if (!IsAttached || table() == null)
            {
                return Task.FromResult(ControlResult.NotSupported);
            }

            if (!TryGetMasses(userKg, bikeKg, out Masses masses))
            {
                return Task.FromResult(ControlResult.InvalidParameter);
            }

            appMasses = masses;
            riderDue = true;
            var caller = new TaskCompletionSource<ControlResult>();
            riderCallers.Add(caller);
            Schedule(interval);
            return caller.Task;
        }

        /// <summary>The masses in a page 0x37 notification, in wire units (0.01 kg and 0.05 kg).</summary>
        public void OnMassesReported(int userUnits, int bikeUnits)
        {
            // Our own write comes back through the firmware's float arithmetic, possibly one unit low: not news, and
            // echoing it would drift. Anything else was set by another client and is kept for the writes to come.
            Masses? mine = lastMasses;
            if (mine.HasValue && IsEcho(userUnits, mine.Value.User) && IsEcho(bikeUnits, mine.Value.Bike))
            {
                return;
            }

            if (userUnits >= 1 && userUnits <= Masses.MaxUserUnits && bikeUnits >= 1 && bikeUnits <= Masses.MaxBikeUnits)
            {
                bikeMasses = new Masses(userUnits, bikeUnits);
            }
        }

        /// <summary>The bike reported its gear: masses that waited for it can go.</summary>
        public void OnGearReported()
        {
            if (waitingForGear && riderDue && flush == null)
            {
                TimeSpan delay = lastWriteAt.HasValue ? lastWriteAt.Value + interval - clock.Now : TimeSpan.Zero;
                Schedule(delay > TimeSpan.Zero ? delay : TimeSpan.Zero);
            }
        }

        private static bool IsEcho(int reported, int written)
        {
            return reported == written || reported == written - 1;
        }

        private bool TryGetMasses(double userKg, double bikeKg, out Masses masses)
        {
            if (Masses.TryCreate(userKg, bikeKg, out masses))
            {
                return true;
            }

            report("Rider masses " + userKg + " kg and " + bikeKg + " kg are outside what the firmware accepts (0-200 kg, 0-50 kg); not written.");
            return false;
        }

        private static void Complete(List<TaskCompletionSource<ControlResult>> callers, ControlResult result)
        {
            if (callers.Count == 0)
            {
                return;
            }

            TaskCompletionSource<ControlResult>[] completing = callers.ToArray();
            callers.Clear();
            for (int i = 0; i < completing.Length; i++)
            {
                completing[i].TrySetResult(result);
            }
        }

        // A gear written but not reported yet counts as the current one until a report that cannot predate the write arrives.
        private int? CurrentGear()
        {
            GearState? state = reportedGear();
            if (expected.HasValue)
            {
                if (!state.HasValue || (state.Value.TableIndex != expected && state.Value.ArrivalTime <= expectedSince + ReportLatency))
                {
                    return expected;
                }

                expected = null;
            }

            return state?.TableIndex;
        }

        private void Schedule(TimeSpan delay)
        {
            if (flush == null)
            {
                flush = timers.Schedule(delay, Flush);
            }
        }

        private void Flush()
        {
            flush = null;
            DeviceSession? link = session;
            GattCharacteristic? command = characteristic;
            GearTable? gears = table();
            if (link == null || command == null || !link.IsActive)
            {
                CancelPending(ControlResult.Disconnected);
                return;
            }

            if (gears == null)
            {
                CancelPending(ControlResult.NotSupported);
                return;
            }

            int? current = CurrentGear();
            if (target.HasValue && target == current)
            {
                // Already in that gear (a burst that came back, or the levers got there first): nothing to shift.
                target = null;
                Complete(shiftCallers, ControlResult.Success);
            }

            if (!target.HasValue && !riderDue)
            {
                return;
            }

            int? carried = target ?? current;
            if (!carried.HasValue)
            {
                if (!waitingForGear)
                {
                    waitingForGear = true;
                    report("Rider masses wait for the bike to report its gear (simulation mode): the BTP page must carry the current ratio.");
                }

                return;
            }

            waitingForGear = false;
            bool shifting = target.HasValue;
            if (!TryChooseRatioByte(gears, carried.Value, allowRepeat: !shifting, out byte ratioByte))
            {
                report("Gear " + carried.Value + " cannot be selected now: the only ratio octet that reaches it is the one written last, which the firmware ignores.");
                target = null;
                Complete(shiftCallers, ControlResult.OperationFailed);
                if (riderDue)
                {
                    Schedule(interval);
                }

                return;
            }

            Masses masses = appMasses ?? bikeMasses ?? Masses.FirmwareDefaults;
            byte[] frame = BtpCommandCodec.EncodeUserConfigurationWithRatioByte(masses.UserKg, masses.BikeKg, GearSpeed.DefaultWheelDiameterM, ratioByte);
            var completing = new List<TaskCompletionSource<ControlResult>>(shiftCallers);
            completing.AddRange(riderCallers);
            shiftCallers.Clear();
            riderCallers.Clear();
            target = null;
            riderDue = false;

            // Recorded before the outcome is known and kept even if the write fails: it may have reached the bike, and
            // avoiding an octet the bike never got costs nothing, while repeating one it did get would be ignored.
            LastRatioByte = ratioByte;
            lastMasses = masses;
            lastWriteAt = clock.Now;
            if (shifting)
            {
                expected = carried.Value;
                expectedSince = clock.Now;
            }

            Task write;
            try
            {
                write = link.WriteAsync(command, frame, withResponse: false);
            }
            catch (Exception exception)
            {
                write = Task.FromException(exception);
            }

            write.ContinueWith(
                done =>
                {
                    if (done.Status == TaskStatus.RanToCompletion)
                    {
                        Complete(completing, ControlResult.Success);
                        return;
                    }

                    Exception? failure = done.Exception?.GetBaseException();
                    if (link.IsActive)
                    {
                        report("BTP page 0x37 write failed: " + (failure?.Message ?? "cancelled") + ".");
                    }

                    Complete(completing, link.IsActive ? ControlResult.OperationFailed : ControlResult.Disconnected);
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }

        // The octet that selects the gear (GearTable.TryGetBtpRatioByte), or, when that is the octet written last, the best
        // other one that lands on the same gear: well inside the snap window first, then nearest to the gear's ratio.
        private bool TryChooseRatioByte(GearTable gears, int gear, bool allowRepeat, out byte ratioByte)
        {
            if (!gears.TryGetBtpRatioByte(gear, out byte preferred))
            {
                ratioByte = 0;
                return false;
            }

            ratioByte = preferred;
            if (LastRatioByte != preferred)
            {
                return true;
            }

            double ratio = gears.GetRatio(gear);
            bool found = false;
            bool bestHasMargin = false;
            double bestDistance = double.MaxValue;
            for (int candidate = 1; candidate <= byte.MaxValue; candidate++)
            {
                double requested = BtpCommandCodec.GearRatioFromByte((byte)candidate);
                if (candidate == preferred || gears.SnapToGear(requested) != gear)
                {
                    continue;
                }

                bool hasMargin = gears.SnapToGear(requested - GearTable.RatioOctetMargin) == gear
                    && gears.SnapToGear(requested + GearTable.RatioOctetMargin) == gear;
                double distance = Math.Abs(requested - ratio);
                if (!found || (hasMargin && !bestHasMargin) || (hasMargin == bestHasMargin && distance < bestDistance))
                {
                    found = true;
                    bestHasMargin = hasMargin;
                    bestDistance = distance;
                    ratioByte = (byte)candidate;
                }
            }

            return found || allowRepeat;
        }

        /// <summary>Rider and bike mass in the page's own units: 0.01 kg and 0.05 kg.</summary>
        private readonly struct Masses
        {
            // The firmware keeps 0 < rider < 200 kg (MAX_USER_MASS) and 0 < bike < 50 kg (MAX_BICYCLE_MASS) and silently
            // replaces anything else by its defaults.
            public const int MaxUserUnits = 19999;
            public const int MaxBikeUnits = 999;

            public static readonly Masses FirmwareDefaults = new Masses(7500, 200);

            public Masses(int user, int bike)
            {
                User = user;
                Bike = bike;
            }

            public int User { get; }

            public int Bike { get; }

            public double UserKg
            {
                get { return User / BtpCommandCodec.UserWeightUnitsPerKg; }
            }

            public double BikeKg
            {
                get { return Bike / BtpCommandCodec.BikeWeightUnitsPerKg; }
            }

            public static bool TryCreate(double userKg, double bikeKg, out Masses masses)
            {
                masses = default;
                if (double.IsNaN(userKg) || double.IsNaN(bikeKg) || double.IsInfinity(userKg) || double.IsInfinity(bikeKg))
                {
                    return false;
                }

                double user = Math.Round(userKg * BtpCommandCodec.UserWeightUnitsPerKg, MidpointRounding.AwayFromZero);
                double bike = Math.Round(bikeKg * BtpCommandCodec.BikeWeightUnitsPerKg, MidpointRounding.AwayFromZero);
                if (user < 1 || user > MaxUserUnits || bike < 1 || bike > MaxBikeUnits)
                {
                    return false;
                }

                masses = new Masses((int)user, (int)bike);
                return true;
            }
        }
    }
}
