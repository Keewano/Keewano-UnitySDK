
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Threading;

namespace Keewano.Internal
{
#pragma warning disable S1118

    internal enum SendResult
    {
        Accepted,
        Rejected, //Any non-2xx other than 429/503; retried later
        Unreachable, //No HTTP response at all
        Throttled, //429 or 503: the batch is fine, but nothing should be sent for the carried wait
    }

    internal class KNetwork
    {
        private const string SDK_VERSION = "Unity/1.3.0";

        internal const int MIN_RETRY_AFTER_MS = 1_000;
        internal const int MAX_RETRY_AFTER_MS = 300_000;
        internal const double RETRY_AFTER_JITTER = 0.2;

        //Jitter only spreads retries out, so a non-cryptographic generator is enough. Send thread only.
        static readonly Random m_jitterRandom = new Random(); // NOSONAR

        static readonly HttpClient m_client;
        static readonly MediaTypeHeaderValue m_contentTypeHeader;

        static KNetwork()
        {
            m_client = new HttpClient();
#if KEEWANO_TEST_ENDPOINT
            //Used for internal testing
            m_client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Environment.GetEnvironmentVariable("KEEWANO_AUTH_BEARER"));
#endif
            m_contentTypeHeader = new MediaTypeHeaderValue("application/octet-stream");
        }

#if UNITY_EDITOR
        static void logActionableError(Uri endpoint, HttpStatusCode? statusCode)
        {
            if (endpoint.Scheme != "https")
                UnityEngine.Debug.LogError($"[Keewano] Invalid endpoint '{endpoint}'. Please make sure the KEEWANO_TEST_ENDPOINT environment variable is set correctly.");
            else if (statusCode == HttpStatusCode.Forbidden || statusCode == HttpStatusCode.Unauthorized)
                UnityEngine.Debug.LogError("[Keewano] Access denied. Please verify that the correct API key is configured in Edit > Project Settings > Keewano.");
        }
#endif

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool HttpResponseNeedThrottle(HttpStatusCode statusCode)
        {
            //The gateway answers its rate limits with 429, and the ingress sheds load with 503
            return (int)statusCode == 429 || (int)statusCode == 503;
        }

        //throttleWaitMs is set only for Throttled, and is 0 when the response had no usable Retry-After
        public static SendResult SendBatch(Uri endpoint, string appSecret, KBatch batch, string testUser, out int throttleWaitMs, CancellationToken ct)
        {
            throttleWaitMs = 0;
            try
            {
                batch.Data.Position = 0;
                batch.Data.LeaveOpen = true;

                StreamContent ctx = new StreamContent(batch.Data);
                ctx.Headers.ContentType = m_contentTypeHeader;
                ctx.Headers.Add("K-InstallId", batch.InstallId.ToString());
                ctx.Headers.Add("K-Uid", batch.UserId.ToString());
                ctx.Headers.Add("K-DS", batch.DataSessionId.ToString());
                ctx.Headers.Add("K-Batch", batch.BatchNum.ToString());
                ctx.Headers.Add("K-BatchStartTime", batch.BatchStartTime.ToString());
                ctx.Headers.Add("K-BatchEndTime", batch.BatchEndTime.ToString());
                ctx.Headers.Add("K-BatchVersion", batch.BatchVersion.ToString());
                ctx.Headers.Add("K-CustomEventHash", batch.CustomEventsVersion.ToString());

                if (testUser != null)
                    ctx.Headers.Add("K-Tester", testUser);

                ctx.Headers.Add("K-Token", appSecret);
                ctx.Headers.Add("K-SDK", SDK_VERSION);

                HttpRequestMessage req = new HttpRequestMessage()
                {
                    Method = HttpMethod.Post,
                    RequestUri = endpoint,
                    Content = ctx
                };

                HttpResponseMessage reply = m_client.SendAsync(req, ct).Result;
                batch.Data.LeaveOpen = false;

                if (reply.IsSuccessStatusCode)
                    return SendResult.Accepted;

                if (HttpResponseNeedThrottle(reply.StatusCode))
                {
                    string retryAfter = getRetryAfter(reply);
                    throttleWaitMs = computeThrottleWaitMs(retryAfter);
#if UNITY_EDITOR
                    UnityEngine.Debug.Log($"[KeewanoSDK] Ingress throttled batch {batch.BatchNum} with status {(int)reply.StatusCode} (Retry-After {retryAfter}).");
#endif
                    return SendResult.Throttled;
                }
#if UNITY_EDITOR
                logActionableError(endpoint, reply.StatusCode);
#endif
                return SendResult.Rejected;
            }
            catch
            {
                batch.Data.LeaveOpen = false;
#if UNITY_EDITOR
                logActionableError(endpoint, null);
#endif
                return SendResult.Unreachable;
            }
        }

