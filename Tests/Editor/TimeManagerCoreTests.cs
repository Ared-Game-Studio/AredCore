using System;
using Ared.Core.TimeManager.Core;
using Ared.Core.TimeManager.Data;
using NUnit.Framework;

namespace Ared.Core.TimeManager.Tests
{
    [TestFixture]
    public sealed class TimeManagerCoreTests
    {
        // ------------------------------------------------------------------
        // TimeResponseParser Tests
        // ------------------------------------------------------------------

        [Test]
        public void ParseCloudflareTrace_ValidPayloadWithMillis_ReturnsExpectedUtc()
        {
            const string traceBody =
                "fl=123f45\n" +
                "h=www.cloudflare.com\n" +
                "ip=203.0.113.42\n" +
                "ts=1797084702.123\n" +
                "visit_scheme=https\n" +
                "colo=FRA\n";

            bool parsed = TimeResponseParser.TryParseCloudflareTrace(traceBody, out DateTime utc);

            Assert.That(parsed, Is.True);
            Assert.That(utc.Kind, Is.EqualTo(DateTimeKind.Utc));
            Assert.That(utc, Is.EqualTo(new DateTime(2026, 12, 12, 14, 11, 42, 123, DateTimeKind.Utc)));
        }

        [Test]
        public void ParseCloudflareTrace_CrLfAndWholeSeconds_ReturnsExpectedUtc()
        {
            const string traceBody = "fl=1\r\nts=1797084702.000\r\ncolo=LHR\r\n";

            bool parsed = TimeResponseParser.TryParseCloudflareTrace(traceBody, out DateTime utc);

            Assert.That(parsed, Is.True);
            Assert.That(utc, Is.EqualTo(new DateTime(2026, 12, 12, 14, 11, 42, 0, DateTimeKind.Utc)));
        }

        [Test]
        public void ParseWorkerResponse_JsonUnixMs_ReturnsExactUtc()
        {
            const string json = "{\"unixMs\":1797084702456,\"unixSeconds\":1797084702,\"iso\":\"2026-12-12T14:11:42.456Z\"}";

            bool parsed = TimeResponseParser.TryParseWorkerResponse(json, out DateTime utc);

            Assert.That(parsed, Is.True);
            Assert.That(utc.Kind, Is.EqualTo(DateTimeKind.Utc));
            Assert.That(utc, Is.EqualTo(new DateTime(2026, 12, 12, 14, 11, 42, 456, DateTimeKind.Utc)));
        }

        [Test]
        public void ParseWorkerResponse_JsonUnixSecondsOnly_ReturnsExpectedUtc()
        {
            const string json = "{\"unixSeconds\": 1797084702.5}";

            bool parsed = TimeResponseParser.TryParseWorkerResponse(json, out DateTime utc);

            Assert.That(parsed, Is.True);
            Assert.That(utc, Is.EqualTo(new DateTime(2026, 12, 12, 14, 11, 42, 500, DateTimeKind.Utc)));
        }

        [Test]
        public void ParseWorkerResponse_JsonIsoWithTimezoneOffset_ConvertsToUtc()
        {
            const string json = "{\"iso\":\"2026-12-12T17:41:42.250+03:30\"}";

            bool parsed = TimeResponseParser.TryParseWorkerResponse(json, out DateTime utc);

            Assert.That(parsed, Is.True);
            Assert.That(utc.Kind, Is.EqualTo(DateTimeKind.Utc));
            Assert.That(utc, Is.EqualTo(new DateTime(2026, 12, 12, 14, 11, 42, 250, DateTimeKind.Utc)));
        }

        [Test]
        public void ParseWorkerResponse_BareUnixMilliseconds_ReturnsExpectedUtc()
        {
            bool parsed = TimeResponseParser.TryParseWorkerResponse("1797084702789", out DateTime utc);

            Assert.That(parsed, Is.True);
            Assert.That(utc, Is.EqualTo(new DateTime(2026, 12, 12, 14, 11, 42, 789, DateTimeKind.Utc)));
        }

        [Test]
        public void ParseWorkerResponse_HtmlErrorPage_IsRejected()
        {
            const string html = "<!DOCTYPE html><html><body><h1>522 Connection timed out</h1><p>1797084702123</p></body></html>";

            bool parsed = TimeResponseParser.TryParseWorkerResponse(html, out _);

            Assert.That(parsed, Is.False);
        }

