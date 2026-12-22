using System;
using System.Collections.Generic;
using System.Linq;
using ValheimRelay.Core.Json;
using ValheimRelay.Core.Protocol;
using ValheimRelay.Core.Session;
using Xunit;

namespace ValheimRelay.Core.Tests
{
    /// <summary>World events, today's being jotun invasions (§3.8).</summary>
    public class EventTests
    {
        private const string RequestState = "{\"type\":\"request_state\",\"v\":1}";

        private static readonly WorldEvent First = new(4, "jotun_invasion", 2310.5, -1874.2, 212.4);
        private static readonly WorldEvent Second = new(5, "jotun_invasion", -900, 4100, 150);

        private readonly FakeClock _clock = new();
        private readonly FakeLog _log = new();
        private readonly FakeTransport _transport = new();
        private readonly SessionOptions _options = new()
        {
            RelayUrl = "ws://localhost:8080/ws",
            DiscoveryWindow = TimeSpan.FromSeconds(5),
            CreationStaggerSpread = TimeSpan.Zero
        };
        private readonly RelaySession _session;

        public EventTests()
        {
            _session = new RelaySession(
                _options, _transport, new FakeGameChannel(), new FakePeerView { SelfPeerId = 10 }, _clock, _log,
                new ReclaimStore(new InMemoryReclaimStorage(), _log), random: () => 0.5);
        }

        private void Tick(double seconds = 0)
        {
            if (seconds > 0) _clock.Advance(seconds);
            _session.Tick();
        }

        private void Connect()
        {
            _transport.CompleteConnect();
            Tick();
            _transport.DeliverWelcome("K7MQ2XR4", token: "tok-1");
            Tick();
        }

        private void Start()
        {
            _session.Start(new SessionIdentity(
                "Bob", "vh_bob", "1.0.0", new WorldInfo("Midgard", "hAbC12dEf", 1, "5713")));
            Tick(6);
        }

        private List<JsonValue> Sent() => _transport.SentOfType(FrameTypes.Events);

        private static int Count(JsonValue frame) => frame["list"].AsArray().Count();

        // ---------------------------------------------------------------- wire

        [Fact]
        public void TheFrameCarriesEveryFieldAMapNeeds()
        {
            Assert.True(JsonParser.TryParse(FrameCodec.WriteEvents(new[] { First }), out var frame));

            Assert.Equal("events", frame["type"].AsString());
            Assert.Equal(1, frame["v"].AsLong());
            var e = Assert.Single(frame["list"].AsArray());
            Assert.Equal(4, e["id"].AsLong());
            Assert.Equal("jotun_invasion", e["kind"].AsString());
            Assert.Equal(2310.5, e["x"].AsDouble(), 1);
            Assert.Equal(-1874.2, e["z"].AsDouble(), 1);
            Assert.Equal(212.4, e["r"].AsDouble(), 1);
        }

        [Fact]
        public void AnEmptyListIsWrittenAsAListNotLeftOut()
            => Assert.Equal("{\"type\":\"events\",\"v\":1,\"list\":[]}", FrameCodec.WriteEvents(Array.Empty<WorldEvent>()));

        [Fact]
        public void TheLargestListTheModWillSendFitsInOneFrame()
        {
            var sync = new EventSync();
            sync.Submit(Enumerable.Range(0, 500)
                .Select(i => new WorldEvent(int.MinValue + i, new string('\u6f22', 200), -123456.78, -123456.78, 12345.67))
                .ToArray());

            Assert.Equal(EventSync.MaxEvents, sync.Current.Count);
            Assert.True(FrameCodec.FitsInFrame(FrameCodec.WriteEvents(sync.Current)));
        }

        // ------------------------------------------------------------ when sent

        [Fact]
        public void AWorldWithNoEventsNeverSendsAFrame()
        {
            Start();
            Connect();
            for (var i = 0; i < 200; i++)
            {
                _session.SubmitEvents(Array.Empty<WorldEvent>());
                Tick(1);
            }
            _transport.Deliver(RequestState);
            Tick();

            Assert.Empty(Sent());
        }

        [Fact]
        public void EventsAlreadyActiveAreSentOnceAfterHelloWhenTheSessionStarts()
        {
            Start();
            // Read while still connecting, as the plugin does.
            _session.SubmitEvents(new[] { First });
            Connect();

            var types = _transport.SentFrames().Select(f => f["type"].AsString()).ToList();
            Assert.Equal(FrameTypes.Hello, types[0]);
            Assert.Equal(1, Count(Assert.Single(Sent())));
        }

        [Fact]
        public void AnUnchangedListIsNotSentAgainEvenByTheHelloHeartbeat()
        {
            Start();
            Connect();
            for (var i = 0; i < 200; i++)
            {
                _session.SubmitEvents(new[] { First });
                Tick(1);
            }

            Assert.Single(Sent());
            Assert.True(_transport.SentOfType(FrameTypes.Hello).Count > 2);
        }

