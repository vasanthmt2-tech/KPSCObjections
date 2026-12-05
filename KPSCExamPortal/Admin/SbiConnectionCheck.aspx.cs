using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Configuration;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web;
using Microsoft.Win32;
using KPSCExamPortal.Payments;
using KPSCExamPortal.Security;

namespace KPSCExamPortal.Admin
{
    /// <summary>
    /// Admin page that tests, from the web server itself, the connection the portal
    /// uses for SBI ePay's status query: DNS, TCP 443, TLS 1.2 and TLS 1.3 handshakes,
    /// the Windows cipher-suite and protocol policy, the proxy, and the status query
    /// through the portal's own code. For servers where no shell is available.
    /// Read-only: it pays nothing and changes nothing; each run is audited.
    ///
    /// The handshakes accept SBI's certificate by the same rules as the portal's own
    /// calls (valid chain and name; revocation only if
    /// ServicePointManager.CheckCertificateRevocationList is on, which it is not by
    /// default). Whether the certificate authority can be asked about revocation is
    /// shown as a separate information row, since the portal does not need it.
    /// </summary>
    public partial class SbiConnectionCheck : AdminPage
    {
        private const int TimeoutMs = 15000;

        /// <summary>Longest the page waits for the certificate revocation row.</summary>
        private const int RevocationWaitMs = 4000;

        /// <summary>Wait for each CRL / OCSP address while checking revocation.</summary>
        private const int RevocationUrlTimeoutMs = 3000;
        private const int Port = 443;

        // TLS 1.2 cipher suites SBI ePay accepts (checked 5-Dec-2026); TLS 1.3 is also accepted.
        private static readonly string[] SbiTls12Suites =
        {
            "TLS_ECDHE_RSA_WITH_AES_256_GCM_SHA384",
            "TLS_ECDHE_RSA_WITH_AES_128_GCM_SHA256"
        };

        private static readonly Regex OrderPattern = new Regex(@"^K\d{19}$", RegexOptions.CultureInvariant);

        private sealed class Row
        {
            public string Check;
            public bool? Ok;     // null: information only
            public string Result;
        }

        protected void Page_Load(object sender, EventArgs e)
        {
        }

        protected void btnRun_Click(object sender, EventArgs e)
        {
            lblError.Text = "";

            string orderNo = (txtOrderNo.Text ?? "").Trim().ToUpperInvariant();

            if (orderNo.Length > 0 && !OrderPattern.IsMatch(orderNo))
            {
                lblError.Text = "An order number is K followed by 19 digits, for example K2612051318337389835.";
                pnlResult.Visible = false;
                return;
            }

            Uri statusUrl;

            try
            {
                statusUrl = new Uri(ConfigurationManager.AppSettings["SBIDoubleVerificationUrl"] ?? "");
            }
            catch (UriFormatException)
            {
                lblError.Text = "SBIDoubleVerificationUrl in Web.config is not a valid address.";
                pnlResult.Visible = false;
                return;
            }

            string host = statusUrl.Host;
            List<Row> rows = new List<Row>();

            rows.Add(Info("This server", Environment.OSVersion.VersionString + " (" + OsName() + "), .NET CLR " +
                Environment.Version + ", app pool account " + AppPoolAccount()));
            rows.Add(Info("Portal TLS setting", ServicePointManager.SecurityProtocol.ToString() +
                (ServicePointManager.SecurityProtocol == SecurityProtocolType.SystemDefault
                    ? " (Windows chooses: TLS 1.3 or 1.2)" : "")));
            rows.Add(ProxyCheck(statusUrl));
            rows.Add(ProtocolPolicy("TLS 1.2"));
            rows.Add(ProtocolPolicy("TLS 1.3"));
            rows.Add(CipherPolicy());

            IPAddress[] addresses;
            Row dns = DnsCheck(host, out addresses);
            rows.Add(dns);

            bool tcpOk = false, tls12Ok = false, tls13Ok = false, queryOk = false;

            if (addresses != null && addresses.Length > 0)
            {
                Row tcp = TcpCheck(host, addresses[0]);
                rows.Add(tcp);
                tcpOk = tcp.Ok == true;

                if (tcpOk)
                {
                    X509Certificate2Collection certificates = null;
                    Row t12 = TlsCheck("TLS 1.2 handshake", host, addresses[0], SslProtocols.Tls12, ref certificates);
                    Row t13 = TlsCheck("TLS 1.3 handshake", host, addresses[0], (SslProtocols)OutboundTls.Tls13, ref certificates);
                    rows.Add(t12);
                    rows.Add(t13);
                    rows.Add(RevocationCheck(certificates));
                    tls12Ok = t12.Ok == true;
                    tls13Ok = t13.Ok == true;
                }
            }

            Row query = StatusQueryCheck(orderNo);
            rows.Add(query);
            queryOk = query.Ok == true;

            string summary = Summary(dns.Ok == true, tcpOk, tls12Ok, tls13Ok, queryOk, host);

            litSummary.Text = summary;
            divSummary.Attributes["class"] = "alert mb-3 " + (queryOk ? "alert-success" : "alert-danger");
            litTable.Text = Render(rows);
            pnlResult.Visible = true;

            AdminAudit.Record(Context, AdminAudit.SbiConnectionCheck,
                (orderNo.Length > 0 ? "Order " + orderNo + ": " : "") + summary);
        }

