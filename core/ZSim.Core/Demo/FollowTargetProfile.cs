#nullable enable
using System;

namespace ZSim.Core.Demo
{
    /// <summary>
    /// Follows a target supplied from outside (the workout engine's current target, for example) the way a person
    /// does: a first-order response with time constant <see cref="ResponseS"/>, starting from 0 W.
    /// </summary>
    public sealed class FollowTargetProfile : IVirtualRiderProfile
    {
        private readonly Func<double, double> _targetAt;
        private double _powerW;

        /// <param name="targetAt">Target power in watts as a function of the ride time in seconds.</param>
        /// <param name="responseS">Time constant of the rider's response, in seconds.</param>
        public FollowTargetProfile(Func<double, double> targetAt, double responseS = 2.0)
        {
            _targetAt = targetAt ?? throw new ArgumentNullException(nameof(targetAt));
            if (!(responseS > 0.0))
            {
                throw new ArgumentOutOfRangeException(nameof(responseS), responseS, "The response time must be positive.");
            }

            ResponseS = responseS;
        }

        public double ResponseS { get; }

        public bool IsExact
        {
            get { return false; }
        }

        public double PowerAt(double timeS, double dtS)
        {
            double target = _targetAt(timeS);
            if (!(target > 0.0))
            {
                target = 0.0;
            }

            if (dtS > 0.0)
            {
                _powerW += (target - _powerW) * (1.0 - Math.Exp(-dtS / ResponseS));
            }

            return _powerW;
        }
    }
}