        [Test]
        public void ParseWorkerResponse_ErrorJsonWithSmallNumbers_IsRejected()
        {
            const string errorJson = "{\"error\":\"rate_limited\",\"timestamp\":60}";

            bool parsed = TimeResponseParser.TryParseWorkerResponse(errorJson, out _);

            Assert.That(parsed, Is.False);
        }

        [Test]
        public void ParseResponse_InvalidBodyWithValidHttpDateHeader_FallsBackToHeader()
        {
            bool parsed = TimeResponseParser.TryParseResponse(
                responseBody: "unexpected-format",
                httpDateHeader: "Sat, 12 Dec 2026 14:11:42 GMT",
                isTraceEndpoint: true,
                out DateTime utc,
                out bool usedHeaderFallback);

            Assert.That(parsed, Is.True);
            Assert.That(usedHeaderFallback, Is.True);
            Assert.That(utc, Is.EqualTo(new DateTime(2026, 12, 12, 14, 11, 42, DateTimeKind.Utc)));
        }

        [Test]
        public void ParseResponse_ValidBody_DoesNotUseHeaderFallback()
        {
            bool parsed = TimeResponseParser.TryParseResponse(
                responseBody: "ts=1797084702.500\n",
                httpDateHeader: "Sat, 12 Dec 2026 14:11:40 GMT",
                isTraceEndpoint: true,
                out DateTime utc,
                out bool usedHeaderFallback);

            Assert.That(parsed, Is.True);
            Assert.That(usedHeaderFallback, Is.False);
            Assert.That(utc, Is.EqualTo(new DateTime(2026, 12, 12, 14, 11, 42, 500, DateTimeKind.Utc)));
        }

        // ------------------------------------------------------------------
        // TimeClockEngine Tests
        // ------------------------------------------------------------------

        [Test]
        public void ClockEngine_Unsynced_ReturnsFalse()
        {
            var engine = new TimeClockEngine();

            bool ok = engine.TryGetUtcNow(10d, TimeSpan.Zero, out _);

            Assert.That(ok, Is.False);
            Assert.That(engine.IsAnchorValid, Is.False);
        }

        [Test]
        public void ClockEngine_ApplySync_CompensatesHalfRttAndAdvancesMonotonically()
        {
            var engine = new TimeClockEngine();
            DateTime serverUtc = new DateTime(2026, 12, 12, 14, 0, 0, DateTimeKind.Utc);
            DateTime deviceUtc = serverUtc.AddSeconds(-1);

            engine.ApplySync(
                serverUtc,
                roundTripMilliseconds: 200d,
                currentRealtimeSeconds: 100d,
                currentDeviceUtc: deviceUtc,
                tamperSkewThresholdSeconds: 120d,
                out DateTime compensatedUtc,
                out TimeSpan deviceOffset,
                out TimeTamperInfo? tamperInfo);

            // Half RTT = 100ms
            Assert.That(compensatedUtc, Is.EqualTo(serverUtc.AddMilliseconds(100)));
            Assert.That(deviceOffset.TotalMilliseconds, Is.EqualTo(1100d).Within(1d));
            Assert.That(tamperInfo, Is.Null);

            bool ok = engine.TryGetUtcNow(145.5d, TimeSpan.Zero, out DateTime laterUtc);
            Assert.That(ok, Is.True);
            Assert.That(laterUtc, Is.EqualTo(serverUtc.AddMilliseconds(100).AddSeconds(45.5d)));
        }

        [Test]
        public void ClockEngine_LargeDeviceSkewOnSync_ReportsTamper()
        {
            var engine = new TimeClockEngine();
            DateTime serverUtc = new DateTime(2026, 12, 12, 14, 0, 0, DateTimeKind.Utc);
            DateTime cheatedDeviceUtc = serverUtc.AddDays(1); // Player moved phone +1 day forward

            engine.ApplySync(
                serverUtc,
                roundTripMilliseconds: 50d,
                currentRealtimeSeconds: 10d,
                currentDeviceUtc: cheatedDeviceUtc,
                tamperSkewThresholdSeconds: 120d,
                out _,
                out TimeSpan offset,
                out TimeTamperInfo? tamperInfo);

            Assert.That(tamperInfo.HasValue, Is.True);
            Assert.That(tamperInfo.Value.Reason, Is.EqualTo(ETimeTamperReason.DeviceClockSkew));
            Assert.That(offset.TotalHours, Is.EqualTo(-24d).Within(0.01d));
        }

