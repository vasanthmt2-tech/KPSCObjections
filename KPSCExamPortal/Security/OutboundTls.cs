using System.Net;

namespace KPSCExamPortal.Security
{
    /// <summary>
    /// TLS versions for the portal's own HTTPS calls (SBI ePay status query, SMS gateway).
    ///
    /// The portal targets .NET 4.8, where the default is SystemDefault: Windows picks the
    /// version (TLS 1.3 or 1.2 on Windows Server 2022). Setting SecurityProtocol to Tls12,
    /// or OR-ing Tls12 into SystemDefault (which is 0), would allow TLS 1.2 only, for the
    /// whole application. SBI ePay accepts TLS 1.3, and TLS 1.2 only with
    /// ECDHE-RSA-AES-GCM cipher suites, so TLS 1.3 must stay available.
    /// </summary>
    public static class OutboundTls
    {
        /// <summary>SslProtocols / SecurityProtocolType value of TLS 1.3 (named only in newer frameworks).</summary>
        public const int Tls13 = 12288;

        public static void Ensure()
        {
            SecurityProtocolType current = ServicePointManager.SecurityProtocol;

            if (current == SecurityProtocolType.SystemDefault)
                return;

            // Someone set explicit versions: keep them and add TLS 1.2 and 1.3.
            ServicePointManager.SecurityProtocol =
                current | SecurityProtocolType.Tls12 | (SecurityProtocolType)Tls13;
        }
    }
}