        // ---------------------------------------------------------------
        // Checks
        // ---------------------------------------------------------------

        private static Row ProxyCheck(Uri url)
        {
            try
            {
                IWebProxy proxy = WebRequest.DefaultWebProxy;

                if (proxy == null || proxy.IsBypassed(url))
                    return Info("Proxy", "None: the portal connects to SBI directly.");

                return Info("Proxy", "The portal connects through " + proxy.GetProxy(url) +
                    ". The handshake checks below connect directly, so they can fail while the status query works.");
            }
            catch (Exception ex)
            {
                return Info("Proxy", "Could not be read: " + Describe(ex));
            }
        }

        private static Row ProtocolPolicy(string protocol)
        {
            string path = @"SYSTEM\CurrentControlSet\Control\SecurityProviders\SCHANNEL\Protocols\" + protocol + @"\Client";

            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(path))
                {
                    if (key == null)
                        return Info(protocol + " (Windows setting)", "Not configured: Windows default (on).");

                    object enabled = key.GetValue("Enabled");
                    object disabledByDefault = key.GetValue("DisabledByDefault");
                    bool off = (enabled is int && (int)enabled == 0) ||
                               (disabledByDefault is int && (int)disabledByDefault == 1);

                    return new Row
                    {
                        Check = protocol + " (Windows setting)",
                        Ok = !off,
                        Result = (off ? "Switched OFF for outgoing connections" : "On") +
                                 " (Enabled=" + (enabled ?? "not set") + ", DisabledByDefault=" + (disabledByDefault ?? "not set") + ")."
                    };
                }
            }
            catch (Exception ex)
            {
                return Info(protocol + " (Windows setting)", "Could not be read: " + Describe(ex));
            }
        }

        private static Row CipherPolicy()
        {
            const string path = @"SOFTWARE\Policies\Microsoft\Cryptography\Configuration\SSL\00010002";

            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(path))
                {
                    object value = key == null ? null : key.GetValue("Functions");

                    if (value == null)
                        return Info("Cipher suite policy", "No group policy list: Windows defaults, which include the suites SBI needs.");

                    string list = value is string[] ? string.Join(",", (string[])value) : value.ToString();
                    List<string> missing = new List<string>();

                    foreach (string suite in SbiTls12Suites)
                    {
                        if (list.IndexOf(suite, StringComparison.OrdinalIgnoreCase) < 0)
                            missing.Add(suite);
                    }

                    return new Row
                    {
                        Check = "Cipher suite policy",
                        Ok = missing.Count < SbiTls12Suites.Length,
                        Result = missing.Count == 0
                            ? "Group policy list includes the TLS 1.2 suites SBI accepts."
                            : "Group policy list is missing " + string.Join(" and ", missing) +
                              (missing.Count == SbiTls12Suites.Length ? " (none of the TLS 1.2 suites SBI accepts)." : ".")
                    };
                }
            }
            catch (Exception ex)
            {
                return Info("Cipher suite policy", "Could not be read: " + Describe(ex));
            }
        }

        private static Row DnsCheck(string host, out IPAddress[] addresses)
        {
            addresses = null;

            try
            {
                addresses = Dns.GetHostAddresses(host);
                List<string> list = new List<string>();

                foreach (IPAddress a in addresses)
                    list.Add(a.ToString());

                return new Row { Check = "Name lookup (DNS)", Ok = addresses.Length > 0, Result = host + " = " + string.Join(", ", list) };
            }
            catch (Exception ex)
            {
                return new Row { Check = "Name lookup (DNS)", Ok = false, Result = host + ": " + Describe(ex) };
            }
        }

        private static Row TcpCheck(string host, IPAddress address)
        {
            string label = "Network connection (port " + Port + ")";

            try
            {
                using (TcpClient tcp = Connect(address))
                {
                    if (tcp == null)
                        return new Row { Check = label, Ok = false, Result = "No answer from " + address + " within " + TimeoutMs / 1000 + " s: the connection is blocked or dropped on the way." };

                    return new Row { Check = label, Ok = true, Result = "Connected to " + host + " (" + address + ")." };
                }
            }
            catch (Exception ex)
            {
                return new Row { Check = label, Ok = false, Result = Describe(ex) };
            }
        }

        /// <summary>
        /// One handshake that accepts SBI's certificate by the portal's own rules:
        /// no certificate errors (trusted chain, right name), and revocation checked
        /// only when the portal checks it. The certificates SBI sent (its own first,
        /// then the chain) are passed back for the revocation row.
        /// </summary>
        private static Row TlsCheck(string label, string host, IPAddress address, SslProtocols protocols,
                                    ref X509Certificate2Collection serverCertificates)
        {
            SslPolicyErrors errors = SslPolicyErrors.None;
            string chainProblems = "";
            X509Certificate2Collection received = null;

            // The decision the portal's own HTTPS calls make (they set no validation
            // callback): the certificate is accepted only when Windows finds no error.
            RemoteCertificateValidationCallback validate = (sender, certificate, chain, policyErrors) =>
            {
                errors = policyErrors;

                if (certificate != null)
                {
                    received = new X509Certificate2Collection(new X509Certificate2(certificate.GetRawCertData()));

                    if (chain != null)
                    {
                        for (int i = 1; i < chain.ChainElements.Count; i++)
                            received.Add(new X509Certificate2(chain.ChainElements[i].Certificate.RawData));
                    }
                }

                if (chain != null)
                    chainProblems = ChainProblems(chain);

                return policyErrors == SslPolicyErrors.None;
            };

            try
            {
                using (TcpClient tcp = Connect(address))
                {
                    if (tcp == null)
                        return new Row { Check = label, Ok = false, Result = "No network connection within " + TimeoutMs / 1000 + " s." };

                    using (SslStream ssl = new SslStream(tcp.GetStream(), false, validate))
                    {
                        ssl.ReadTimeout = TimeoutMs;
                        ssl.WriteTimeout = TimeoutMs;
                        ssl.AuthenticateAsClient(host, null, protocols, ServicePointManager.CheckCertificateRevocationList);

                        X509Certificate remote = ssl.RemoteCertificate;

                        return new Row
                        {
                            Check = label,
                            Ok = true,
                            Result = "Works: " + ProtocolName(ssl.SslProtocol) + ", " + ssl.CipherAlgorithm + " " + ssl.CipherStrength +
                                     "-bit, key exchange " + KeyExchangeName(ssl.KeyExchangeAlgorithm) +
                                     (remote == null ? "." : "; certificate " + CommonName(remote.Subject) +
                                                             ", issued by " + CommonName(remote.Issuer) + ".")
                        };
                    }
                }
            }
            catch (Exception ex)
            {
                if (errors != SslPolicyErrors.None)
                    return new Row { Check = label, Ok = false, Result = CertificateProblem(host, errors, chainProblems, received) };

                return new Row { Check = label, Ok = false, Result = Describe(ex) };
            }
            finally
            {
                if (serverCertificates == null && received != null)
                    serverCertificates = received;
            }
        }

        /// <summary>Why SBI's certificate was refused, in the words an admin can pass on.</summary>
        private static string CertificateProblem(string host, SslPolicyErrors errors, string chainProblems,
                                                 X509Certificate2Collection received)
        {
            List<string> reasons = new List<string>();

            if ((errors & SslPolicyErrors.RemoteCertificateNotAvailable) != 0)
                reasons.Add("no certificate was sent");

            if ((errors & SslPolicyErrors.RemoteCertificateNameMismatch) != 0)
                reasons.Add("it is not issued for " + host);

            if ((errors & SslPolicyErrors.RemoteCertificateChainErrors) != 0)
                reasons.Add("its chain is not trusted" + (chainProblems.Length > 0 ? " (" + chainProblems + ")" : ""));

            string text = "SBI's certificate was not accepted: " + string.Join("; ", reasons) + ".";

            if (received != null && received.Count > 0)
            {
                X509Certificate2 leaf = received[0];
                text += " Certificate " + CommonName(leaf.Subject) + ", issued by " + CommonName(leaf.Issuer) +
                        ", valid until " + leaf.NotAfter.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture) + ".";
            }

            return text + " SBI's own certificate is issued by DigiCert (checked 5-Dec-2026). If this one is issued " +
                   "by someone else, a firewall or proxy is inspecting HTTPS and putting its own certificate in " +
                   "place of SBI's: ask the data centre to exclude " + host + " from SSL inspection.";
        }

        /// <summary>
        /// Asks the certificate authority (CRL / OCSP) whether SBI's certificate is
        /// revoked. Information only: like .NET by default, the portal's own calls do
        /// not check revocation, so a server that cannot reach the certificate
        /// authority still checks payments. Only a certificate found revoked is a problem.
        /// </summary>
        private static Row RevocationCheck(X509Certificate2Collection serverCertificates)
        {
            const string label = "Certificate revocation (not used by the portal)";

            if (serverCertificates == null || serverCertificates.Count == 0)
                return Info(label, "Not checked: no certificate was received from SBI.");

            string servers = RevocationServers(serverCertificates);
            string unreachable = "this server cannot reach the certificate authority's revocation servers" +
                (servers.Length > 0 ? " (" + servers + ", port 80)" : "") +
                ", most likely blocked by the data-centre firewall. The portal does not need this check. " +
                "To make it work, ask the data centre to allow outgoing HTTP to those addresses.";

            // Where the firewall drops traffic to the certificate authority, Windows
            // waits for each CRL / OCSP address in turn (30-40 s in all). The page
            // waits RevocationWaitMs at most; a check still running then finishes in
            // the background, each address limited to RevocationUrlTimeoutMs.
            Task<Row> check = Task.Run(() => BuildRevocationRow(label, serverCertificates, unreachable));

            if (check.Wait(RevocationWaitMs))
                return check.Result;

            return Info(label, "Could not be checked (no answer within " + RevocationWaitMs / 1000 + " s): " + unreachable);
        }

        private static Row BuildRevocationRow(string label, X509Certificate2Collection serverCertificates, string unreachable)
        {
            try
            {
                using (X509Chain chain = new X509Chain())
                {
                    chain.ChainPolicy.RevocationMode = X509RevocationMode.Online;
                    chain.ChainPolicy.RevocationFlag = X509RevocationFlag.ExcludeRoot;
                    chain.ChainPolicy.UrlRetrievalTimeout = TimeSpan.FromMilliseconds(RevocationUrlTimeoutMs);

                    for (int i = 1; i < serverCertificates.Count; i++)
                        chain.ChainPolicy.ExtraStore.Add(serverCertificates[i]);

                    if (chain.Build(serverCertificates[0]))
                    {
                        return new Row
                        {
                            Check = label,
                            Ok = true,
                            Result = "The certificate authority confirms SBI's certificate is not revoked."
                        };
                    }

                    X509ChainStatusFlags found = chain.ChainStatus.Aggregate(
                        X509ChainStatusFlags.NoError, (all, s) => all | s.Status);
                    string problems = ChainProblems(chain);

                    if ((found & X509ChainStatusFlags.Revoked) != 0)
                    {
                        return new Row
                        {
                            Check = label,
                            Ok = false,
                            Result = "SBI's certificate is revoked (" + problems + "). Tell SBI ePay support."
                        };
                    }

                    const X509ChainStatusFlags unknown =
                        X509ChainStatusFlags.RevocationStatusUnknown | X509ChainStatusFlags.OfflineRevocation;

                    if ((found & ~unknown) == 0)
                        return Info(label, "Could not be checked (" + problems + "): " + unreachable);

                    return Info(label, "Not confirmed: " + problems + ". The handshake rows show whether the portal accepts the certificate.");
                }
            }
            catch (Exception ex)
            {
                return Info(label, "Could not be checked: " + Describe(ex));
            }
        }

        /// <summary>The chain's problems, for example "RevocationStatusUnknown, OfflineRevocation".</summary>
        private static string ChainProblems(X509Chain chain)
        {
            return string.Join(", ", chain.ChainStatus.Select(s => s.Status.ToString()).Distinct());
        }

        /// <summary>Host names of the CRL and OCSP / issuer addresses in the certificates (the root excluded).</summary>
        private static string RevocationServers(X509Certificate2Collection certificates)
        {
            List<string> hosts = new List<string>();

            foreach (X509Certificate2 cert in certificates)
            {
                // A self-signed certificate is the root: its revocation is not checked.
                if (cert.Subject == cert.Issuer)
                    continue;

                foreach (X509Extension extension in cert.Extensions)
                {
                    string oid = extension.Oid == null ? "" : extension.Oid.Value;

                    // 2.5.29.31: CRL distribution points; 1.3.6.1.5.5.7.1.1: authority information access.
                    if (oid != "2.5.29.31" && oid != "1.3.6.1.5.5.7.1.1")
                        continue;

                    foreach (Match m in Regex.Matches(extension.Format(false), @"https?://[^\s,]+"))
                    {
                        Uri uri;

                        if (Uri.TryCreate(m.Value, UriKind.Absolute, out uri) && !hosts.Contains(uri.Host))
                            hosts.Add(uri.Host);
                    }
                }
            }

            return string.Join(", ", hosts);
        }

        private static string CommonName(string distinguishedName)
        {
            Match cn = Regex.Match(distinguishedName ?? "", @"CN=([^,]+)");

            return cn.Success ? cn.Groups[1].Value.Trim() : distinguishedName;
        }

        private static Row StatusQueryCheck(string orderNo)
        {
            const string label = "Status query (the portal's own code)";
            string order = orderNo.Length > 0 ? orderNo : "K" + new string('0', 19);
            decimal amount = 0;

            try
            {
                PaymentInfo payment = orderNo.Length > 0 ? PaymentService.Find(orderNo) : null;
                amount = payment != null ? payment.Amount : ObjectionRules.Fee;

                SbiResult result = SbiEpay.QueryStatus(order, amount);

                return new Row
                {
                    Check = label,
                    Ok = true,
                    Result = "SBI answered for " + order + ": " + result.Raw
                };
            }
            catch (Exception ex)
            {
                return new Row { Check = label, Ok = false, Result = "For " + order + ": " + Describe(ex) };
            }
        }

        // ---------------------------------------------------------------
        // Helpers
        // ---------------------------------------------------------------

        /// <summary>A connected client, or null when there is no answer within the timeout.</summary>
        private static TcpClient Connect(IPAddress address)
        {
            TcpClient tcp = new TcpClient(address.AddressFamily);

            try
            {
                IAsyncResult connect = tcp.BeginConnect(address, Port, null, null);

                if (!connect.AsyncWaitHandle.WaitOne(TimeoutMs))
                {
                    tcp.Close();
                    return null;
                }

                tcp.EndConnect(connect);
                tcp.ReceiveTimeout = TimeoutMs;
                tcp.SendTimeout = TimeoutMs;
                return tcp;
            }
            catch
            {
                tcp.Close();
                throw;
            }
        }

        private static string Summary(bool dnsOk, bool tcpOk, bool tls12Ok, bool tls13Ok, bool queryOk, string host)
        {
            if (queryOk)
                return "The server can reach SBI ePay: payments can be checked. (A FAIL or \"No Records Found\" " +
                       "in SBI's answer is about the order, not the connection.)";

            if (!dnsOk)
                return "The server cannot look up " + host + ". Ask the data centre to allow DNS lookups for it, or to set its DNS server.";

            if (!tcpOk)
                return "The server cannot open a connection to " + host + " on port " + Port +
                       ". Ask the data centre to allow outgoing HTTPS (port 443) from this server to " + host + ".";

            if (!tls12Ok && !tls13Ok)
                return "The connection opens but the secure (TLS) handshake fails. Most likely a data-centre " +
                       "firewall or proxy inspecting HTTPS, or Windows TLS settings: see the rows marked Problem.";

            return "The secure connection works, but the status query fails: see its row. If a proxy is listed, " +
                   "the data centre must allow " + host + " through it.";
        }

        private static string Render(List<Row> rows)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("<table class=\"table table-sm table-bordered align-middle\"><thead><tr>")
              .Append("<th style=\"width:22%\">Check</th><th style=\"width:10%\">Status</th><th>Result</th>")
              .Append("</tr></thead><tbody>");

            foreach (Row r in rows)
            {
                string status = r.Ok == null ? "<span class=\"text-muted\">Info</span>"
                              : r.Ok == true ? "<span class=\"text-success fw-bold\">OK</span>"
                              : "<span class=\"text-danger fw-bold\">Problem</span>";

                sb.Append("<tr><td>").Append(HttpUtility.HtmlEncode(r.Check)).Append("</td><td>")
                  .Append(status).Append("</td><td style=\"word-break:break-word\">")
                  .Append(HttpUtility.HtmlEncode(r.Result)).Append("</td></tr>");
            }

            return sb.Append("</tbody></table>").ToString();
        }

        /// <summary>Messages of the whole exception chain, with socket and Windows error codes.</summary>
        private static string Describe(Exception ex)
        {
            List<string> parts = new List<string>();

            for (Exception e = ex; e != null; e = e.InnerException)
            {
                string part = e.GetType().Name + ": " + e.Message;

                SocketException se = e as SocketException;
                if (se != null)
                    part += " [socket error " + se.SocketErrorCode + "]";
                else
                {
                    Win32Exception we = e as Win32Exception;
                    if (we != null)
                        part += " [Windows error 0x" + we.NativeErrorCode.ToString("X8", CultureInfo.InvariantCulture) + "]";
                }

                WebException web = e as WebException;
                if (web != null)
                    part += " [" + web.Status + "]";

                parts.Add(part);
            }

            return string.Join(" -> ", parts);
        }

        private static string ProtocolName(SslProtocols p)
        {
            return (int)p == OutboundTls.Tls13 ? "TLS 1.3" : p == SslProtocols.Tls12 ? "TLS 1.2" : p.ToString();
        }

        private static string KeyExchangeName(ExchangeAlgorithmType t)
        {
            switch ((int)t)
            {
                case 44550: return "ECDHE";
                case 43522: return "DHE";
                case 0: return "(part of the TLS 1.3 suite)";
                default: return t.ToString();
            }
        }

        private static string OsName()
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    return key == null ? "?" : key.GetValue("ProductName") + " build " + key.GetValue("CurrentBuild");
                }
            }
            catch
            {
                return "?";
            }
        }

        private static string AppPoolAccount()
        {
            try
            {
                return WindowsIdentity.GetCurrent().Name;
            }
            catch
            {
                return "?";
            }
        }

        private static Row Info(string check, string result)
        {
            return new Row { Check = check, Ok = null, Result = result };
        }
    }
}
