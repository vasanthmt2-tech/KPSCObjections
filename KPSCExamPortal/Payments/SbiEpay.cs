using System;
using System.Configuration;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Web;
using KPSCExamPortal.Security;

namespace KPSCExamPortal.Payments
{
    public enum SbiStatus
    {
        Success,
        Failed,
        Pending,
        NotFound,
        Unknown
    }

    /// <summary>A transaction outcome reported by SBI ePay.</summary>
    public class SbiResult
    {
        public SbiStatus Status = SbiStatus.Unknown;
        public string RawStatus;
        public string OrderNo;
        public string Atrn;
        public decimal? Amount;
        public string PayMode;
        public string MerchantId;
        public string Reason;
        public DateTime? TransactionDate;
        public string Raw;

        /// <summary>
        /// True when this reply is SBI's own record of the given order: it names
        /// the order number, the merchant ID and the amount, and gives the time
        /// SBI received the request. A status query that SBI refuses or cannot
        /// answer carries no such record.
        /// </summary>
        public bool IsRecordOf(string orderNo, decimal amount, string merchantId)
        {
            return string.Equals(OrderNo, orderNo, StringComparison.Ordinal)
                && string.Equals(MerchantId, merchantId, StringComparison.Ordinal)
                && Amount == amount
                && TransactionDate.HasValue;
        }

        /// <summary>
        /// True when a FAIL from the status query does not describe a real
        /// transaction: SBI refused or could not answer the query itself (for
        /// example "Wrong Source" when the request does not come from a
        /// registered server), or the reply carries no transaction reference
        /// (ATRN). Such a reply says nothing about whether the candidate paid,
        /// so it must not mark the payment as failed. (PaymentService.Verify
        /// first checks <see cref="IsRecordOf"/>: a FAIL that is SBI's record
        /// of the order is a real outcome even without an ATRN.)
        /// </summary>
        public bool IsQueryRefusal
        {
            get
            {
                if (Status != SbiStatus.Failed)
                    return false;

                string atrn = (Atrn ?? "").Trim();

                if (atrn.Length == 0 || atrn.Equals("NA", StringComparison.OrdinalIgnoreCase))
                    return true;

                string reason = (Reason ?? "").ToUpperInvariant();

                foreach (string marker in QueryErrorMarkers)
                {
                    if (reason.Contains(marker))
                        return true;
                }

                return false;
            }
        }

        /// <summary>Reasons SBI gives when it rejects the status query rather than reporting a payment.</summary>
        private static readonly string[] QueryErrorMarkers =
        {
            "WRONG SOURCE", "INVALID REQUEST", "INVALID MERCHANT", "UNAUTHORI", "NOT AUTHORI",
            "ACCESS DENIED", "NOT ALLOWED", "NOT WHITELISTED", "INVALID IP"
        };
    }

    /// <summary>
    /// SBI ePay aggregator-hosted integration, per Merchant Integration Guide 2.3.7.
    /// Encryption: see Encrypt / Decrypt below (not the .NET test kit's AES256.cs).
    /// </summary>
    public static class SbiEpay
    {
        private const int HttpTimeoutMs = 20000;

        public static string MerchantId { get { return Setting("SBIMerchantId"); } }
        public static string PaymentUrl { get { return Setting("SBIPaymentUrl"); } }

        // ---------------------------------------------------------------
        // Request
        // ---------------------------------------------------------------

        /// <summary>20 characters: K + yyMMddHHmmss + 7 random digits.</summary>
        public static string NewOrderNo()
        {
            byte[] bytes = new byte[4];

            using (RandomNumberGenerator rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(bytes);
            }

            int random = BitConverter.ToInt32(bytes, 0) & 0x7fffffff;

            return "K" + DateTime.Now.ToString("yyMMddHHmmss", CultureInfo.InvariantCulture)
                + (random % 10000000).ToString("D7", CultureInfo.InvariantCulture);
        }

        public static string FormatAmount(decimal amount)
        {
            return amount.ToString("0.##", CultureInfo.InvariantCulture);
        }

        /// <summary>The encrypted 'EncryptTrans' value posted to SBI ePay.</summary>
        public static string BuildEncryptedRequest(string orderNo, decimal amount, string customerId)
        {
            // Merchant ID|Operating Mode|Country|Currency|Amount|Other Details|Success URL|
            // Fail URL|Aggregator ID|Order Number|Customer ID|Paymode|Access Medium|Transaction Source
            string plain = string.Join("|",
                MerchantId,
                Setting("SBIOperatingMode"),
                Setting("SBICountry"),
                Setting("SBICurrency"),
                FormatAmount(amount),
                "NA",
                Setting("SuccessURL"),
                Setting("FailureURL"),
                Setting("SBIAggregatorId"),
                orderNo,
                customerId,
                Setting("SBIPayMode"),
                Setting("SBIAccessMedium"),
                Setting("SBITransactionSource"));

            return Encrypt(plain);
        }

