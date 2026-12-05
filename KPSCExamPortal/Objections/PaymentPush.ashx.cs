using System;
using KPSCExamPortal.Security;
using System.Web;
using KPSCExamPortal.Payments;

namespace KPSCExamPortal.Objections
{
    /// <summary>
    /// SBI ePay server-to-server "push response" endpoint. Give SBI this URL
    /// for whitelisting; it must be reachable over HTTPS.
    ///
    /// SBI posts pushRespData (encrypted), merchIdVal and Bank_Code. As with
    /// the browser return, the push only identifies the order; the outcome is
    /// taken from the status query.
    ///
    /// Every push that can be read is logged as one INFO line (order number,
    /// sender's address, SBI's status and message, and the payment's status
    /// afterwards), so App_Data\logs shows whether SBI's pushes arrive.
    /// </summary>
    public class PaymentPush : IHttpHandler
    {
        public bool IsReusable { get { return true; } }

        public void ProcessRequest(HttpContext context)
        {
            SbiResult push = null;

            try
            {
                // Junk posts, and posts without pushRespData, are logged briefly
                // and limited per address (PaymentCallback). A GET (someone
                // opening the address in a browser) is answered and not logged.
                bool isPost = string.Equals(context.Request.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase);

                push = PaymentCallback.ReadResponse(context, "pushRespData", "push", isPost);

                if (push != null)
                {
                    string status = PaymentService.Verify(push.OrderNo);

                    PaymentCallback.LogCallback(context, "push", push, status);
                }
            }
            catch (Exception ex)
            {
                AppLog.Error("SBI ePay push" + (push == null ? "" : " for order " + PaymentCallback.ForLog(push.OrderNo)) +
                             " could not be processed: " + ex);
            }

            context.Response.ContentType = "text/plain";
            context.Response.Write("OK");
        }
    }
}