        [Test]
        public void ClockEngine_PauseWithOsSleepFreeze_InvalidatesAnchorAndRequestsResync()
        {
            var engine = new TimeClockEngine();
            DateTime serverUtc = new DateTime(2026, 12, 12, 14, 0, 0, DateTimeKind.Utc);

            engine.ApplySync(serverUtc, 40d, 100d, serverUtc, 120d, out _, out _, out _);
            engine.OnPaused(currentRealtimeSeconds: 110d, currentDeviceUtc: serverUtc.AddSeconds(10));

            // Simulate iOS deep sleep: 1 hour passed on wall clock, but realtimeSinceStartup only moved 2s
            engine.OnResumed(
                currentRealtimeSeconds: 112d,
                currentDeviceUtc: serverUtc.AddSeconds(10).AddHours(1),
                resumeCooldownSeconds: 5d,
                maxAllowedDriftSeconds: 2d,
                out bool anchorInvalidated,
                out bool shouldAutoResync);

            Assert.That(anchorInvalidated, Is.True);
            Assert.That(shouldAutoResync, Is.True);
            Assert.That(engine.IsAnchorValid, Is.False);
            Assert.That(engine.TryGetUtcNow(112d, TimeSpan.Zero, out _), Is.False);
        }

        [Test]
        public void ClockEngine_ShortPauseWithinDrift_KeepsAnchorValidAndRespectsCooldown()
        {
            var engine = new TimeClockEngine();
            DateTime serverUtc = new DateTime(2026, 12, 12, 14, 0, 0, DateTimeKind.Utc);

            engine.ApplySync(serverUtc, 40d, 100d, serverUtc, 120d, out _, out _, out _);
            engine.OnPaused(currentRealtimeSeconds: 110d, currentDeviceUtc: serverUtc.AddSeconds(10));

            // 3s pause (< 5s cooldown, zero drift)
            engine.OnResumed(
                currentRealtimeSeconds: 113d,
                currentDeviceUtc: serverUtc.AddSeconds(13),
                resumeCooldownSeconds: 5d,
                maxAllowedDriftSeconds: 2d,
                out bool anchorInvalidated,
                out bool shouldAutoResync);

            Assert.That(anchorInvalidated, Is.False);
            Assert.That(shouldAutoResync, Is.False);
            Assert.That(engine.IsAnchorValid, Is.True);

            // 10s pause (>= 5s cooldown, zero drift) -> anchor stays valid, auto re-sync requested
            engine.OnPaused(currentRealtimeSeconds: 120d, currentDeviceUtc: serverUtc.AddSeconds(20));
            engine.OnResumed(
                currentRealtimeSeconds: 130d,
                currentDeviceUtc: serverUtc.AddSeconds(30),
                resumeCooldownSeconds: 5d,
                maxAllowedDriftSeconds: 2d,
                out anchorInvalidated,
                out shouldAutoResync);

            Assert.That(anchorInvalidated, Is.False);
            Assert.That(shouldAutoResync, Is.True);
            Assert.That(engine.IsAnchorValid, Is.True);
        }

        [Test]
        public void ClockEngine_InSessionClockJump_DetectsOnceWithoutSpamming()
        {
            var engine = new TimeClockEngine();
            DateTime serverUtc = new DateTime(2026, 12, 12, 14, 0, 0, DateTimeKind.Utc);
            engine.ApplySync(serverUtc, 0d, 50d, serverUtc, 120d, out _, out _, out _);

            // Normal tick (+2s)
            bool jumpedNormal = engine.CheckInSessionClockJump(52d, serverUtc.AddSeconds(2), 120d, out _);
            Assert.That(jumpedNormal, Is.False);

            // User edits OS clock +3 hours while running
            bool jumpedCheat = engine.CheckInSessionClockJump(54d, serverUtc.AddSeconds(4).AddHours(3), 120d, out TimeTamperInfo info);
            Assert.That(jumpedCheat, Is.True);
            Assert.That(info.Reason, Is.EqualTo(ETimeTamperReason.DeviceClockJumped));

            // Next tick at new offset should NOT re-fire for the same jump
            bool jumpedAgain = engine.CheckInSessionClockJump(56d, serverUtc.AddSeconds(6).AddHours(3), 120d, out _);
            Assert.That(jumpedAgain, Is.False);
        }