        // ---------------------------------------------------------------
        // Browser / push response
        // ---------------------------------------------------------------

        /// <summary>
        /// Decrypts and parses 'encData' (browser) or 'pushRespData' (server push):
        /// Order No|ATRN|Status|Amount|Currency|Pay Mode|Other Details|Reason|Bank Code|
        /// Bank Ref|Transaction Date|Country|CIN|Merchant ID|...
        /// The result is a hint only; the payment is confirmed with QueryStatus.
        /// </summary>
        public static SbiResult ParseEncryptedResponse(string encrypted)
        {
            string plain = Decrypt(encrypted);
            string[] f = plain.Split('|');

            SbiResult r = new SbiResult { Raw = plain };

            r.OrderNo = Field(f, 0);
            r.Atrn = Field(f, 1);
            r.RawStatus = Field(f, 2);
            r.Status = MapStatus(r.RawStatus);
            r.Amount = ParseAmount(Field(f, 3));
            r.PayMode = Field(f, 5);
            r.Reason = Field(f, 7);
            r.TransactionDate = ParseDate(Field(f, 10));
            r.MerchantId = Field(f, 13);

            return r;
        }

        // ---------------------------------------------------------------
        // Double verification (status query)
        // ---------------------------------------------------------------

        /// <summary>Asks SBI ePay for the authoritative status of an order.</summary>
        public static SbiResult QueryStatus(string orderNo, decimal amount)
        {
            OutboundTls.Ensure();

            // queryRequest = ATRN(optional)|Merchant ID|Merchant Order Number|Amount
            string body =
                "queryRequest=" + HttpUtility.UrlEncode("|" + MerchantId + "|" + orderNo + "|" + FormatAmount(amount)) +
                "&aggregatorId=" + HttpUtility.UrlEncode(Setting("SBIAggregatorId")) +
                "&merchantId=" + HttpUtility.UrlEncode(MerchantId);

            byte[] data = Encoding.ASCII.GetBytes(body);

            HttpWebRequest request =
                (HttpWebRequest)WebRequest.Create(Setting("SBIDoubleVerificationUrl"));

            request.Method = "POST";
            request.ContentType = "application/x-www-form-urlencoded";
            request.ContentLength = data.Length;
            request.Timeout = HttpTimeoutMs;
            request.ReadWriteTimeout = HttpTimeoutMs;

            using (Stream stream = request.GetRequestStream())
            {
                stream.Write(data, 0, data.Length);
            }

            using (WebResponse response = request.GetResponse())
            using (StreamReader reader = new StreamReader(response.GetResponseStream()))
            {
                return ParseStatusQueryResponse(reader.ReadToEnd());
            }
        }

