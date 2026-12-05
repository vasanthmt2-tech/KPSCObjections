using System;
using System.Text.RegularExpressions;
using System.Web;
using KPSCExamPortal.Security;

namespace KPSCExamPortal.Payments
{
    /// <summary>
    /// Reads the order number from an SBI ePay callback (the browser return
    /// to PaymentResponse and the server push to PaymentPush.ashx).
    ///
    /// Both endpoints must accept posts from anyone, so junk posts are
    /// expected. A post that cannot be decrypted is logged as one WARN line
    /// (no stack trace), at most a few per address a minute, and an address
    /// that keeps sending them is refused with 429 for the rest of the minute.
    /// Only unreadable posts are counted: SBI's genuine posts always decrypt,
    /// so they are never limited.
    /// </summary>
    public static class PaymentCallback
    {
        private const string Bucket = "bad-payment-callback";

        /// <summary>Unreadable callbacks per address a minute that are logged.</summary>
        private const int LoggedPerMinute = 5;

        /// <summary>
        /// The order number in the posted field, or null when there is none,
        /// it cannot be read, or the address is refused for now.
        /// </summary>
        public static string ReadOrderNo(HttpContext context, string field, string source)
        {
            SbiResult response = ReadResponse(context, field, source, false);

            return response == null ? null : response.OrderNo;
        }

        /// <summary>
        /// The decrypted response in the posted field (its OrderNo trimmed and
        /// never empty), or null when there is none, it cannot be read, or the
        /// address is refused for now. When <paramref name="fieldRequired"/> is
        /// true, a post without the field counts as unreadable too.
        /// </summary>
        public static SbiResult ReadResponse(HttpContext context, string field, string source, bool fieldRequired)
        {
            string data = context.Request.Form[field];
            bool missing = string.IsNullOrWhiteSpace(data);

            if (missing && !fieldRequired)
                return null;

            string ip = RequestThrottle.ClientIp(context);
            int limit = RequestThrottle.Setting("BadPaymentCallbacksPerIpPerMinute", 20);

            if (RequestThrottle.Count(Bucket, ip) >= limit)
            {
                Refuse(context);
                return null;
            }

            string reason;

            if (missing)
            {
                reason = "no " + field;
            }
            else
            {
                try
                {
                    SbiResult response = SbiEpay.ParseEncryptedResponse(data);

                    if (!string.IsNullOrWhiteSpace(response.OrderNo))
                    {
                        response.OrderNo = response.OrderNo.Trim();
                        return response;
                    }

                    reason = "no order number";
                }
                catch (Exception ex)
                {
                    reason = ex.GetType().Name;
                }
            }

            bool firstRejection;
            bool allowed = RequestThrottle.Allow(Bucket, ip, limit, TimeSpan.FromMinutes(1), out firstRejection);
            int count = RequestThrottle.Count(Bucket, ip);

            if (count <= LoggedPerMinute)
            {
                AppLog.Write("WARN", "Unreadable SBI ePay " + source + " from " + ip + " (" + reason + "); ignored." +
                    (count == LoggedPerMinute ? " Further ones from this address are not logged this minute." : ""));
            }

            // The limit is reached: later posts from this address are refused
            // above, before any work, for the rest of the minute.
            if (count == limit)
            {
                AppLog.Write("WARN", "Too many unreadable SBI ePay callbacks (" + limit + " in a minute) from " +
                             ip + "; further ones refused for the rest of the minute.");
            }

            if (!allowed)
                Refuse(context);

            return null;
        }

        /// <summary>
        /// Writes one INFO line for a callback that could be read: the order, the
        /// sender's address, SBI's own status and message, and the payment's status
        /// after the status query. Never the payload. When SBI turns a request
        /// away (for example "Wrong Source URL"), this line is where its reason shows.
        /// </summary>
        public static void LogCallback(HttpContext context, string source, SbiResult response, string status)
        {
            string sbiStatus = ForLog(response.RawStatus);
            string reason = SbiMessage(response);

            AppLog.Write("INFO", "SBI ePay " + source + " for order " + ForLog(response.OrderNo) +
                " from " + RequestThrottle.ClientIp(context) +
                " (SBI says " + (sbiStatus.Length == 0 ? "no status" : sbiStatus) +
                (reason.Length == 0 ? "" : ": " + reason) + "): " + Outcome(status));
        }

        /// <summary>SBI's message in a callback (the Reason field), or "" when there is none.</summary>
        public static string SbiMessage(SbiResult response)
        {
            string reason = ForLog(response.Reason, 120);

            return string.Equals(reason, "NA", StringComparison.OrdinalIgnoreCase) ? "" : reason;
        }

        private static string Outcome(string status)
        {
            if (status == null)
                return "no such order in the portal; ignored.";

            if (status == PaymentService.Pending)
                return "payment still PENDING (the status query did not confirm it).";

            return "payment now " + status + ".";
        }

        /// <summary>
        /// A value from a callback made safe for one log line: no control
        /// characters (no line breaks), at most <paramref name="max"/> characters.
        /// </summary>
        public static string ForLog(string value, int max = 40)
        {
            string text = Regex.Replace(value ?? "", @"\p{C}", " ").Trim();

            return text.Length > max ? text.Substring(0, max) + "..." : text;
        }

        private static void Refuse(HttpContext context)
        {
            context.Response.StatusCode = 429;
            context.Response.TrySkipIisCustomErrors = true;
            context.Response.AppendHeader("Retry-After", "60");
        }
    }
}
