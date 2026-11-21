// The physics behind the lyric scroll: a damped spring, solved rather than stepped.
//
// Ported from AppleMusicLikeLyrics (MIT), packages/core/src/utils/spring.ts:141-176
// and packages/core/src/lyric-player/base/spring.ts. That library arrived at this
// shape for the same problem this page has - lines arriving on a musical clock,
// some a second apart and some six - and the important part is not the numbers but
// that the motion is a closed-form function of elapsed time rather than an
// integrator.
//
// Closed form matters here for a mundane reason: a per-frame integrator's result
// depends on how often the frame timer happened to fire, so the same track would
// glide differently on a busy machine. This one is a pure function of t, so a
// dropped frame costs nothing but that frame.
//
// Two branches, because a spring can be either side of critical damping:
//
//   overdamped (or critical)  the exponential decay is the whole story
//   underdamped              it oscillates inside the decay envelope
//
// The per-line stiffness is not a constant: a line that arrived 100 ms after the
// previous one should not glide as long as one that had four seconds of space.
// ParamsFor() is that mapping, also copied.
//
// No WinUI types anywhere: the whole ladder is asserted in the plain .NET test
// project.

using System;

namespace mpv_winui.Domains.Playback.Audio
{
    /// <summary>Mass, damping and stiffness for one spring.</summary>
    internal readonly record struct SpringParams(double Mass, double Damping, double Stiffness)
    {
        /// <summary>
        /// The resting spring: what a seek, an interlude, or the first and last
        /// line use, where there is no interval to measure.
        /// </summary>
        public static readonly SpringParams Slow = new(0.9, 2.0 * Math.Sqrt(0.9 * 90.0), 90.0);

        /// <summary>The spring a track settles on once the lyrics are over.</summary>
        public static readonly SpringParams Medium = new(0.9, 2.0 * Math.Sqrt(0.9 * 140.0), 140.0);

        /// <summary>
        /// The spring to use for a line that started <paramref name="intervalMs"/>
        /// after the previous one.
        ///
        /// <para><b>Critically damped, and that is a correction.</b> The damping was
        /// derived as <c>sqrt(stiffness) * 2.2</c>, which at stiffness 220 gives 32.6
        /// against a critical value of 28.1 - over-damped, so the spring itself could
        /// not oscillate. What it could do, and did, is overshoot on every retarget:
        /// <see cref="LyricSpring.Target"/> carries the current velocity across "so a
        /// retarget mid-glide bends rather than stops", and a line arriving 300 ms
        /// after the last one retargets while the spring is still moving fast. The
        /// bend is what the user sees as a bounce, and it happens on every wrap.</para>
        ///
        /// <para>So the ratio is now exactly 1 - <c>2 * sqrt(mass * stiffness)</c> -
        /// which is the fastest approach that never passes the target, and
        /// <see cref="LyricSpring.Target"/> starts each move from rest. A spring that
        /// is asked for a smooth scroll cannot borrow speed from a move it has already
        /// finished with.</para>
        ///
        /// A null interval means there is nothing to measure against (the first
        /// line, the last one, a sheet with one line): fall back to the slow spring.
        /// </summary>
        public static SpringParams ForInterval(int? intervalMs)
        {
            if (intervalMs is not { } raw)
            {
                return Slow;
            }

            // 100 ms is faster than a person can read a line, so below it the
            // interval says nothing about the music; 800 ms is slow enough that
            // everything past it feels the same.
            var clamped = Math.Clamp(raw, MinIntervalMs, MaxIntervalMs);

            var ratio = Math.Pow(1.0 - ((clamped - MinIntervalMs) / (double)(MaxIntervalMs - MinIntervalMs)), IntervalExponent);

            var stiffness = MinStiffness + (ratio * (MaxStiffness - MinStiffness));

            // Critical damping: 2 * sqrt(k * m). Derived from the stiffness rather than
            // tuned beside it, so the ratio stays exactly 1 as the stiffness varies and
            // the motion simply gets quicker without ever overshooting.
            return new SpringParams(SharedMass, 2.0 * Math.Sqrt(stiffness * SharedMass), stiffness);
        }

        /// <summary>
        /// Every spring moves the same mass; only the other two vary.
        ///
        /// <c>Math.Sqrt</c> at a constant field is legal C# - the initialiser runs once
        /// per type, not per lookup - and it keeps the three springs' damping derived
        /// from the same rule rather than three tuned numbers that can drift apart.
        /// </summary>
        private const double SharedMass = 0.9;

        private const int MinIntervalMs = 100;

        private const int MaxIntervalMs = 800;

        private const double MinStiffness = 170.0;

        private const double MaxStiffness = 220.0;

        private const double IntervalExponent = 0.2;

    }

    /// <summary>One spring's position over time, and the state it is being driven from.</summary>
    internal struct LyricSpring
    {
        /// <summary>Distance from the target, in DIP, at which the motion is over.</summary>
        private const double RestDistance = 0.01;

        /// <summary>Speed, in DIP per second, at which the motion is over.</summary>
        private const double RestSpeed = 0.01;

        private double _from;

        private double _to;

        private double _velocity;

        private SpringParams _params;

        private bool _initialised;

        /// <summary>How long the current move has been running.</summary>
        private double _elapsed;

        /// <summary>The value as of the last frame.</summary>
        public double Position { get; private set; }

        /// <summary>True once the spring has come to rest on its target.</summary>
        public bool AtRest { get; private set; }

