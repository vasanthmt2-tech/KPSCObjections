using KPSCExamPortal.DLL;
using KPSCExamPortal.Payments;
using KPSCExamPortal.Security;
using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web;
using System.Web.UI;
using System.Web.UI.WebControls;

namespace KPSCExamPortal.Admin.AnswerKey
{
    /// <summary>
    /// Admin view of the submitted (paid) key answer objections of active
    /// examinations (IsActive = 'Y'), one list per button: Objection Details (50 to a page, Excel of all), Question Wise
    /// Objections (count per master question, with its Excel and ZIP) and
    /// Candidate Wise Objections (everyone's, or one registration number's,
    /// with an Excel of that list).
    /// </summary>
    public partial class AdminObjection : KPSCExamPortal.Security.AdminPage
    {
        SqlHelper sh = new SqlHelper();
        protected void Page_Load(object sender, EventArgs e)
        {
            if (!IsPostBack)
            {
                //Databind();
            }
        }

        // Only objections whose payment is confirmed count as submitted, and
        // only those of active examinations (IsActive = 'Y') are shown: every
        // list, count and download on this page joins dbo.Exam that way. The
        // paper's name and the examination come from the candidate's own
        // examination: paper codes (P1, P2) repeat in every examination.
        private const string DetailsFrom = @"
            FROM dbo.Objections o
            INNER JOIN dbo.PaymentTransactions p ON p.PaymentId = o.PaymentId AND p.PaymentStatus = 'SUCCESS'
            INNER JOIN dbo.Candidates c ON c.RegNo = o.RegNo
            LEFT JOIN dbo.ObjectionsDocument d ON d.RegNo = o.RegNo AND d.PaperCode = o.PaperCode AND d.QuestionNo = o.QuestionNo
            INNER JOIN dbo.Exam e ON e.ExamCode = c.ExamCode AND e.IsActive = 'Y'
            LEFT JOIN dbo.Subject s ON s.PaperCode = o.PaperCode AND s.ExamCode = c.ExamCode";

        // QuestionNo is the number in the candidate's own version;
        // MasterQuestionNo is that question in the master key (MasterQuestionJoin).
        private static readonly string DetailsColumns = @"
            SELECT ISNULL(e.ExamDescription, c.ExamCode) AS ExamDesc,
                   o.PaperCode AS SubjectCode, s.SubjectDescription AS SubjectDesc, o.RegNo, o.VersionCode,
                   map.MasterQuestionNo, o.QuestionNo,
                   o.KeyAnswer, " + ObjectionRules.AnswerTextSql("o.ObjectionAnswer") + @" AS CandidateAnswer,
                   o.Remarks, d.FileName AS SupportingDocument,
                   ISNULL(p.SBIReferenceNo, p.MerchantOrderNo) AS TransactionID,
                   CONVERT(varchar(10), ISNULL(p.PaymentDate, p.CreatedDate), 103) AS SubmittedDate";

        // The master question of each objection, through its version's Set
        // column (Security\KeySets.cs), as Question Wise Objections counts it.
        // One map row per version question, so no objection is repeated; LEFT,
        // so an objection whose question is not in the key still shows (no
        // master number). Not needed to count the rows. Used by Objection
        // Details and Candidate Wise Objections (o = objection, c = candidate).
        private static readonly string MasterQuestionJoin = @"
            LEFT JOIN " + KeySets.MasterMapSql(null) + @" map
                ON map.ExamCode = c.ExamCode AND map.SubjectCode = o.PaperCode
               AND map.VersionCode = o.VersionCode AND map.VersionQuestionNo = o.QuestionNo";

        private const string DetailsOrder = " ORDER BY c.ExamCode, o.PaperCode, o.QuestionNo, o.RegNo";