        /// <summary>
        /// Merchant ID|ATRN|Status|Country|Currency|Other Details|Order No|Amount|
        /// Status Description|Bank Code|Bank Ref|Transaction Date|Pay Mode|CIN|...
        /// </summary>
        public static SbiResult ParseStatusQueryResponse(string raw)
        {
            raw = (raw ?? "").Trim();

            SbiResult r = new SbiResult { Raw = raw };
            string[] f = raw.Split('|');

            if (f.Length >= 9)
            {
                r.MerchantId = Field(f, 0);
                r.Atrn = Field(f, 1);
                r.RawStatus = Field(f, 2);
                r.OrderNo = Field(f, 6);
                r.Amount = ParseAmount(Field(f, 7));
                r.Reason = Field(f, 8);
                r.TransactionDate = ParseDate(Field(f, 11));
                r.PayMode = Field(f, 12);
                r.Status = MapStatus(r.RawStatus);
            }

            // Short or irregular replies (for example when nothing is found):
            // look for a "no records" marker anywhere in the reply.
            if (r.Status == SbiStatus.Unknown
                && raw.IndexOf("NO RECORD", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                r.RawStatus = "NO RECORDS FOUND";
                r.Status = SbiStatus.NotFound;
            }

            return r;
        }

        /// <summary>
        /// SBI statuses: SUCCESS, FAIL, PENDING, ABORT, NO RECORDS FOUND, EXPIRED,
        /// CANCELLED, REFUND, BOOKED and INPROGRESS.
        /// </summary>
        public static SbiStatus MapStatus(string status)
        {
            switch ((status ?? "").Trim().ToUpperInvariant())
            {
                case "SUCCESS":
                    return SbiStatus.Success;

                case "FAIL":
                case "FAILED":
                case "ABORT":
                case "EXPIRED":
                case "CANCELLED":
                case "REFUND":
                    return SbiStatus.Failed;

                case "PENDING":
                case "BOOKED":
                case "INPROGRESS":
                case "IN PROGRESS":
                    return SbiStatus.Pending;

                case "NO RECORDS FOUND":
                case "NO RECORD FOUND":
                    return SbiStatus.NotFound;

                default:
                    return SbiStatus.Unknown;
            }
        }

        // ---------------------------------------------------------------
        // Encryption
        // ---------------------------------------------------------------

        // SBIEncryptionKey is the original Merchant Encryption Key (MEK): base64 text of a
        // 16-byte AES-128 key. (SBI's merchant panel shows it encrypted; "Steps to get the
        // merchant encryption key" decrypts that with SBI's key-encryption key.)
        //
        // SBI ePay production reads requests encrypted with AES-128-ECB, PKCS7 padding,
        // key = the base64-decoded MEK, sent as base64. Checked 5-Dec-2026 for merchant
        // 1002198: that request was accepted, while the .NET kit's AES256.cs method (CBC,
        // key and IV = first 16 characters of the key text) got "No Valid User Session".

        /// <summary>Encrypts a request packet for SBI ePay.</summary>
        public static string Encrypt(string plain)
        {
            using (Aes aes = NewAes())
            using (ICryptoTransform t = aes.CreateEncryptor())
            {
                byte[] bytes = Encoding.UTF8.GetBytes(plain);
                return Convert.ToBase64String(t.TransformFinalBlock(bytes, 0, bytes.Length));
            }
        }

        /// <summary>
        /// Decrypts a reply from SBI ePay. Replies are expected in the same format as requests;
        /// as that has not yet been seen from production, the kit's AES256.cs format is
        /// accepted too, and a log line says which one was used.
        /// </summary>
        public static string Decrypt(string encrypted)
        {
            byte[] data = Convert.FromBase64String((encrypted ?? "").Trim());

            try
            {
                using (Aes aes = NewAes())
                using (ICryptoTransform t = aes.CreateDecryptor())
                {
                    return Encoding.UTF8.GetString(t.TransformFinalBlock(data, 0, data.Length));
                }
            }
            catch (CryptographicException)
            {
                string plain = new AES256().Decrypt(Convert.ToBase64String(data), EncryptionKey());
                AppLog.Write("INFO", "SBI ePay reply was in the kit's AES256.cs format (CBC), not ECB.");
                return plain;
            }
        }

        private static Aes NewAes()
        {
            byte[] key;

            try
            {
                key = Convert.FromBase64String(EncryptionKey());
            }
            catch (FormatException)
            {
                throw new ConfigurationErrorsException(
                    "SBIEncryptionKey must be the original Merchant Encryption Key (base64 text).");
            }

            if (key.Length != 16 && key.Length != 24 && key.Length != 32)
            {
                throw new ConfigurationErrorsException(
                    "SBIEncryptionKey must be the original Merchant Encryption Key: base64 text of a " +
                    "16-byte key (24 characters). The key shown on SBI's 'View / Display Merchant Key' " +
                    "page is the encrypted form; see SBI's 'Steps to get the merchant encryption key'.");
            }

            Aes aes = Aes.Create();
            aes.Mode = CipherMode.ECB;
            aes.Padding = PaddingMode.PKCS7;
            aes.Key = key;
            return aes;
        }

        // ---------------------------------------------------------------
        // Helpers
        // ---------------------------------------------------------------

        private static string EncryptionKey()
        {
            string key = ConfigurationManager.AppSettings["SBIEncryptionKey"];

            if (string.IsNullOrWhiteSpace(key) || key.StartsWith("YOUR_", StringComparison.OrdinalIgnoreCase)
                || key == "CHANGE_ME")
            {
                throw new ConfigurationErrorsException(
                    "SBIEncryptionKey is not set in appSettings.secrets.config.");
            }

            return key.Trim();
        }

        private static string Setting(string key)
        {
            string value = ConfigurationManager.AppSettings[key];

            if (string.IsNullOrWhiteSpace(value))
                throw new ConfigurationErrorsException("App setting '" + key + "' is not set.");

            return value.Trim();
        }

        private static string Field(string[] fields, int index)
        {
            return index < fields.Length ? fields[index].Trim() : "";
        }

        private static decimal? ParseAmount(string value)
        {
            decimal amount;

            return decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out amount)
                ? amount
                : (decimal?)null;
        }

        private static DateTime? ParseDate(string value)
        {
            DateTime date;

            return DateTime.TryParseExact(value, "yyyy-MM-dd HH:mm:ss",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out date)
                ? date
                : (DateTime?)null;
        }
    }
}