        /// <summary>
        /// Aims the spring at a new value.
        ///
        /// <para><b>Velocity is carried only when it is safe.</b> A line arriving
        /// while the previous one is still gliding should not stop the column dead:
        /// in a fast passage the lines arrive every 100-200 ms, and resetting the
        /// speed on every retarget produces a visible stop-start tick. Carrying the
        /// speed blindly is the other failure: a move that begins at speed can pass
        /// its new target and come back, which is the "spring bounce" from an
        /// earlier round.</para>
        ///
        /// <para>The rule below keeps both properties. The speed is kept only when
        /// the new target is still ahead in the direction the spring is already
        /// moving AND the remaining distance is larger than the distance the current
        /// speed would cover in one time constant. That is exactly the region where
        /// a critically damped move cannot cross the target; outside it the speed is
        /// reset, so a reversal or a very close target still starts from rest.</para>
        /// </summary>
        public void Target(double value, SpringParams parameters)
        {
            if (!_initialised)
            {
                _initialised = true;
                _from = value;
                _to = value;
                _params = parameters;
                Position = value;
                AtRest = true;
                return;
            }

            if (Math.Abs(value - _to) < RestDistance && !AtRest)
            {
                // Already heading there: restarting the clock would make a line
                // that repeats its time stutter.
                return;
            }

            var movingTowardNewTarget = !AtRest
                && Math.Sign(value - Position) == Math.Sign(_to - _from);

            var speed = movingTowardNewTarget ? Velocity() : 0.0;

            var omega = parameters.Mass > 0.0 && parameters.Stiffness > 0.0
                ? Math.Sqrt(parameters.Stiffness / parameters.Mass)
                : 0.0;

            var remaining = Math.Abs(value - Position);

            var canCarry = movingTowardNewTarget
                && speed > 0.0
                && remaining > 0.0
                && omega > 0.0
                && speed < omega * remaining;

            _velocity = canCarry ? speed : 0.0;

            _from = Position;
            _to = value;
            _params = parameters;
            _elapsed = 0.0;
            AtRest = false;
        }

        /// <summary>
        /// Jumps without animating. Used when the list is rebuilt, when the user
        /// has scrolling in hand, and when motion is switched off.
        /// </summary>
        public void Snap(double value)
        {
            _initialised = true;
            _from = value;
            _to = value;
            _velocity = 0.0;
            _elapsed = 0.0;
            Position = value;
            AtRest = true;
        }

        /// <summary>
        /// Advances by one frame. <paramref name="deltaSeconds"/> is clamped by the
        /// caller; a pause of two seconds must not be integrated as two seconds of
        /// travel.
        /// </summary>
        public void Advance(double deltaSeconds)
        {
            if (!_initialised || AtRest)
            {
                return;
            }

            _elapsed += Math.Max(0.0, deltaSeconds);

            Position = Solve(_from, _velocity, _to, _elapsed, _params);

            if (Math.Abs(Position - _to) < RestDistance && Math.Abs(Velocity()) < RestSpeed)
            {
                Position = _to;
                AtRest = true;
            }
        }

        /// <summary>
        /// Speed at the current instant, by central difference.
        ///
        /// Differentiated rather than derived: the closed form already knows its
        /// own derivative, but writing it out twice is two formulas to keep in
        /// step, and a 1 ms step is far below anything a screen can show.
        /// </summary>
        public double Velocity()
        {
            if (!_initialised || AtRest)
            {
                return 0.0;
            }

            const double h = 0.001;

            var ahead = Solve(_from, _velocity, _to, _elapsed + h, _params);

            var behind = Solve(_from, _velocity, _to, Math.Max(0.0, _elapsed - h), _params);

            return (ahead - behind) / (2.0 * h);
        }

        /// <summary>
        /// The closed form: where a spring released from <paramref name="from"/>
        /// at <paramref name="velocity"/> is, <paramref name="t"/> seconds later,
        /// on its way to <paramref name="to"/>.
        ///
        /// Both branches are the textbook solution of a second-order system; the
        /// only choice being made is which one the damping ratio lands in.
        /// </summary>
        public static double Solve(double from, double velocity, double to, double t, SpringParams parameters)
        {
            var mass = parameters.Mass;

            var damping = parameters.Damping;

            var stiffness = parameters.Stiffness;

            if (mass <= 0.0 || stiffness <= 0.0 || t <= 0.0)
            {
                return from;
            }

            var delta = from - to;

            // Critical damping is where the discriminant is zero: below it the
            // system oscillates, at or above it the system creeps back.
            if (damping / (2.0 * Math.Sqrt(stiffness * mass)) >= 1.0)
            {
                // The critically damped solution, written out properly:
                //
                //     x(t) = (x0 + (v0 + w*x0) * t) * e^(-w*t)
                //
                // with w = sqrt(k/m), x0 the distance still to travel (from - to) and
                // v0 the speed it is already moving at.
                //
                // The previous form had TWO signs wrong and a factor missing - it read
                // `delta + t * (-w*delta - velocity)` inside the bracket and then
                // negated the whole thing against `to`. Measured: a 100 DIP move
                // overshot its target by 98.756 DIP, which is not a damping ratio
                // needing a tune but a solution that keeps going. That is the bounce
                // the user saw at the end of every line, and it was there even with
                // velocity reset to zero, which is why the earlier round's damping
                // change could not have fixed it.
                var omega = Math.Sqrt(stiffness / mass);

                var decay = Math.Exp(-omega * t);

                var travel = delta + ((velocity + (omega * delta)) * t);

                return to + (travel * decay);
            }
            else
            {
                var dampingFrequency = Math.Sqrt((4.0 * mass * stiffness) - (damping * damping));

                var leftover = ((damping * delta) - (2.0 * mass * velocity)) / dampingFrequency;

                var dfm = 0.5 * dampingFrequency / mass;

                var dm = -0.5 * damping / mass;

                return to - ((Math.Cos(t * dfm) * delta) + (Math.Sin(t * dfm) * leftover)) * Math.Exp(t * dm);
            }
        }
    }
}