        /// <summary>
        /// Shows one page (50 rows) of the objection details. Only that page is
        /// read and kept in the page's ViewState: with tens of thousands of
        /// objections the whole list made a 20 MB page that could not be
        /// posted back. The full list is in Download all as Excel.
        /// </summary>
        public void LoadObjectionDetails()
        {
            int total = Convert.ToInt32(sh.ExecuteScalar("SELECT COUNT(*) " + DetailsFrom));
            int pages = Math.Max(1, (total + gvObjections.PageSize - 1) / gvObjections.PageSize);

            if (gvObjections.PageIndex >= pages)
                gvObjections.PageIndex = pages - 1;

            int skip = gvObjections.PageIndex * gvObjections.PageSize;

            DataTable dt = sh.ExecuteDataTable(
                DetailsColumns + DetailsFrom + MasterQuestionJoin + DetailsOrder +
                " OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY",
                new SqlParameter("@Skip", SqlDbType.Int) { Value = skip },
                new SqlParameter("@Take", SqlDbType.Int) { Value = gvObjections.PageSize });

            gvObjections.VirtualItemCount = total;
            gvObjections.DataSource = dt;
            gvObjections.DataBind();

            lblDetailsCount.Text = HttpUtility.HtmlEncode(total == 0
                ? "No submitted objections."
                : total.ToString("N0") + " submitted objection" + (total == 1 ? "" : "s") +
                  (total > gvObjections.PageSize
                      ? ", showing " + (skip + 1).ToString("N0") + " to " + (skip + dt.Rows.Count).ToString("N0")
                      : "") + ".");
            btnDetailsExcel.Visible = total > 0;
        }

        protected void gvObjections_PageIndexChanging(object sender, GridViewPageEventArgs e)
        {
            gvObjections.PageIndex = e.NewPageIndex;
            LoadObjectionDetails();
            ShowView(lnkObjectionDetails);
        }

        /// <summary>Every submitted objection, all examinations, as one Excel file.</summary>
        protected void btnDetailsExcel_Click(object sender, EventArgs e)
        {
            DataTable dt = sh.ExecuteDataTable(DetailsColumns + DetailsFrom + MasterQuestionJoin + DetailsOrder);

            AdminAudit.Record(Context, AdminAudit.DownloadObjectionsExcel,
                "All objection details: " + dt.Rows.Count + " objections");

            string[] headers = { "Examination", "Paper", "Subject", "Reg. No.", "Version", "Master Q.No", "Candidate Q.No",
                                 "Key Answer", "Candidate Answer", "Remarks", "Document", "Transaction Id", "Submitted Date" };
            string[] columns = { "ExamDesc", "SubjectCode", "SubjectDesc", "RegNo", "VersionCode", "MasterQuestionNo", "QuestionNo",
                                 "KeyAnswer", "CandidateAnswer", "Remarks", "SupportingDocument", "TransactionID", "SubmittedDate" };

            SendExcel(dt, headers, columns, "ObjectionDetails_All");
        }

        /// <summary>
        /// Sends the rows as an .xlsx download named prefix_yyyyMMdd_HHmm.xlsx:
        /// one bold header row, then the given columns in order.
        /// </summary>
        private void SendExcel(DataTable dt, string[] headers, string[] columns, string fileNamePrefix)
        {
            using (ClosedXML.Excel.XLWorkbook workbook = new ClosedXML.Excel.XLWorkbook())
            using (MemoryStream ms = new MemoryStream())
            {
                ClosedXML.Excel.IXLWorksheet sheet = workbook.Worksheets.Add("Objections");

                for (int c = 0; c < headers.Length; c++)
                {
                    sheet.Cell(1, c + 1).SetValue(headers[c]);
                    sheet.Cell(1, c + 1).Style.Font.Bold = true;
                }

                // Every value is written as text, so nothing a candidate typed can run as a formula.
                for (int r = 0; r < dt.Rows.Count; r++)
                {
                    for (int c = 0; c < columns.Length; c++)
                        sheet.Cell(r + 2, c + 1).SetValue(Convert.ToString(dt.Rows[r][columns[c]]));
                }

                sheet.SheetView.FreezeRows(1);
                sheet.Columns().Width = 16;
                sheet.Column(Array.IndexOf(columns, "Remarks") + 1).Width = 60;

                workbook.SaveAs(ms);

                Response.Clear();
                Response.Buffer = true;
                Response.ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
                Response.AddHeader("Content-Disposition",
                    "attachment;filename=" + fileNamePrefix + "_" + DateTime.Now.ToString("yyyyMMdd_HHmm", System.Globalization.CultureInfo.InvariantCulture) + ".xlsx");
                Response.BinaryWrite(ms.ToArray());
                Response.Flush();

                // Stop the page's own HTML being appended to the downloaded file.
                Response.SuppressContent = true;
                Context.ApplicationInstance.CompleteRequest();
            }
        }

