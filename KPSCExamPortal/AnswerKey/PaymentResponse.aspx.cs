using System;
using KPSCExamPortal.Security;
using System.Web;
using KPSCExamPortal.Payments;

namespace KPSCExamPortal.AnswerKey
{
    /// <summary>
    /// Landing page after SBI ePay (configured as both SuccessURL and FailureURL).
    ///
    /// The posted 'encData' only tells us which order came back. The outcome
    /// shown and recorded always comes from SBI ePay's status query, so a
    /// forged or replayed post cannot mark a payment as paid. SBI's own status
    /// and message in it are logged, and the message is shown when SBI did not
    /// report success, so a request SBI turned away says why.
    /// </summary>
    public partial class PaymentResponse : System.Web.UI.Page
    {
        protected void Page_Load(object sender, EventArgs e)
        {
            Response.Cache.SetCacheability(HttpCacheability.NoCache);
            Response.Cache.SetNoStore();

            SbiResult sbi = null;
            string status = null;

            try
            {
                // Junk posts are logged briefly and limited per address (PaymentCallback).
                sbi = PaymentCallback.ReadResponse(Context, "encData", "browser return", false);

                if (sbi != null)
                {
                    status = PaymentService.Verify(sbi.OrderNo);

                    // One line per return, with SBI's own status and message: when SBI
                    // turns a request away it says why only here.
                    PaymentCallback.LogCallback(Context, "browser return", sbi, status);
                }
            }
            catch (Exception ex)
            {
                AppLog.Error("Payment response could not be processed: " + ex);
            }

            if (status == null)
            {
                Show("&#9888;", "Payment Status",
                    "We could not read the payment response. If you completed a payment, " +
                    "log in and open File Answer Key Objection to check its status.", null);
                return;
            }

            PaymentInfo payment = PaymentService.Find(sbi.OrderNo);

            // SBI writes NA where it has no reference (it never took the payment).
            string reference = string.IsNullOrEmpty(payment.SbiReferenceNo) ||
                               string.Equals(payment.SbiReferenceNo, "NA", StringComparison.OrdinalIgnoreCase)
                ? payment.OrderNo
                : payment.SbiReferenceNo;

            // SBI's own message when it did not report success, for example
            // "User Cancel Transaction" or "Wrong Source URL". Shown as SBI's words;
            // the outcome itself still comes from the status query.
            string sbiMessage = PaymentCallback.SbiMessage(sbi);
            string sbiReply = sbiMessage.Length == 0 ||
                              string.Equals(sbi.RawStatus, "SUCCESS", StringComparison.OrdinalIgnoreCase)
                ? ""
                : " SBI ePay's reply: " + sbiMessage.TrimEnd('.') + ".";

            if (status == PaymentService.Success)
            {
                Show("&#9989;", "Payment Successful",
                    "Your payment of Rs. " + SbiEpay.FormatAmount(payment.Amount) +
                    " was received and your objections are submitted.", reference);
            }
            else if (status == PaymentService.Failed)
            {
                Show("&#10060;", "Payment Not Completed",
                    "The payment was not completed. Your objections are saved; " +
                    "open File Answer Key Objection and click Pay Now to pay again." + sbiReply, reference);

                lnkContinue.NavigateUrl = "~/AnswerKey/Objection.aspx";
            }
            else
            {
                Show("&#9203;", "Payment Being Verified",
                    "Your payment is not confirmed yet. Please do not pay again. " +
                    "Open File Answer Key Objection after some time to check the status." + sbiReply, reference);

                lnkContinue.NavigateUrl = "~/AnswerKey/Objection.aspx";
            }
        }

        private void Show(string icon, string heading, string message, string reference)
        {
            lblIcon.Text = icon;
            lblHeading.Text = heading;
            lblMessage.Text = HttpUtility.HtmlEncode(message);
            lblOrderNo.Text = string.IsNullOrEmpty(reference) ? "-" : HttpUtility.HtmlEncode(reference);
        }
    }
}
