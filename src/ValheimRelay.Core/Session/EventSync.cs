using System;
using System.Collections.Generic;
using ValheimRelay.Core.Protocol;

namespace ValheimRelay.Core.Session
{
    /// <summary>
    /// Decides when the list of world events (§3.8) has to go out.
    /// <para>
    /// Every frame carries the whole list, so there is no add/remove pair to
    /// keep in order and nothing to reconcile: this only has to know what the
    /// list is now and what this connection was last told. A session that never
    /// has an event never sends a frame.
    /// </para>
    /// </summary>
    public sealed class EventSync
    {
        /// <summary>
        /// Bounds the frame. The game allows three at once; a mod that raises
        /// that must not be able to push a frame past the relay's limit (§1.5),
        /// which would cost the connection rather than the feature.
        /// </summary>
        public const int MaxEvents = 32;

        /// <summary>The other half of the bound: a kind is the game's internal name, not prose.</summary>
        public const int MaxKindLength = 32;

        private static readonly IReadOnlyList<WorldEvent> None = new WorldEvent[0];

        private IReadOnlyList<WorldEvent> _current = None;

        // Null until this connection has been sent a list. That is different
        // from having been sent an empty one: a map that reconnects may still
        // be holding events from before the gap, so once a list has gone out,
        // a replay must say "none" rather than say nothing.
        private IReadOnlyList<WorldEvent>? _sent;

        public IReadOnlyList<WorldEvent> Current => _current;

        /// <summary>The list differs from what this connection was last told.</summary>
        public bool IsDue => !Same(_current, _sent ?? None);

        /// <summary>Whether an answer to <c>request_state</c> should include the list.</summary>
        public bool BelongsInReplay => _sent != null || _current.Count > 0;

        /// <summary>
        /// The list as it is now. Copied, because the game rewrites its own list
        /// in place and a shared reference would make every change invisible.
        /// </summary>
        public void Submit(IReadOnlyList<WorldEvent> events)
        {
            if (events == null) throw new ArgumentNullException(nameof(events));
            if (events.Count == 0)
            {
                _current = None;
                return;
            }

            var usable = new List<WorldEvent>(Math.Min(events.Count, MaxEvents));
            foreach (var e in events)
            {
                if (usable.Count == MaxEvents) break;

                // Not only unusable to a map: NaN never equals itself, so one
                // would make the list look changed on every tick.
                if (!IsFinite(e.X) || !IsFinite(e.Z) || !IsFinite(e.Radius) || e.Radius <= 0) continue;

                usable.Add(e.Kind.Length <= MaxKindLength
                    ? e
                    : new WorldEvent(e.Id, e.Kind.Substring(0, MaxKindLength), e.X, e.Z, e.Radius));
            }
            _current = usable;
        }

        /// <summary>
        /// The current list was accepted for sending. Call it only then: a
        /// refused frame must stay due, or an invasion is missing until the next
        /// one starts.
        /// </summary>
        public void MarkSent() => _sent = _current;

        /// <summary>A new connection has been told nothing.</summary>
        public void OnConnectionChanged() => _sent = null;

        /// <summary>A different world, or none.</summary>
        public void Reset()
        {
            _current = None;
            _sent = null;
        }

        private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

        private static bool Same(IReadOnlyList<WorldEvent> a, IReadOnlyList<WorldEvent> b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a.Count != b.Count) return false;
            for (var i = 0; i < a.Count; i++)
            {
                if (!a[i].Equals(b[i])) return false;
            }
            return true;
        }
    }
}