        private void BindObjectionSummary()
        {
            // One row per MASTER question. An objection stores the question
            // number as printed in the candidate's own version, so it is mapped
            // back through that version's Set column (Set1..Set12, see Security\KeySets.cs) to the master
            // question. The Excel and ZIP downloads below take this master
            // question number and apply the same mapping.
            // Grouped by examination too: paper codes and master question
            // numbers repeat in every examination.
            DataTable dt = sh.ExecuteDataTable(@"SELECT
    c.ExamCode,
    ISNULL(e.ExamDescription, c.ExamCode) AS ExamDesc,
    o.PaperCode AS SubjectCode,
    s.SubjectDescription AS SubjectDesc,
    ka.QuestionNo AS QuestionNo,
    COUNT(*) AS NoOfObjections

FROM dbo.Objections o

INNER JOIN dbo.PaymentTransactions p
    ON p.PaymentId = o.PaymentId
    AND p.PaymentStatus = 'SUCCESS'

INNER JOIN dbo.Candidates c
    ON c.RegNo = o.RegNo

INNER JOIN dbo.Exam e
    ON e.ExamCode = c.ExamCode
    AND e.IsActive = 'Y'

LEFT JOIN dbo.Subject s
    ON s.PaperCode = o.PaperCode
    AND s.ExamCode = c.ExamCode

-- Equality join on the key map (Security\KeySets.cs): a CASE over the Set
-- columns for every objection took about 15 seconds for 40,000 objections.
INNER JOIN (
    SELECT ExamCode, SubjectCode, VersionCode, VersionQuestionNo, MasterQuestionNo AS QuestionNo
    FROM " + KeySets.MasterMapSql(null) + @" map
) ka
    ON ka.ExamCode = c.ExamCode
    AND ka.SubjectCode = o.PaperCode
    AND ka.VersionCode = o.VersionCode
    AND ka.VersionQuestionNo = o.QuestionNo

GROUP BY
    c.ExamCode,
    e.ExamDescription,
    o.PaperCode,
    s.SubjectDescription,
    ka.QuestionNo

ORDER BY
    c.ExamCode,
    o.PaperCode,
    ka.QuestionNo;");

            gvObjectionSummary.DataSource = dt;
            gvObjectionSummary.DataBind();
        }
        private void DownloadObjectionDocuments(string examCode, string subjectCode, string questionNo)
        {

            //string connectionString = ConfigurationManager.ConnectionStrings["DefaultConnection"].ConnectionString;

            // Documents that could not be cleaned are left out and listed in the zip.
            List<string> skipped = new List<string>();

            using (MemoryStream ms = new MemoryStream())
            {
                using (ZipArchive zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
                {
                    using (SqlDataReader dr = sh.ExecuteDataReader(@"SELECT
    o.RegNo,
    o.PaperCode,
    o.VersionCode,
    o.QuestionNo AS CandidateQuestionNo,
    ka.QuestionNo AS MasterQuestionNo,
    o.KeyAnswer,
    o.ObjectionAnswer,
    d.FileName,
    d.ObjectionDocs
FROM dbo.Objections o
INNER JOIN dbo.PaymentTransactions p
    ON p.PaymentId = o.PaymentId
   AND p.PaymentStatus = 'SUCCESS'
INNER JOIN dbo.Candidates c
    ON c.RegNo = o.RegNo
INNER JOIN dbo.Exam e
    ON e.ExamCode = c.ExamCode
   AND e.IsActive = 'Y'
INNER JOIN dbo.KeyAnswers ka
    ON ka.ExamCode = c.ExamCode
   AND ka.SubjectCode = o.PaperCode
   AND ka.QuestionNo = @MasterQuestionNo
INNER JOIN dbo.ObjectionsDocument d
    ON d.RegNo = o.RegNo
   AND d.PaperCode = o.PaperCode
   AND d.QuestionNo = o.QuestionNo
WHERE o.PaperCode = @PaperCode
  AND c.ExamCode = @ExamCode
  AND o.QuestionNo =
      " + KeySets.QuestionColumnSql("ka", "o.VersionCode", true) + @"
ORDER BY o.VersionCode;",
                        new SqlParameter("@PaperCode", SqlDbType.VarChar, 5) { Value = subjectCode },
                        new SqlParameter("@MasterQuestionNo", SqlDbType.Int) { Value = Convert.ToInt32(questionNo) },
                        new SqlParameter("@ExamCode", SqlDbType.VarChar, 5) { Value = examCode }))
                        {       
                            int count = 0;

                            while (dr.Read())
                            {
                                if (dr["ObjectionDocs"] == DBNull.Value)
                                    continue;

                                byte[] pdfData;

                                try
                                {
                                    // Cleaned again here so files stored before
                                    // upload cleaning existed are safe to open too.
                                    pdfData = PdfSanitizer.Sanitize((byte[])dr["ObjectionDocs"]).Pdf;
                                }
                                catch (Exception ex)
                                {
                                    // Our own reasons (page limit, empty file) are safe to list;
                                    // anything else is logged and summarised.
                                    skipped.Add(dr["RegNo"] + " (" + (ex is InvalidDataException
                                        ? ex.Message
                                        : ErrorReport.Handle(ex, "Stored PDF of " + dr["RegNo"] + " could not be cleaned",
                                              "file is damaged or password-protected")) + ")");
                                    continue;
                                }

                                string fileName =
                                    dr["FileName"] == DBNull.Value ? "Objection_" + (++count) + ".pdf" : Path.GetFileName(dr["FileName"].ToString());

                                if (!fileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                                {
                                    fileName += ".pdf";
                                }

                                // Two candidates can upload files with the same name;
                                // the registration number keeps every entry distinct.
                                fileName = dr["RegNo"] + "_" + fileName;

                                ZipArchiveEntry entry = zip.CreateEntry(fileName);

                                using (Stream entryStream = entry.Open())
                                {
                                    entryStream.Write(pdfData, 0, pdfData.Length);
                                }
                                count++;
                            }
                        }

                    if (skipped.Count > 0)
                    {
                        ZipArchiveEntry note = zip.CreateEntry("NOT_INCLUDED.txt");

                        using (StreamWriter writer = new StreamWriter(note.Open()))
                        {
                            writer.WriteLine("These documents could not be checked for harmful content and were left out:");
                            foreach (string s in skipped)
                                writer.WriteLine(s);
                        }
                    }
                }

                if (ms.Length == 0)
                    return;

                Response.Clear();
                Response.ContentType = "application/zip";

                Response.AddHeader("Content-Disposition","attachment; filename=Exam" + examCode + "_Subject_" + subjectCode + "_Question_" + questionNo + ".zip");

                Response.BinaryWrite(ms.ToArray());
                Response.Flush();

                // Stop the page's own HTML being appended to the downloaded file.
                Response.SuppressContent = true;

                HttpContext.Current.ApplicationInstance.CompleteRequest();
            }
        }

        protected void lnkObjectionSummary_Click(object sender, EventArgs e)
        {
            ShowView(lnkObjectionSummary);
            BindObjectionSummary();
        }

        protected void lnkObjectionDetails_Click(object sender, EventArgs e)
        {
            ShowView(lnkObjectionDetails);
            LoadObjectionDetails();
        }

        protected void lnkCandidateObjections_Click(object sender, EventArgs e)
        {
            ShowView(lnkCandidateObjections);
            ShowAllCandidates();
        }

        /// <summary>Shows the list of the clicked button and marks that button as the active one.</summary>
        private void ShowView(LinkButton selected)
        {
            divObjectionDetails.Visible = selected == lnkObjectionDetails;
            divObjectionSummary.Visible = selected == lnkObjectionSummary;
            divCandidateObjections.Visible = selected == lnkCandidateObjections;

            foreach (LinkButton button in new[] { lnkObjectionDetails, lnkObjectionSummary, lnkCandidateObjections })
                button.CssClass = (button == selected ? "btn btn-primary" : "btn btn-outline-primary") + " me-2";
        }

        // ---------------------------------------------------------------
        // Candidate Wise Objections
        // ---------------------------------------------------------------

        // Only paid objections count as submitted: drafts (not paid) and those
        // whose payment is still being verified or failed are left out. Only
        // those of active examinations (the candidate's examination) are shown.
        private const string PaidActiveOnly =
            @" INNER JOIN dbo.PaymentTransactions p
                       ON p.PaymentId = o.PaymentId AND p.PaymentStatus = 'SUCCESS'
               INNER JOIN dbo.Candidates c ON c.RegNo = o.Regno
               INNER JOIN dbo.Exam e ON e.ExamCode = c.ExamCode AND e.IsActive = 'Y'";

        private static readonly Regex RegNoPattern = new Regex(@"^[A-Za-z0-9]{1,10}$");

        /// <summary>
        /// The registration number currently searched ("" = all). Kept in
        /// ViewState (signed and encrypted), so paging stays on the same search
        /// even if the box is edited without pressing Search.
        /// </summary>
        private string SearchedRegNo
        {
            get { return ViewState["SearchedRegNo"] as string ?? ""; }
            set { ViewState["SearchedRegNo"] = value; }
        }

        protected void btnSearch_Click(object sender, EventArgs e)
        {
            string regNo = txtRegNo.Text.Trim();

            if (regNo.Length == 0)
            {
                ShowAllCandidates();
                return;
            }

            if (!RegNoPattern.IsMatch(regNo))
            {
                ShowCandidateCount("Please enter a valid registration number (letters and digits only, up to 10).", false);
                txtRegNo.Focus();
                return;
            }

            SearchedRegNo = regNo;
            gvCandidateObjections.PageIndex = 0;
            BindCandidateObjections();

            // Looking up one candidate's objections is recorded; the full list is not.
            AdminAudit.Record(Context, AdminAudit.ViewCandidateObjections, "Reg No " + regNo);
        }

        protected void btnShowAll_Click(object sender, EventArgs e)
        {
            ShowAllCandidates();
        }

        protected void gvCandidateObjections_PageIndexChanging(object sender, GridViewPageEventArgs e)
        {
            gvCandidateObjections.PageIndex = e.NewPageIndex;
            BindCandidateObjections();
        }

        private void ShowAllCandidates()
        {
            txtRegNo.Text = "";
            SearchedRegNo = "";
            gvCandidateObjections.PageIndex = 0;
            BindCandidateObjections();
        }

        // Everyone's objections (@RegNo = '') or one candidate's, for the grid
        // and its Excel. QuestionNo is the candidate's version's number;
        // MasterQuestionNo is that question in the master key.
        private static readonly string CandidateSql =
            @"SELECT o.Regno, o.PaperCode, o.VersionCode, map.MasterQuestionNo, o.QuestionNo, o.KeyAnswer,
                     " + ObjectionRules.AnswerTextSql("o.ObjectionAnswer") + @" AS CandidateAnswer,
                     ISNULL(cat.CategoryDescription, CAST(o.CategoryCode AS varchar(10))) AS Category,
                     o.Remarks
              FROM dbo.Objections o" + PaidActiveOnly + @"
              LEFT JOIN dbo.Categories cat ON cat.CategoryCode = o.CategoryCode" + MasterQuestionJoin + @"
              WHERE @RegNo = '' OR o.Regno = @RegNo
              ORDER BY o.Regno, o.PaperCode, o.QuestionNo";

        private DataTable CandidateObjections(string regNo)
        {
            return sh.ExecuteDataTable(CandidateSql,
                new SqlParameter("@RegNo", SqlDbType.VarChar, 10) { Value = regNo });
        }

        private void BindCandidateObjections()
        {
            string regNo = SearchedRegNo;

            DataTable dt = CandidateObjections(regNo);

            gvCandidateObjections.DataSource = dt;
            gvCandidateObjections.DataBind();

            int objections = dt.Rows.Count;
            btnCandidateExcel.Visible = objections > 0;

            if (regNo.Length > 0)
            {
                ShowCandidateCount(objections == 0
                    ? "No submitted (paid) objections found for registration number " + regNo + "."
                    : "Registration number " + regNo + " has submitted " + Plural(objections, "objection") + ".",
                    objections > 0);
                return;
            }

            int candidates = 0;

            if (objections > 0)
            {
                candidates = Convert.ToInt32(sh.ExecuteScalar(
                    "SELECT COUNT(DISTINCT o.Regno) FROM dbo.Objections o" + PaidActiveOnly));
            }

            ShowCandidateCount(Plural(objections, "objection") + " submitted (paid) by " +
                               Plural(candidates, "candidate") + ".", true);
        }

        /// <summary>
        /// Every row of the list shown: everyone's objections, or the searched
        /// candidate's (the search kept in ViewState, as for paging).
        /// </summary>
        protected void btnCandidateExcel_Click(object sender, EventArgs e)
        {
            string regNo = SearchedRegNo;
            DataTable dt = CandidateObjections(regNo);

            AdminAudit.Record(Context, AdminAudit.DownloadObjectionsExcel,
                "Candidate wise objections, " + (regNo.Length == 0 ? "all candidates" : "Reg No " + regNo) +
                ": " + dt.Rows.Count + " objections");

            string[] headers = { "Reg. No.", "Paper Code", "Version Code", "Master Q.No", "Candidate Q.No",
                                 "Key Answer", "Candidate Answer", "Category", "Remarks" };
            string[] columns = { "Regno", "PaperCode", "VersionCode", "MasterQuestionNo", "QuestionNo",
                                 "KeyAnswer", "CandidateAnswer", "Category", "Remarks" };

            // RegNoPattern allows letters and digits only, so it is safe in the file name.
            SendExcel(dt, headers, columns, "CandidateWiseObjections_" + (regNo.Length == 0 ? "All" : regNo));
        }

        private static string Plural(int count, string noun)
        {
            return count + " " + noun + (count == 1 ? "" : "s");
        }

        private void ShowCandidateCount(string message, bool ok)
        {
            lblCandidateCount.Text = HttpUtility.HtmlEncode(message);
            lblCandidateCount.CssClass = ok ? "fw-bold" : "fw-bold text-danger";
        }

        /// <summary>
        /// Asks SBI ePay for the status of every payment still pending, for
        /// candidates whose payment response never reached the portal.
        /// </summary>
        protected void lnkVerifyPayments_Click(object sender, EventArgs e)
        {
            int succeeded, failed, stillPending;

            try
            {
                KPSCExamPortal.Payments.PaymentService.VerifyAllPending(
                    out succeeded, out failed, out stillPending);

                lblVerifyResult.Text =
                    "Pending payments re-checked: " + succeeded + " confirmed, " +
                    failed + " not completed, " + stillPending + " still pending.";

                AdminAudit.Record(Context, AdminAudit.RecheckPayments,
                    succeeded + " confirmed, " + failed + " not completed, " + stillPending + " still pending");
            }
            catch (Exception ex)
            {
                lblVerifyResult.Text = HttpUtility.HtmlEncode(ErrorReport.Handle(ex, "Payment re-verification failed",
                    "Payments could not be re-checked. Please try again later."));
            }
        }

        protected void gvObjectionSummary_RowCommand(object sender, GridViewCommandEventArgs e)
        {
            if (e.CommandName == "DownloadZip")
            {
                int index = Convert.ToInt32(e.CommandArgument);

                string examCode =
                    gvObjectionSummary.DataKeys[index].Values["ExamCode"].ToString();

                string subjectCode =
                    gvObjectionSummary.DataKeys[index].Values["SubjectCode"].ToString();

                string questionNo =
                    gvObjectionSummary.DataKeys[index].Values["QuestionNo"].ToString();

                AdminAudit.Record(Context, AdminAudit.DownloadObjectionsZip,
                    "Exam " + examCode + ", paper " + subjectCode + ", question " + questionNo);

                DownloadObjectionDocuments(examCode, subjectCode, questionNo);
            }
            else if (e.CommandName == "DownloadExcel")
            {
                int rowIndex = Convert.ToInt32(e.CommandArgument);

                string examCode =
                    gvObjectionSummary.DataKeys[rowIndex].Values["ExamCode"].ToString();

                string subjectCode =
                    gvObjectionSummary.DataKeys[rowIndex].Values["SubjectCode"].ToString();

                string questionNo =
                    gvObjectionSummary.DataKeys[rowIndex].Values["QuestionNo"].ToString();

                AdminAudit.Record(Context, AdminAudit.DownloadObjectionsExcel,
                    "Exam " + examCode + ", paper " + subjectCode + ", question " + questionNo);

                DownloadObjectionExcel(examCode, subjectCode, questionNo);
            }
        }
        private void DownloadObjectionExcel(string examCode, string subjectCode, string questionNo)
        {
            //ObjectionSession.LoginDetails ssen = (ObjectionSession.LoginDetails)Session["LoginValid"];

            //if (Session["LoginValid"] == null)
            //    return;

            string query = @"SELECT
    s.SubjectCode,
    o.RegNo,
    o.VersionCode AS CandidateVersionCode,
    ka.QuestionNo AS MasterQuestionNo,
    o.QuestionNo AS CandidateVersionQuestionNo,
    ka.MasterAnswer AS KeyAnswer,
    " + ObjectionRules.AnswerTextSql("o.ObjectionAnswer") + @" AS CandidateAnswer,
    o.Remarks
FROM dbo.Objections o
INNER JOIN dbo.PaymentTransactions p
    ON p.PaymentId = o.PaymentId
   AND p.PaymentStatus = 'SUCCESS'
INNER JOIN dbo.Candidates c
    ON c.RegNo = o.RegNo
INNER JOIN dbo.Exam e
    ON e.ExamCode = c.ExamCode
   AND e.IsActive = 'Y'
INNER JOIN dbo.Subject s
    ON s.PaperCode = o.PaperCode
   AND s.ExamCode = c.ExamCode
INNER JOIN dbo.KeyAnswers ka
    ON ka.ExamCode = c.ExamCode
   AND ka.SubjectCode = o.PaperCode
   AND ka.QuestionNo = @QuestionNo
WHERE o.PaperCode = @PaperCode
  AND c.ExamCode = @ExamCode
  AND o.QuestionNo =
      " + KeySets.QuestionColumnSql("ka", "o.VersionCode", true) + @"
ORDER BY s.SubjectCode, ka.QuestionNo, o.VersionCode;";

            string connectionString = System.Configuration.ConfigurationManager.ConnectionStrings["Objection_ConnectionString"].ConnectionString;

            DataTable dt = new DataTable();

            using (SqlConnection con = new SqlConnection(connectionString))
            using (SqlCommand cmd = new SqlCommand(query, con))
            using (SqlDataAdapter da = new SqlDataAdapter(cmd))
            {
                //cmd.Parameters.AddWithValue("@RegNo", ssen.RegNo);
                cmd.Parameters.AddWithValue("@PaperCode", subjectCode);
                cmd.Parameters.AddWithValue("@QuestionNo", questionNo);
                cmd.Parameters.Add("@ExamCode", SqlDbType.VarChar, 5).Value = examCode;

                da.Fill(dt);
            }

            if (dt.Rows.Count == 0)
                return;

            // A real .xlsx workbook. Cell values are written as text, so a remark
            // that starts with "=" is shown as typed and never runs as a formula.
            using (ClosedXML.Excel.XLWorkbook workbook = new ClosedXML.Excel.XLWorkbook())
            using (MemoryStream ms = new MemoryStream())
            {
                ClosedXML.Excel.IXLWorksheet sheet = workbook.Worksheets.Add("Objections");

                for (int c = 0; c < dt.Columns.Count; c++)
                {
                    sheet.Cell(1, c + 1).SetValue(dt.Columns[c].ColumnName);
                    sheet.Cell(1, c + 1).Style.Font.Bold = true;
                }

                for (int r = 0; r < dt.Rows.Count; r++)
                {
                    for (int c = 0; c < dt.Columns.Count; c++)
                    {
                        sheet.Cell(r + 2, c + 1).SetValue(Convert.ToString(dt.Rows[r][c]));
                    }
                }

                sheet.SheetView.FreezeRows(1);
                sheet.Columns().Width = 18;
                sheet.Column(dt.Columns.Count).Width = 60;   // Remarks

                workbook.SaveAs(ms);

                Response.Clear();
                Response.Buffer = true;
                Response.ContentType =
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

                Response.AddHeader(
                    "Content-Disposition",
                    "attachment;filename=ObjectionDetails_Exam" + examCode + "_" +
                    subjectCode + "_" + questionNo + ".xlsx"
                );

                Response.BinaryWrite(ms.ToArray());
            }

            Response.Flush();

            // Stop the page's own HTML being appended to the downloaded file.
            Response.SuppressContent = true;
            HttpContext.Current.ApplicationInstance.CompleteRequest();
        }
    }
}
