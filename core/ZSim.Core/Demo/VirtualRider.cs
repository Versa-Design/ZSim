#nullable enable
using System;
using ZSim.Core.Protocol.Zycle;
using ZSim.Core.Session;

namespace ZSim.Core.Demo
{
    /// <summary>
    /// The person on the demo bike: power from a profile with a little smooth variability, a cadence
    /// model, gear changes and a heart rate. Deterministic for a given random source.
    /// </summary>
    /// <remarks>
    /// <para><b>Cadence.</b> In simulation mode the legs follow the road through the gear: cadence = road speed x 60 /
    /// (ratio x 2.1 m), so cadence x ratio tracks the road speed; below a start cadence of 0.75 x the preferred
    /// cadence (a standing start) the rider spins at the start cadence. With <see cref="VirtualRiderOptions.AutoShift"/>
    /// the rider shifts one gear at a time, at most every <see cref="VirtualRiderOptions.ShiftCooldownS"/>, to keep the
    /// road cadence within <see cref="VirtualRiderOptions.ShiftBandRpm"/> of its preferred cadence (85-95 rpm). In
    /// power mode it spins at the preferred cadence (the bike holds the power); in basic mode it spins as fast as
    /// its effort needs against the resistance torque (50-120 rpm). No desired power means no pedalling.
    /// Smooth noise of <see cref="VirtualRiderOptions.CadenceNoiseRpm"/> is added on top.</para>
    /// <para><b>Heart rate.</b> <see cref="HeartRateModel"/> driven by the power the bike measures.</para>
    /// </remarks>
    public sealed class VirtualRider
    {
        private readonly IVirtualRiderProfile _profile;
        private readonly VirtualRiderOptions _options;
        private readonly HeartRateModel _heartRate;
        private readonly ValueNoise1D _noise;
        private double _shiftCooldownS;

        public VirtualRider(IVirtualRiderProfile profile, IRandomSource random, VirtualRiderOptions? options = null)
        {
            _profile = profile ?? throw new ArgumentNullException(nameof(profile));
            if (random is null)
            {
                throw new ArgumentNullException(nameof(random));
            }

            _options = options ?? new VirtualRiderOptions();
            if (!(_options.MinCadenceRpm > 0.0 && _options.MaxCadenceRpm > _options.MinCadenceRpm && _options.ShiftBandRpm > 0.0 && _options.ShiftCooldownS >= 0.0))
            {
                throw new ArgumentException("Cadence limits, shift band and cooldown are inconsistent.", nameof(options));
            }

            _noise = new ValueNoise1D(random.NextUInt64());
            double drawn = random.NextRange(85.0, 95.0);
            PreferredCadenceRpm = _options.PreferredCadenceRpm ?? drawn;
            if (!(PreferredCadenceRpm >= _options.MinCadenceRpm && PreferredCadenceRpm <= _options.MaxCadenceRpm))
            {
                throw new ArgumentOutOfRangeException(nameof(options), PreferredCadenceRpm, "The preferred cadence is outside the cadence limits.");
            }

            _heartRate = new HeartRateModel(_options.FtpW, _options.RestingHeartRateBpm, _options.MaxHeartRateBpm, _options.HeartRateTauS);
        }

        public double PreferredCadenceRpm { get; }

        /// <summary>Seconds of riding simulated so far.</summary>
        public double TimeS { get; private set; }

        public double CadenceRpm { get; private set; }

        public double PowerW { get; private set; }

        public double HeartRateBpm
        {
            get { return _heartRate.HeartRateBpm; }
        }

        public HeartRateModel HeartRate
        {
            get { return _heartRate; }
        }

        /// <summary>Gear changes the rider has made.</summary>
        public int ShiftCount { get; private set; }

        /// <summary>Advances the rider by <paramref name="dtS"/> seconds against what it feels of the bike.</summary>
        public VirtualRiderOutput Update(double dtS, in VirtualRiderObservation bike)
        {
            if (!(dtS > 0.0))
            {
                throw new ArgumentOutOfRangeException(nameof(dtS), dtS, "The step must be positive.");
            }

            TimeS += dtS;
            double power = _profile.PowerAt(TimeS, dtS);
            if (!(power > 0.0))
            {
                power = 0.0;
            }
            else if (!_profile.IsExact)
            {
                power *= 1.0 + (_options.PowerNoiseFraction * _noise.Sample(TimeS / 3.0));
            }

            int shift = 0;
            double cadence = 0.0;
            if (power > 0.0)
            {
                double preferred = PreferredCadenceRpm;
                switch (bike.Mode)
                {
                    case ZycleBikeMode.Simulation:
                        double road = bike.GearRatio > 0.0 ? bike.RoadSpeedMps * 60.0 / (bike.GearRatio * SimulatedBikeModel.WheelCircumferenceM) : 0.0;
                        _shiftCooldownS -= dtS;
                        if (_options.AutoShift && _shiftCooldownS <= 0.0 && bike.RoadSpeedMps > 1.0)
                        {
                            if (road > preferred + _options.ShiftBandRpm && bike.GearIndex < bike.GearCount - 1)
                            {
                                shift = 1;
                            }
                            else if (road < preferred - _options.ShiftBandRpm && bike.GearIndex > 0)
                            {
                                shift = -1;
                            }

                            if (shift != 0)
                            {
                                _shiftCooldownS = _options.ShiftCooldownS;
                                ShiftCount++;
                            }
                        }

                        cadence = Math.Max(road, 0.75 * preferred);
                        break;

                    case ZycleBikeMode.BasicResistance:
                        double crankTorque = bike.BasicTorqueNm;
                        cadence = crankTorque > 0.0 ? power / (crankTorque * 2.0 * Math.PI / 60.0) : preferred;
                        cadence = Math.Max(50.0, Math.Min(120.0, cadence));
                        break;

                    default:
                        cadence = preferred;
                        break;
                }

                cadence += _options.CadenceNoiseRpm * _noise.Sample((TimeS / 2.3) + 500.5);
                cadence = Math.Max(_options.MinCadenceRpm, Math.Min(_options.MaxCadenceRpm, cadence));
            }

            _heartRate.Update(bike.MeasuredPowerW, dtS);
            CadenceRpm = cadence;
            PowerW = power;
            return new VirtualRiderOutput(cadence, power, shift, _heartRate.HeartRateBpm);
        }
    }
}