        [Test]
        public void ClockEngine_DebugOffset_DoesNotPollutePersistedHighWaterMark()
        {
            var engine = new TimeClockEngine();
            DateTime serverUtc = new DateTime(2026, 12, 12, 14, 0, 0, DateTimeKind.Utc);
            engine.ApplySync(serverUtc, 0d, 10d, serverUtc, 120d, out _, out _, out _);

            long initialHighWater = engine.HighWaterUtcMs;

            bool ok = engine.TryGetUtcNow(15d, TimeSpan.FromDays(30), out DateTime simulatedUtc);
            Assert.That(ok, Is.True);
            Assert.That(simulatedUtc, Is.EqualTo(serverUtc.AddSeconds(5).AddDays(30)));
            Assert.That(engine.HighWaterUtcMs, Is.EqualTo(initialHighWater));
        }

        [Test]
        public void ClockEngine_ColdStartBackwardTamper_DetectsClockRewind()
        {
            var engine = new TimeClockEngine();
            DateTime lastTrusted = new DateTime(2026, 12, 12, 14, 0, 0, DateTimeKind.Utc);
            engine.SetPersistedHighWaterUtcMs(TimeUtility.ToUnixTimeMilliseconds(lastTrusted));

            bool detected = engine.CheckColdStartBackwardTamper(
                lastTrusted.AddHours(-2),
                toleranceSeconds: 120d,
                out TimeTamperInfo info);

            Assert.That(detected, Is.True);
            Assert.That(info.Reason, Is.EqualTo(ETimeTamperReason.ClockMovedBeforeLastTrustedTime));
            Assert.That(info.Offset, Is.EqualTo(TimeSpan.FromHours(2)));
        }

        // ------------------------------------------------------------------
        // TimeUtility Tests
        // ------------------------------------------------------------------

        [Test]
        public void TimeUtility_UnixRoundTrip_IsExact()
        {
            DateTime dt = new DateTime(2026, 12, 12, 14, 11, 42, 789, DateTimeKind.Utc);

            long ms = TimeUtility.ToUnixTimeMilliseconds(dt);
            long sec = TimeUtility.ToUnixTimeSeconds(dt);

            Assert.That(TimeUtility.FromUnixTimeMilliseconds(ms), Is.EqualTo(dt));
            Assert.That(TimeUtility.FromUnixTimeSeconds(sec), Is.EqualTo(new DateTime(2026, 12, 12, 14, 11, 42, DateTimeKind.Utc)));
        }

        [Test]
        public void TimeUtility_IdleElapsed_ClampsNegativeByDefault()
        {
            DateTime now = new DateTime(2026, 12, 12, 14, 0, 0, DateTimeKind.Utc);
            DateTime future = now.AddMinutes(30);

            Assert.That(TimeUtility.GetElapsed(future, now, clampNegativeToZero: true), Is.EqualTo(TimeSpan.Zero));
            Assert.That(TimeUtility.GetElapsed(future, now, clampNegativeToZero: false), Is.EqualTo(TimeSpan.FromMinutes(-30)));
            Assert.That(TimeUtility.GetElapsed(now.AddHours(-3), now), Is.EqualTo(TimeSpan.FromHours(3)));
        }

        [Test]
        public void TimeUtility_DailyHelpers_HandleUtcMidnightBoundaries()
        {
            DateTime beforeMidnight = new DateTime(2026, 12, 12, 23, 59, 50, DateTimeKind.Utc);
            DateTime afterMidnight = new DateTime(2026, 12, 13, 0, 0, 10, DateTimeKind.Utc);
            DateTime sameDayMorning = new DateTime(2026, 12, 12, 1, 0, 0, DateTimeKind.Utc);

            Assert.That(TimeUtility.IsSameUtcDay(sameDayMorning, beforeMidnight), Is.True);
            Assert.That(TimeUtility.IsSameUtcDay(beforeMidnight, afterMidnight), Is.False);
            Assert.That(TimeUtility.GetUtcDayDelta(beforeMidnight, afterMidnight), Is.EqualTo(1));
            Assert.That(TimeUtility.GetUtcDayDelta(sameDayMorning, beforeMidnight), Is.EqualTo(0));
            Assert.That(TimeUtility.GetNextUtcMidnight(beforeMidnight), Is.EqualTo(new DateTime(2026, 12, 13, 0, 0, 0, DateTimeKind.Utc)));
            Assert.That(TimeUtility.GetTimeUntilNextUtcMidnight(beforeMidnight), Is.EqualTo(TimeSpan.FromSeconds(10)));
        }
    }
}