        static string getRetryAfter(HttpResponseMessage reply)
        {
            if (!reply.Headers.TryGetValues("Retry-After", out IEnumerable<string> values))
                return null;

            using (IEnumerator<string> e = values.GetEnumerator())
                return e.MoveNext() ? e.Current : null;
        }

        //Delta-seconds clamped to MIN..MAX_RETRY_AFTER_MS, stretched by jitter (0..RETRY_AFTER_JITTER).
        //30 s, without jitter, for a missing header; the MIN_RETRY_AFTER_MS minimum for an HTTP date or anything else
        //that is not ASCII digits.
        internal static int computeThrottleWaitMs(string header)
        {
            if (string.IsNullOrEmpty(header))
                return 30_000;

            const int maxSeconds = MAX_RETRY_AFTER_MS / 1000;

            //Skip surrounding whitespace by index instead of Trim(), which allocates
            int start = 0;
            int end = header.Length;
            while (start < end && char.IsWhiteSpace(header[start]))
                ++start;
            while (end > start && char.IsWhiteSpace(header[end - 1]))
                --end;

            int seconds = 0;
            for (int i = start; i < end; ++i)
            {
                char c = header[i];
                //ASCII digits only: no sign, date, decimal point or other scripts' digits
                if (c < '0' || c > '9')
                {
                    seconds = 0;
                    break;
                }

                //Stop accumulating once past the cap: the value stays small, so it cannot overflow
                if (seconds <= maxSeconds)
                    seconds = seconds * 10 + (c - '0');
            }

            if (seconds > maxSeconds)
                seconds = maxSeconds;

            int waitMs = Math.Max(seconds * 1000, MIN_RETRY_AFTER_MS);
            double jitter = m_jitterRandom.NextDouble() * RETRY_AFTER_JITTER;
            return (int)(waitMs * (1 + jitter));
        }

        //throttleWaitMs is set (never 0) for a 429/503, carrying its Retry-After wait as in SendBatch
        public static bool GetCustomEventIds(Uri endpoint, string appSecret, uint ceVersion, out bool needToRegister, out int throttleWaitMs, CancellationToken ct)
        {
            needToRegister = false;
            throttleWaitMs = 0;

            try
            {
                HttpRequestMessage req = new HttpRequestMessage()
                {
                    Method = HttpMethod.Get,
                    RequestUri = endpoint
                };

                req.Headers.Add("K-Token", appSecret);
                req.Headers.Add("K-CustomEventHash", ceVersion.ToString());
                req.Headers.Add("K-SDK", SDK_VERSION);

                HttpResponseMessage reply = m_client.SendAsync(req, ct).Result;
                if (HttpResponseNeedThrottle(reply.StatusCode))
                {
                    throttleWaitMs = computeThrottleWaitMs(getRetryAfter(reply));
                    return false;
                }

                switch (reply.StatusCode)
                {
                    case HttpStatusCode.OK:
                        return true;
                    case HttpStatusCode.NoContent:
                        needToRegister = true;
                        return false;
                    default:
#if UNITY_EDITOR
                        logActionableError(endpoint, reply.StatusCode);
#endif
                        return false;
                }
            }
            catch
            {
#if UNITY_EDITOR
                logActionableError(endpoint, null);
#endif
                return false;
            }
        }

        //Accepted on 200/201; the other results and throttleWaitMs mean what they mean for SendBatch
        public static SendResult RegisterCustomEvents(Uri endpoint, string appSecret, CustomEventSet ceSet, out int throttleWaitMs, CancellationToken ct)
        {
            throttleWaitMs = 0;
            try
            {
                HttpRequestMessage req = new HttpRequestMessage()
                {
                    Method = HttpMethod.Post,
                    RequestUri = endpoint,
                    Content = new ByteArrayContent(ceSet.GzipData)
                };

                req.Headers.Add("K-Token", appSecret);
                req.Headers.Add("K-CustomEventHash", ceSet.Version.ToString());
                req.Headers.Add("K-CustomEventCount", ceSet.EventCount.ToString());
                req.Headers.Add("K-SDK", SDK_VERSION);

                req.Content.Headers.ContentEncoding.Add("gzip");
                req.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");

                HttpResponseMessage reply = m_client.SendAsync(req, ct).Result;
                if (reply.StatusCode == HttpStatusCode.OK || reply.StatusCode == HttpStatusCode.Created)
                    return SendResult.Accepted;

                if (HttpResponseNeedThrottle(reply.StatusCode))
                {
                    throttleWaitMs = computeThrottleWaitMs(getRetryAfter(reply));
                    return SendResult.Throttled;
                }
#if UNITY_EDITOR
                logActionableError(endpoint, reply.StatusCode);
#endif
                return SendResult.Rejected;
            }
            catch
            {
#if UNITY_EDITOR
                logActionableError(endpoint, null);
#endif
                return SendResult.Unreachable;
            }
        }
    }
}

