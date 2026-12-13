using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Ared.Core.TimeManager.Core
{
    /// <summary>
    /// Pure C# parser for Cloudflare Worker JSON payloads, Cloudflare /cdn-cgi/trace responses,
    /// and HTTP Date response headers. Rejects malformed or out-of-range timestamps.
    /// </summary>
    public static class TimeResponseParser
    {
        public static readonly DateTime MinValidUtc = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        public static readonly DateTime MaxValidUtc = new DateTime(2100, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        private const decimal MillisecondThreshold = 100_000_000_000m; // ~year 5138 in seconds, year 1973 in ms

        private static readonly Regex JsonMsFieldRegex = new Regex(
            "\"(?:unixMs|utcMs|timestampMs|timeMs|epochMs|ms)\"\\s*:\\s*\"?([0-9]+(?:\\.[0-9]+)?)\"?",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

        private static readonly Regex JsonSecFieldRegex = new Regex(
            "\"(?:unixSeconds|unixTime|unix|timestamp|ts|epoch)\"\\s*:\\s*\"?([0-9]+(?:\\.[0-9]+)?)\"?",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

        private static readonly Regex JsonIsoFieldRegex = new Regex(
            "\"(?:iso|utc|utcIso|datetime|date|time)\"\\s*:\\s*\"([^\"]+)\"",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

        /// <summary>
        /// Parses a response body according to endpoint type, falling back to the HTTP Date response header
        /// if the response body cannot be parsed.
        /// </summary>
        public static bool TryParseResponse(
            string responseBody,
            string httpDateHeader,
            bool isTraceEndpoint,
            out DateTime utcTime,
            out bool usedDateHeaderFallback)
        {
            usedDateHeaderFallback = false;

            if (isTraceEndpoint)
            {
                if (TryParseCloudflareTrace(responseBody, out utcTime))
                    return true;
            }
            else
            {
                if (TryParseWorkerResponse(responseBody, out utcTime))
                    return true;
            }

            if (TryParseHttpDateHeader(httpDateHeader, out utcTime))
            {
                usedDateHeaderFallback = true;
                return true;
            }

            utcTime = default;
            return false;
        }

        /// <summary>
        /// Parses Cloudflare's /cdn-cgi/trace plain-text key-value body by extracting the `ts=` field.
        /// </summary>
        public static bool TryParseCloudflareTrace(string body, out DateTime utcTime)
        {
            utcTime = default;
            if (string.IsNullOrWhiteSpace(body))
                return false;

            string trimmedBody = body.TrimStart();
            if (trimmedBody.StartsWith("<", StringComparison.Ordinal))
                return false;

            string[] lines = body.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length <= 3)
                    continue;

                if (line.StartsWith("ts=", StringComparison.OrdinalIgnoreCase))
                {
                    string rawValue = line.Substring(3).Trim();
                    return TryParseUnixSecondsDecimal(rawValue, out utcTime);
                }
            }

            return false;
        }

        /// <summary>
        /// Parses a Cloudflare Worker response body. Supports JSON objects (`unixMs`, `unixSeconds`, `timestamp`,
        /// `iso`, `utc`), bare Unix timestamps (seconds or milliseconds), plain ISO-8601 strings, or trace `ts=`.
        /// </summary>
        public static bool TryParseWorkerResponse(string body, out DateTime utcTime)
        {
            utcTime = default;
            if (string.IsNullOrWhiteSpace(body))
                return false;

            string trimmed = body.Trim();

            // Reject HTML error pages (e.g. 404/502/522 markup)
            if (trimmed.StartsWith("<", StringComparison.Ordinal))
                return false;

            // 1. JSON payload
            if (trimmed.StartsWith("{", StringComparison.Ordinal) && trimmed.EndsWith("}", StringComparison.Ordinal))
            {
                Match msMatch = JsonMsFieldRegex.Match(trimmed);
                if (msMatch.Success && TryParseUnixMillisecondsDecimal(msMatch.Groups[1].Value, out utcTime))
                    return true;

                Match secMatch = JsonSecFieldRegex.Match(trimmed);
                if (secMatch.Success && TryParseUnixAutoDecimal(secMatch.Groups[1].Value, out utcTime))
                    return true;

                Match isoMatch = JsonIsoFieldRegex.Match(trimmed);
                if (isoMatch.Success && TryParseIsoString(isoMatch.Groups[1].Value, out utcTime))
                    return true;

                return false;
            }

            // 2. Trace format returned directly from Worker
            if (TryParseCloudflareTrace(trimmed, out utcTime))
                return true;

            // 3. Bare numeric Unix timestamp (ms or seconds)
            if (TryParseUnixAutoDecimal(trimmed, out utcTime))
                return true;

            // 4. Bare ISO-8601 string
            if (TryParseIsoString(trimmed, out utcTime))
                return true;

            return false;
        }

        /// <summary>
        /// Parses a standard HTTP `Date` header (RFC 1123 / IMF-fixdate, e.g. "Sat, 12 Dec 2026 14:11:42 GMT").
        /// </summary>
        public static bool TryParseHttpDateHeader(string dateHeader, out DateTime utcTime)
        {
            utcTime = default;
            if (string.IsNullOrWhiteSpace(dateHeader))
                return false;

            string trimmed = dateHeader.Trim();
            if (DateTimeOffset.TryParseExact(
                    trimmed,
                    "r",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                    out DateTimeOffset exactDto))
            {
                DateTime candidate = exactDto.UtcDateTime;
                if (IsInValidRange(candidate))
                {
                    utcTime = candidate;
                    return true;
                }
            }

            if (DateTimeOffset.TryParse(
                    trimmed,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                    out DateTimeOffset dto))
            {
                DateTime candidate = dto.UtcDateTime;
                if (IsInValidRange(candidate))
                {
                    utcTime = candidate;
                    return true;
                }
            }

            return false;
        }

        public static bool IsInValidRange(DateTime utcTime)
        {
            DateTime normalized = TimeUtility.EnsureUtc(utcTime);
            return normalized >= MinValidUtc && normalized <= MaxValidUtc;
        }

        private static bool TryParseUnixAutoDecimal(string raw, out DateTime utcTime)
        {
            utcTime = default;
            if (!decimal.TryParse(raw, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal value))
                return false;

            return value >= MillisecondThreshold
                ? TryFromUnixMilliseconds(value, out utcTime)
                : TryFromUnixSeconds(value, out utcTime);
        }

        private static bool TryParseUnixSecondsDecimal(string raw, out DateTime utcTime)
        {
            utcTime = default;
            if (!decimal.TryParse(raw, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal seconds))
                return false;

            return TryFromUnixSeconds(seconds, out utcTime);
        }

        private static bool TryParseUnixMillisecondsDecimal(string raw, out DateTime utcTime)
        {
            utcTime = default;
            if (!decimal.TryParse(raw, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal milliseconds))
                return false;

            return TryFromUnixMilliseconds(milliseconds, out utcTime);
        }

        private static bool TryFromUnixSeconds(decimal seconds, out DateTime utcTime)
        {
            utcTime = default;
            if (seconds <= 0m)
                return false;

            try
            {
                long ticks = (long)decimal.Round(seconds * TimeSpan.TicksPerSecond, 0, MidpointRounding.AwayFromZero);
                DateTime candidate = new DateTime(TimeUtility.UnixEpoch.Ticks + ticks, DateTimeKind.Utc);
                if (!IsInValidRange(candidate))
                    return false;

                utcTime = candidate;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool TryFromUnixMilliseconds(decimal milliseconds, out DateTime utcTime)
        {
            utcTime = default;
            if (milliseconds <= 0m)
                return false;

            try
            {
                long ticks = (long)decimal.Round(milliseconds * TimeSpan.TicksPerMillisecond, 0, MidpointRounding.AwayFromZero);
                DateTime candidate = new DateTime(TimeUtility.UnixEpoch.Ticks + ticks, DateTimeKind.Utc);
                if (!IsInValidRange(candidate))
                    return false;

                utcTime = candidate;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool TryParseIsoString(string raw, out DateTime utcTime)
        {
            utcTime = default;
            if (string.IsNullOrWhiteSpace(raw))
                return false;

            string trimmed = raw.Trim();
            // Require basic ISO date shape to avoid accepting arbitrary numbers/words
            if (trimmed.IndexOf('-') < 0 || trimmed.IndexOf(':') < 0)
                return false;

            if (DateTimeOffset.TryParse(
                    trimmed,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                    out DateTimeOffset dto))
            {
                DateTime candidate = dto.UtcDateTime;
                if (IsInValidRange(candidate))
                {
                    utcTime = candidate;
                    return true;
                }
            }

            return false;
        }
    }
}