        [Fact]
        public void EachStartAndEndSendsTheWholeListAndTheLastEndSendsAnEmptyOne()
        {
            Start();
            Connect();
            foreach (var list in new[] { new[] { First }, new[] { First, Second }, new[] { Second }, new WorldEvent[0] })
            {
                _session.SubmitEvents(list);
                Tick(1);
            }

            Assert.Equal(new[] { 1, 2, 1, 0 }, Sent().Select(Count).ToArray());
        }

        [Fact]
        public void AListTheGameEditsInPlaceIsStillSeenToChange()
        {
            Start();
            Connect();
            var live = new List<WorldEvent> { First };
            _session.SubmitEvents(live);
            Tick(1);
            live.Add(Second);
            _session.SubmitEvents(live);
            Tick(1);

            Assert.Equal(new[] { 1, 2 }, Sent().Select(Count).ToArray());
        }

        [Fact]
        public void UnusableEntriesAreDroppedAndDoNotMakeTheListLookChanged()
        {
            Start();
            Connect();
            for (var i = 0; i < 5; i++)
            {
                _session.SubmitEvents(new[]
                {
                    First,
                    new WorldEvent(8, "jotun_invasion", double.NaN, 0, 100),
                    new WorldEvent(9, "jotun_invasion", 0, 0, 0)
                });
                Tick(1);
            }

            Assert.Equal(1, Count(Assert.Single(Sent())));
        }

        // -------------------------------------------------------- late viewers

        [Fact]
        public void AMapThatAsksLaterGetsTheListRightAfterHello()
        {
            Start();
            Connect();
            _session.SubmitEvents(new[] { First, Second });
            _session.AddMarker(1, 2, "silver", "ore");
            Tick(10);
            _transport.Sent.Clear();

            _transport.Deliver(RequestState);
            Tick();

            Assert.Equal(
                new[] { FrameTypes.Hello, FrameTypes.Events, FrameTypes.Marker },
                _transport.SentFrames().Select(f => f["type"].AsString()).ToArray());
            Assert.Equal(2, Count(Assert.Single(Sent())));
        }

        [Fact]
        public void SeveralMapsAskingTogetherGetOneSharedAnswerPerCooldown()
        {
            Start();
            Connect();
            _session.SubmitEvents(new[] { First });
            Tick(10);
            _transport.Sent.Clear();

            for (var i = 0; i < 8; i++) _transport.Deliver(RequestState);
            Tick();
            Assert.Single(Sent());

            Tick(6);
            Assert.Equal(2, Sent().Count);
            Tick(30);
            Assert.Equal(2, Sent().Count);
        }

        [Fact]
        public void AMapThatMissedTheEndIsToldThereAreNone()
        {
            // It reconnected holding an invasion that ended during its gap, so
            // silence would leave that on screen.
            Start();
            Connect();
            _session.SubmitEvents(new[] { First });
            Tick(1);
            _session.SubmitEvents(Array.Empty<WorldEvent>());
            Tick(10);
            _transport.Sent.Clear();

            _transport.Deliver(RequestState);
            Tick();

            Assert.Equal(0, Count(Assert.Single(Sent())));
        }

        // ------------------------------------------------------------ recovery

        [Fact]
        public void AReconnectSendsTheListAgain()
        {
            Start();
            Connect();
            _session.SubmitEvents(new[] { First });
            Tick(1);
            _transport.Sent.Clear();

            _transport.DropWith(1006);
            Tick();
            Tick(30);
            Connect();

            Assert.Equal(1, Count(Assert.Single(Sent())));
        }

        [Fact]
        public void AListRefusedByAFullQueueIsSentOnceThereIsRoom()
        {
            Start();
            Connect();
            Tick(1);
            _transport.Sent.Clear();

            _transport.AcceptSends = false;
            for (var i = 0; i < _options.OutboundReliableCapacity; i++) _session.SendPing(i, i);
            _session.SubmitEvents(new[] { First });
            for (var i = 0; i < 50; i++) Tick(0.01);
            Assert.Single(_log.Lines, l => l.Contains("queue full"));

            _transport.AcceptSends = true;
            Tick();
            Tick(1);

            Assert.Equal(1, Count(Assert.Single(Sent())));
        }

        [Fact]
        public void EventsFromOneWorldDoNotFollowThePlayerIntoTheNext()
        {
            Start();
            Connect();
            _session.SubmitEvents(new[] { First });
            Tick(1);
            _session.Stop();
            _session.SubmitEvents(new[] { First });
            Tick();
            _transport.Sent.Clear();

            Start();
            Connect();
            Tick(5);

            Assert.Empty(Sent());
        }
    }
}
