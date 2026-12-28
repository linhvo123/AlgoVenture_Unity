using System;

namespace AlgoVenture.Infrastructure.Authentication
{
    internal sealed class ServerClock
    {
        private readonly Func<TimeSpan> _elapsed;
        private TimeSpan _sampleTime;
        private DateTimeOffset _serverAtSample;
        private bool _hasServerTime;

        internal ServerClock()
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            _elapsed = () => timer.Elapsed;
        }

        internal ServerClock(Func<TimeSpan> elapsed) => _elapsed = elapsed;

        internal TimeSpan Elapsed => _elapsed();
        internal DateTimeOffset Now => _serverAtSample == default
            ? DateTimeOffset.UtcNow
            : _serverAtSample + (Elapsed - _sampleTime);

        // Advance a server sample independently of edits to the device's wall clock.
        internal void Calibrate(DateTimeOffset sample, bool precise)
        {
            if (_hasServerTime && !precise) return;
            _sampleTime = Elapsed;
            _serverAtSample = sample;
            _hasServerTime = precise;
        }
    }
}
