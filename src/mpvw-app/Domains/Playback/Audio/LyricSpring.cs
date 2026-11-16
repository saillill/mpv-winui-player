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
        public static readonly SpringParams Slow = new(0.9, 15.0, 90.0);

        /// <summary>The spring a track settles on once the lyrics are over.</summary>
        public static readonly SpringParams Medium = new(0.9, 22.0, 140.0);

        /// <summary>
        /// The spring to use for a line that started <paramref name="intervalMs"/>
        /// after the previous one.
        ///
        /// The mapping is deliberately mild: the stiffness climbs from 170 to 220
        /// across the whole usable interval range, raised to the 0.2 power so most
        /// of the change happens among the fast lines. Damping is derived from
        /// stiffness rather than set, which keeps the damping ratio constant - the
        /// motion gets faster without getting bouncier.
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

            return new SpringParams(SharedMass, Math.Sqrt(stiffness) * DampingMultiplier, stiffness);
        }

        /// <summary>Every spring moves the same mass; only the other two vary.</summary>
        private const double SharedMass = 0.9;

        private const int MinIntervalMs = 100;

        private const int MaxIntervalMs = 800;

        private const double MinStiffness = 170.0;

        private const double MaxStiffness = 220.0;

        private const double IntervalExponent = 0.2;

        private const double DampingMultiplier = 2.2;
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
        /// Aims the spring at a new value, carrying the current speed across so a
        /// retarget mid-glide bends rather than stops.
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

            _velocity = Velocity();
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
                var angular = -Math.Sqrt(stiffness / mass);

                var leftover = (-angular * delta) - velocity;

                return to - ((delta + (t * leftover)) * Math.Exp(t * angular));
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
